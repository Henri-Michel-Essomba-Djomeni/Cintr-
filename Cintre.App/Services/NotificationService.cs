using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Raïssa
// Prévient le client à trois moments (dépôt, commande prête, retrait) :
// message en français, WhatsApp avec l'image du ticket prête à coller, email par EmailService,
// et une trace de chaque envoi. Aucune méthode ne lève d'exception vers l'écran.
public static class NotificationService
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    // =========================================================
    // Numéro de téléphone
    // =========================================================

    // Garde les chiffres ; un numéro camerounais à 9 chiffres commençant par 6 reçoit le préfixe 237.
    // Retourne null s'il reste moins de 11 chiffres (numéro inutilisable pour WhatsApp).
    public static string? NormaliserTelephone(string? telephone)
    {
        if (string.IsNullOrWhiteSpace(telephone))
            return null;

        var chiffres = new string(telephone.Where(c => c >= '0' && c <= '9').ToArray());

        if (chiffres.StartsWith("00"))
            chiffres = chiffres[2..];                       // 00237677112233 -> 237677112233
        else if (chiffres.Length == 10 && chiffres.StartsWith("06"))
            chiffres = chiffres[1..];                       // 0677112233 -> 677112233

        if (chiffres.Length == 9 && chiffres[0] == '6')
            chiffres = "237" + chiffres;

        return chiffres.Length >= 11 ? chiffres : null;
    }

    // =========================================================
    // Messages
    // =========================================================

    // Envoi automatique selon le réglage du pressing (Dépôt, Prêt ou Retrait).
    // Ne fait rien si le réglage est désactivé, si la commande est introuvable
    // ou si le client n'a pas de téléphone valide.
    public static void DeclencherAutomatique(EvenementNotification evenement, int commandeId)
    {
        try
        {
            var actif = evenement switch
            {
                EvenementNotification.Depot => ParametresService.WhatsAppAutoDepot,
                EvenementNotification.Pret => ParametresService.WhatsAppAutoPret,
                EvenementNotification.Retrait => ParametresService.WhatsAppAutoRetrait,
                _ => false
            };
            if (!actif) return;

            var commande = Cintre.App.Data.CommandeRepository.ObtenirParId(commandeId);
            if (commande is null) return;

            var client = Cintre.App.Data.ClientRepository.ObtenirParId(commande.ClientId);
            if (client is null) return;

            if (EnvoyerAutomatique(evenement, commande, client))
                ToastService.Succes("WhatsApp ouvert pour " + client.Nom);
        }
        catch (Exception ex)
        {
            MessageService.Erreur("WhatsApp : " + ex.Message);
        }
    }
    
    // Message selon le modèle du pressing (ParametresService.ObtenirModele).
    // Variables : {client} {pressing} {ticket} {total} {reste} {date_prevue} {jours}
    public static string ConstruireMessage(EvenementNotification evenement, Commande c, Client client)
        => Remplir(ParametresService.ObtenirModele(evenement), c, client, 0);

    // Remplace les variables d'un modèle. Une variable inconnue disparaît :
    // le client ne voit jamais de {...}.
    public static string Remplir(string modele, Commande c, Client client, int jours)
    {
        var devise = ParametresService.Devise;

        var texte = modele
            .Replace("{client}", client.Nom)
            .Replace("{pressing}", ParametresService.NomPressing)
            .Replace("{ticket}", $"{c.NumeroTicket}")
            .Replace("{total}", Montant(c.MontantTotal) + " " + devise)
            .Replace("{reste}", Montant(c.Reste) + " " + devise)
            .Replace("{date_prevue}", Date(c.DatePrevue))
            .Replace("{jours}", jours.ToString());

        return System.Text.RegularExpressions.Regex.Replace(texte, @"\{[a-z_]+\}", "");
    }

    public static string ConstruireSujetEmail(EvenementNotification evenement, Commande c) => evenement switch
    {
        EvenementNotification.Depot => $"Votre commande {c.NumeroTicket} est enregistrée",
        EvenementNotification.Pret => $"Votre commande {c.NumeroTicket} est prête",
        _ => $"Commande {c.NumeroTicket} retirée : merci !"
    };

    private static string Date(DateTime d) => d.ToString("dddd d MMMM yyyy", Fr);

    // 12 500 : l'espace fine insécable de .NET est remplacée par une espace normale (WhatsApp, email)
    private static string Montant(decimal m) =>
        m.ToString("N0", Fr).Replace('\u202f', ' ').Replace('\u00a0', ' ');

    // =========================================================
    // WhatsApp
    // =========================================================

    // Ouvre https://wa.me/{numéro}?text={message}. Retourne faux si le numéro est invalide.
    public static bool OuvrirWhatsApp(string telephone, string message)
    {
        var numero = NormaliserTelephone(telephone);
        if (numero is null)
            return false;

        try
        {
            Process.Start(new ProcessStartInfo($"https://wa.me/{numero}?text={Uri.EscapeDataString(message)}")
            {
                UseShellExecute = true
            });
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Envoi "automatique" : prépare l'image du ticket, ouvre WhatsApp avec le message.
    // Le caissier appuie encore sur Envoyer. Retourne false (sans bruit) si le
    // client n'a pas de numéro valide.
    public static bool EnvoyerAutomatique(EvenementNotification evenement, Commande c, Client client)
    {
        try
        {
            if (NormaliserTelephone(client.Telephone) is null)
                return false;

            byte[]? png = null;
            try { png = TicketService.GenererImagePng(c, client); }
            catch { /* sans image : le message part quand même */ }

            return PreparerWhatsApp(evenement, c, client, png);
        }
        catch (Exception ex)
        {
            MessageService.Erreur("WhatsApp : " + ex.Message);
            return false;
        }
    }

    // Copie l'image du ticket dans le presse-papiers, ouvre la conversation avec le message écrit.
    // Le caissier appuie sur Ctrl+V puis sur Envoyer (WhatsApp ne permet pas l'envoi automatique d'une image).
    public static bool PreparerWhatsApp(EvenementNotification evenement, Commande c, Client client, byte[]? imagePng)
    {
        try
        {
            if (NormaliserTelephone(client.Telephone) is null)
            {
                MessageService.Erreur("Numéro de téléphone invalide : impossible d'ouvrir WhatsApp.");
                return false;
            }

            var imageCopiee = imagePng is { Length: > 0 } && CopierImage(imagePng);

            if (!OuvrirWhatsApp(client.Telephone, ConstruireMessage(evenement, c, client)))
            {
                Journaliser(c, evenement, CanalNotification.WhatsApp, StatutNotification.Echec,
                            "Impossible d'ouvrir WhatsApp.");
                MessageService.Erreur("Impossible d'ouvrir WhatsApp sur ce PC.");
                return false;
            }

            Journaliser(c, evenement, CanalNotification.WhatsApp, StatutNotification.Ouvert,
                        imageCopiee ? "Conversation ouverte, image du ticket copiée." : "Conversation ouverte sans image.");

            MessageService.Info(imageCopiee
                ? "Message ouvert : colle l'image avec Ctrl+V puis appuie sur Envoyer"
                : "Message ouvert : appuie sur Envoyer");
            return true;
        }
        catch (Exception ex)
        {
            MessageService.Erreur("WhatsApp : " + ex.Message);
            return false;
        }
    }

    // Presse-papiers : thread de l'interface, trois essais espacés de 100 ms (il peut être verrouillé)
    private static bool CopierImage(byte[] png)
    {
        var application = Application.Current;
        if (application is null)
            return false;

        for (var essai = 0; essai < 3; essai++)
        {
            try
            {
                var copiee = false;
                application.Dispatcher.Invoke(() =>
                {
                    var image = new BitmapImage();
                    using (var flux = new MemoryStream(png))
                    {
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.StreamSource = flux;
                        image.EndInit();
                    }
                    image.Freeze();
                    Clipboard.SetImage(image);
                    copiee = true;
                });
                if (copiee)
                    return true;
            }
            catch (Exception)
            {
                // presse-papiers occupé : on réessaie
            }
            Thread.Sleep(100);
        }
        return false;
    }

    // =========================================================
    // Email
    // =========================================================

    // Ne fait rien (retourne faux) si le client n'a pas d'email ou si l'envoi n'est pas configuré.
    // Sinon envoie le ticket en pièce jointe (PDF, ou à défaut l'image), journalise, ne lève jamais d'exception.
    public static async Task<bool> EnvoyerEmailAsync(
        EvenementNotification evenement, Commande c, Client client, byte[]? pdf, byte[]? png)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(client.Email) || !EmailService.EstConfigure())
                return false;

            var pieces = new List<PieceJointe>();
            if (pdf is { Length: > 0 })
                pieces.Add(new PieceJointe($"ticket-{c.NumeroTicket}.pdf", pdf, "application/pdf"));
            else if (png is { Length: > 0 })
                pieces.Add(new PieceJointe($"ticket-{c.NumeroTicket}.png", png, "image/png"));

            var (ok, message) = await EmailService.EnvoyerAsync(
                client.Email.Trim(),
                ConstruireSujetEmail(evenement, c),
                ConstruireMessage(evenement, c, client),
                pieces);

            await Task.Run(() => Journaliser(c, evenement, CanalNotification.Email,
                ok ? StatutNotification.Envoye : StatutNotification.Echec, message));
            return ok;
        }
        catch (Exception ex)
        {
            Journaliser(c, evenement, CanalNotification.Email, StatutNotification.Echec, ex.Message);
            return false;
        }
    }

    // =========================================================
    // Historique
    // =========================================================

    // Pour afficher les badges « déjà envoyé »
    public static List<Notification> ObtenirHistorique(int commandeId)
    {
        try
        {
            return NotificationRepository.ObtenirParCommande(commandeId);
        }
        catch (Exception)
        {
            return new List<Notification>();
        }
    }

    // Les fiches T54 et T56 appellent NotificationService.ADejaEteEnvoyee : on la relaie ici
    // (la fiche T52 la place dans NotificationRepository : les deux existent).
    public static bool ADejaEteEnvoyee(int commandeId, EvenementNotification evenement, CanalNotification canal)
    {
        try
        {
            return NotificationRepository.ADejaEteEnvoyee(commandeId, evenement, canal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Une erreur de journal ne doit jamais empêcher un envoi ni casser l'écran
    private static void Journaliser(
        Commande c, EvenementNotification evenement, CanalNotification canal, StatutNotification statut, string? detail)
    {
        try
        {
            NotificationRepository.Enregistrer(new Notification
            {
                CommandeId = c.Id,
                Evenement = evenement,
                Canal = canal,
                Statut = statut,
                Detail = detail,
                UtilisateurId = Session.UtilisateurCourant?.Id
            });
        }
        catch (Exception)
        {
            // volontairement ignoré
        }
    }
}
