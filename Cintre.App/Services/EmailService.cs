using System.IO;
using System.Text.Json;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Cintre.App.Services;

// Propriétaire : Belvian (T55)
// Envoie un email par SMTP (MailKit), avec une pièce jointe facultative (le PDF du ticket).
// Les identifiants viennent de la section "Email" de appsettings.json (jamais commité).
public static class EmailService
{
    private sealed class ConfigEmail
    {
        public string Host = "";
        public int Port = 587;
        public string Utilisateur = "";
        public string MotDePasse = "";
        public string Expediteur = "";
        public string NomExpediteur = "Cintré";
    }

    // Vrai si appsettings.json contient une section "Email" complète
    public static bool EstConfigure => Lire() != null;

    // Envoi synchrone. Retourne (réussi, message à afficher).
    public static (bool ok, string message) Envoyer(
        string destinataire, string sujet, string corps, string? cheminPieceJointe = null)
    {
        if (string.IsNullOrWhiteSpace(destinataire))
            return (false, "Ce client n'a pas d'adresse email.");

        var config = Lire();
        if (config == null)
            return (false, "L'envoi d'email n'est pas configuré sur ce PC.");

        if (cheminPieceJointe != null && !File.Exists(cheminPieceJointe))
            return (false, "La pièce jointe est introuvable.");

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(config.NomExpediteur, config.Expediteur));
            message.To.Add(MailboxAddress.Parse(destinataire.Trim()));
            message.Subject = sujet;

            var corpsMessage = new BodyBuilder { TextBody = corps };
            if (cheminPieceJointe != null)
                corpsMessage.Attachments.Add(cheminPieceJointe);
            message.Body = corpsMessage.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 15000;   // 15 secondes max : on ne bloque pas l'écran indéfiniment

            // 465 = chiffrement dès la connexion ; 587 (et les autres) = STARTTLS
            var securite = config.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;

            client.Connect(config.Host, config.Port, securite);
            client.Authenticate(config.Utilisateur, config.MotDePasse);
            client.Send(new SmtpSendRequest(message));
            client.Disconnect(true);

            return (true, "Email envoyé.");
        }
        catch (FormatException)
        {
            return (false, "L'adresse email du client n'est pas valide.");
        }
        catch (SslHandshakeException)
        {
            return (false, "Connexion sécurisée refusée. Un antivirus ou le réseau bloque peut-être l'envoi.");
        }
        catch (MailKit.Security.AuthenticationException)
        {
            return (false, "Identifiant ou mot de passe d'envoi refusé par le serveur email.");
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException
                                      or IOException
                                      or TimeoutException
                                      or OperationCanceledException)
        {
            return (false, "Serveur email injoignable. Vérifie la connexion Internet.");
        }
        catch (Exception ex)
        {
            return (false, "Envoi impossible : " + ex.Message);
        }
    }

    // Même chose sans geler l'interface : à utiliser depuis les écrans
    public static Task<(bool ok, string message)> EnvoyerAsync(
        string destinataire, string sujet, string corps, string? cheminPieceJointe = null)
        => Task.Run(() => Envoyer(destinataire, sujet, corps, cheminPieceJointe));

    // ---------- Lecture de la configuration ----------

    private static ConfigEmail? Lire()
    {
        try
        {
            var chemin = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            if (!File.Exists(chemin)) return null;

            var options = new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            };
            using var doc = JsonDocument.Parse(File.ReadAllText(chemin), options);

            if (!doc.RootElement.TryGetProperty("Email", out var section)) return null;

            var c = new ConfigEmail
            {
                Host = Texte(section, "Host") ?? "",
                Utilisateur = Texte(section, "Utilisateur") ?? "",
                MotDePasse = Texte(section, "MotDePasse") ?? ""
            };
            c.Expediteur = Texte(section, "Expediteur") ?? c.Utilisateur;
            c.NomExpediteur = Texte(section, "NomExpediteur") ?? c.NomExpediteur;
            if (section.TryGetProperty("Port", out var p) && p.TryGetInt32(out var port))
                c.Port = port;

            // Configuration incomplète : on considère l'email comme non configuré
            if (c.Host == "" || c.Utilisateur == "" || c.MotDePasse == "" || c.Expediteur == "")
                return null;

            return c;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? Texte(JsonElement section, string nom)
        => section.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
}