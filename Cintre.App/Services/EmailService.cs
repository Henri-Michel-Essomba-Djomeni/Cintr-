using System.IO;
using System.Net;
using System.Net.Mail;
using System.Text.Json;

namespace Cintre.App.Services;

// Propriétaire : Belvian (T55)
// Envoie un email par SMTP, avec une pièce jointe facultative (le PDF du ticket).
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
            using var client = new SmtpClient(config.Host, config.Port)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(config.Utilisateur, config.MotDePasse),
                Timeout = 15000   // 15 secondes max : on ne bloque pas l'écran indéfiniment
            };

            using var message = new MailMessage
            {
                From = new MailAddress(config.Expediteur, config.NomExpediteur),
                Subject = sujet,
                Body = corps,
                IsBodyHtml = false
            };
            message.To.Add(new MailAddress(destinataire.Trim()));

            if (cheminPieceJointe != null)
                message.Attachments.Add(new Attachment(cheminPieceJointe));

            client.Send(message);
            return (true, "Email envoyé.");
        }
        catch (FormatException)
        {
            return (false, "L'adresse email du client n'est pas valide.");
        }
        catch (Exception ex)
        {
            // DIAGNOSTIC TEMPORAIRE : affiche la vraie cause
            var detail = ex.GetType().Name + " : " + ex.Message;
            if (ex.InnerException != null)
                detail += " | " + ex.InnerException.GetType().Name + " : " + ex.InnerException.Message;
            return (false, detail);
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