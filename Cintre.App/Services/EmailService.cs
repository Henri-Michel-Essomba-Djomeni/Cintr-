using System.IO;
using Cintre.App.Models;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Cintre.App.Services;

// Propriétaire : Belvian (T55)
// Envoie un email par SMTP (MailKit). Ne lève jamais d'exception : le résultat est (ok, message lisible).
public static class EmailService
{
    // Vrai si Serveur, Port, Utilisateur, MotDePasse et Expediteur sont renseignés
    public static bool EstConfigure() => EstComplete(ConfigService.ObtenirEmail());

    private static bool EstComplete(ConfigEmail c)
        => !string.IsNullOrWhiteSpace(c.Serveur)
           && c.Port > 0
           && !string.IsNullOrWhiteSpace(c.Utilisateur)
           && !string.IsNullOrWhiteSpace(c.MotDePasse)
           && !string.IsNullOrWhiteSpace(c.Expediteur);

    // Envoi en tâche de fond : l'écran ne gèle pas
    public static Task<(bool ok, string message)> EnvoyerAsync(
        string destinataire, string sujet, string corps, IEnumerable<PieceJointe> pieces)
        => Task.Run(() => Envoyer(ConfigService.ObtenirEmail(), destinataire, sujet, corps, pieces));

    // Test depuis l'écran Paramètres, avec la configuration saisie (pas encore enregistrée)
    public static Task<(bool ok, string message)> TesterAsync(ConfigEmail config, string destinataire)
        => Task.Run(() => Envoyer(config, destinataire, "Test Cintré",
            "Bonjour, ceci est un message de test envoyé depuis Cintré.", Array.Empty<PieceJointe>()));

    private static (bool ok, string message) Envoyer(
        ConfigEmail config, string destinataire, string sujet, string corps, IEnumerable<PieceJointe> pieces)
    {
        if (string.IsNullOrWhiteSpace(destinataire))
            return (false, "Ce client n'a pas d'adresse email.");
        if (!EstComplete(config))
            return (false, "L'envoi d'email n'est pas configuré sur ce PC.");

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(config.NomExpediteur, config.Expediteur));
            message.To.Add(MailboxAddress.Parse(destinataire.Trim()));
            message.Subject = sujet;

            var constructeur = new BodyBuilder { TextBody = corps };
            foreach (var p in pieces)
                constructeur.Attachments.Add(p.NomFichier, p.Contenu, ContentType.Parse(p.TypeMime));
            message.Body = constructeur.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 15000;   // 15 secondes au plus : on ne bloque jamais l'utilisateur

            // 465 = chiffrement dès la connexion ; les autres ports (587) = STARTTLS
            var securite = !config.ActiverSsl
                ? SecureSocketOptions.None
                : config.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;

            client.Connect(config.Serveur.Trim(), config.Port, securite);
            client.Authenticate(config.Utilisateur.Trim(), config.MotDePasse);
            client.Send(new SmtpSendRequest(message));
            client.Disconnect(true);

            return (true, "Email envoyé.");
        }
        catch (FormatException)   // couvre aussi ParseException (adresse mal formée)
        {
            return (false, "L'adresse email n'est pas valide.");
        }
        catch (MailKit.Security.AuthenticationException)
        {
            return (false, "Identifiant ou mot de passe d'envoi refusé par le serveur email.");
        }
        catch (SslHandshakeException)
        {
            return (false, "Connexion sécurisée refusée. Vérifie le port (587 recommandé), l'antivirus et le réseau.");
        }
        catch (SmtpProtocolException)
        {
            return (false, "Le serveur email a coupé la connexion. Vérifie le mot de passe d'application (16 lettres), puis le port (587 recommandé) et le réseau.");
        }
        catch (SmtpCommandException ex)
        {
            return (false, "Le serveur email a refusé l'envoi (" + ex.StatusCode + ").");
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
}