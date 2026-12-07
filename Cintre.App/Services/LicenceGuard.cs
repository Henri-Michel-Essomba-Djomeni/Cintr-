using System.Globalization;
using System.IO;
using System.Text;
using Cintre.App.Data;
using Cintre.App.Models;
using Microsoft.Win32;

namespace Cintre.App.Services;

public enum NiveauBandeau { Aucun, Info, Avertissement, Danger }

// Propriétaire : Essomba (S2-04). Règles : section 8.1 et annexe D du cahier des charges.
public static class LicenceGuard
{
    // Le bandeau jaune s'affiche quand il reste 15 jours ou moins
    public const int SeuilBandeauJours = 15;

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    // Appelé à l'ouverture de la fenêtre principale (jamais pendant la saisie d'un dépôt)
    public static ResultatGarde Controler()
    {
        try
        {
            switch (LicenceService.ObtenirEtat())
            {
                case EtatLicence.Valide:
                    return LicenceService.JoursRestants() <= SeuilBandeauJours
                        ? ResultatGarde.AutoriseAvecBandeau
                        : ResultatGarde.Autorise;

                case EtatLicence.EssaiEnCours:
                case EtatLicence.Grace:
                    return ResultatGarde.AutoriseAvecBandeau;

                default:    // Expiree ou Invalide
                    return ResultatGarde.Bloque;
            }
        }
        catch (Exception ex)
        {
            // Panne de base pendant le contrôle : on n'arrête pas un pressing pour ça
            Journal.Ecrire("Contrôle de licence", ex);
            return ResultatGarde.Autorise;
        }
    }

    // Textes exacts de l'annexe D
    public static string MessagePourRole(RoleUtilisateur role) => role switch
    {
        RoleUtilisateur.SuperAdmin => "Votre licence a expiré. Saisissez une nouvelle clé d'activation pour continuer.",
        RoleUtilisateur.Admin => "L'application est indisponible pour le moment. Veuillez contacter le super administrateur.",
        _ => "L'application est indisponible pour le moment. Veuillez contacter l'administrateur."
    };

    // Texte et couleur du bandeau (Aucun = pas de bandeau)
    public static (string texte, NiveauBandeau niveau) ObtenirBandeau()
    {
        try
        {
            int jours = LicenceService.JoursRestants();

            switch (LicenceService.ObtenirEtat())
            {
                case EtatLicence.EssaiEnCours:
                    return (jours > 1 ? $"Essai gratuit : {jours} jours restants."
                                      : "Essai gratuit : 1 jour restant.", NiveauBandeau.Info);

                case EtatLicence.Valide when jours <= SeuilBandeauJours:
                    return (jours switch
                    {
                        <= 0 => "Votre licence expire aujourd'hui.",
                        1 => "Votre licence expire dans 1 jour.",
                        _ => $"Votre licence expire dans {jours} jours."
                    }, NiveauBandeau.Avertissement);

                case EtatLicence.Grace:
                    int tolerance = LicenceService.JoursGrace + jours;   // jours est négatif en période de grâce
                    return (tolerance switch
                    {
                        <= 0 => "Licence expirée : dernier jour de tolérance.",
                        1 => "Licence expirée : il reste 1 jour de tolérance.",
                        _ => $"Licence expirée : il reste {tolerance} jours de tolérance."
                    }, NiveauBandeau.Danger);
            }
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Texte du bandeau de licence", ex);
        }

        return ("", NiveauBandeau.Aucun);
    }

    // Export de secours pour le super administrateur bloqué : deux fichiers CSV (clients et commandes),
    // lisibles dans Excel. On passera à l'export Excel quand S2-22 sera livré.
    public static void ExportUrgence()
    {
        var dialogue = new SaveFileDialog
        {
            Title = "Exporter mes données",
            FileName = $"export-urgence-{DateTime.Today:yyyyMMdd}.csv",
            DefaultExt = ".csv",
            Filter = "Fichier CSV (*.csv)|*.csv"
        };
        if (dialogue.ShowDialog() != true) return;

        string dossier = Path.GetDirectoryName(dialogue.FileName)!;
        string racine = Path.GetFileNameWithoutExtension(dialogue.FileName);
        string fichierClients = Path.Combine(dossier, racine + "-clients.csv");
        string fichierCommandes = Path.Combine(dossier, racine + "-commandes.csv");

        var clients = ClientRepository.Rechercher("");
        EcrireCsv(fichierClients,
            new[] { "Nom", "Téléphone", "Email", "Adresse", "Points fidélité", "Créé le", "Pressing" },
            clients.Select(c => new[]
            {
                c.Nom, c.Telephone, c.Email, c.Adresse,
                c.PointsFidelite.ToString(), Date(c.CreeLe), c.PressingNom
            }));

        var commandes = CommandeRepository.Rechercher("", null);
        EcrireCsv(fichierCommandes,
            new[] { "Ticket", "Client", "Déposée le", "Prévue le", "Retirée le", "Statut", "Urgent", "Total", "Payé", "Reste" },
            commandes.Select(c => new[]
            {
                c.NumeroTicket, c.ClientNom, Date(c.DateDepot), Date(c.DatePrevue),
                c.DateRetrait is DateTime retrait ? Date(retrait) : "",
                c.Statut.ToString(), c.Urgent ? "Oui" : "Non",
                Montant(c.MontantTotal), Montant(c.MontantPaye), Montant(c.Reste)
            }));

        System.Windows.MessageBox.Show(
            $"Export terminé :\n{fichierClients}\n{fichierCommandes}\n\nGarde ces fichiers en lieu sûr : ils contiennent les données de tes clients.",
            "Export des données", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
    }

    private static string Date(DateTime d) => d.ToString("dd/MM/yyyy HH:mm", Fr);

    private static string Montant(decimal m) => m.ToString("0.##", Fr);

    // Séparateur « ; » et UTF-8 avec BOM : Excel en français ouvre le fichier directement, accents compris
    private static void EcrireCsv(string chemin, string[] colonnes, IEnumerable<string?[]> lignes)
    {
        var texte = new StringBuilder();
        texte.AppendLine(string.Join(";", colonnes.Select(Proteger)));
        foreach (var ligne in lignes)
            texte.AppendLine(string.Join(";", ligne.Select(Proteger)));
        File.WriteAllText(chemin, texte.ToString(), new UTF8Encoding(true));
    }

    private static string Proteger(string? valeur)
    {
        valeur ??= "";
        return valeur.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0
            ? "\"" + valeur.Replace("\"", "\"\"") + "\""
            : valeur;
    }
}