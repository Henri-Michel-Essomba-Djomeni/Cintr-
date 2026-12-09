using System.Security.Cryptography;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Belvian (S2-35)
// Récupération du super administrateur : code à 6 chiffres par e-mail (10 minutes, 5 essais).
// Le dernier recours (codes de secours) est dans CodeSecoursRepository.
public static class RecuperationSuperAdminService
{
    private const int DureeCodeMinutes = 10;
    private const int EssaisMax = 5;
    private const int LongueurMinMotDePasse = 6;

    // Même réponse que le compte existe ou non : on ne révèle rien
    public const string MessageEnvoye = "Si ce compte existe, un code vient d'être envoyé à son adresse e-mail.";

    private const string MessageSansEmail =
        "L'envoi d'e-mail n'est pas configuré sur ce PC. Utilise un code de secours.";

    public static async Task<(bool ok, string message)> EnvoyerCodeEmail(string login)
    {
        if (string.IsNullOrWhiteSpace(login)) return (true, MessageEnvoye);

        // Testé avant de chercher le compte : cette réponse ne dépend pas du compte
        if (!EmailService.EstConfigure()) return (false, MessageSansEmail);

        var utilisateur = UtilisateurRepository.ObtenirParLogin(login.Trim());
        if (utilisateur == null || !utilisateur.Actif || utilisateur.Role != RoleUtilisateur.SuperAdmin)
            return (true, MessageEnvoye);

        if (string.IsNullOrWhiteSpace(utilisateur.Email))
            return (false, "Aucune adresse e-mail n'est enregistrée pour ce compte. Utilise un code de secours.");

        // Un code à 6 chiffres ; "D6" garde les zéros du début. Jamais stocké en clair.
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var hash = BCrypt.Net.BCrypt.HashPassword(code);

        // Une nouvelle demande annule les anciennes. Pas de pressing pour un super administrateur.
        RecuperationRepository.AnnulerDemandesEnCours(utilisateur.Id);
        var demandeId = RecuperationRepository.CreerDemande(utilisateur.Id, null);
        RecuperationRepository.EnregistrerCode(demandeId, hash, utilisateur.Id, DureeCodeMinutes);

        var corps = $"Bonjour {utilisateur.Nom},\n\n" +
                    $"Ton code de récupération Cintré est : {code}\n\n" +
                    $"Il est valable {DureeCodeMinutes} minutes et ne fonctionne qu'une seule fois.\n" +
                    "Si tu n'as rien demandé, ignore ce message et préviens ton équipe.\n";

        var (ok, message) = await EmailService.EnvoyerAsync(
            utilisateur.Email!, "Cintré : code de récupération", corps, Array.Empty<PieceJointe>());

        if (!ok)
        {
            // Le code n'est jamais parti : on ne laisse pas une demande valide qui traîne
            RecuperationRepository.ChangerStatut(demandeId, "Annulee");
            return (false, message + " Tu peux utiliser un code de secours.");
        }

        AuditService.JournaliserPour(utilisateur.PressingId, utilisateur.Id, utilisateur.Nom, ActionsAudit.RecuperationDemandee, "Utilisateur", utilisateur.Id.ToString());
        return (true, MessageEnvoye);
    }

    // Mêmes règles que le code d'employé, sans sanction : un super administrateur n'est jamais sanctionné.
    public static (bool ok, string message) ValiderCodeEmail(string login, string code, string nouveauMotDePasse)
    {
        const string Generique = "Code incorrect ou expiré.";

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(code))
            return (false, Generique);

        var utilisateur = UtilisateurRepository.ObtenirParLogin(login.Trim());
        if (utilisateur == null || !utilisateur.Actif || utilisateur.Role != RoleUtilisateur.SuperAdmin)
            return (false, Generique);

        var demande = RecuperationRepository.ObtenirCodeActif(utilisateur.Id);
        if (demande == null || demande.CodeHash == null)
            return (false, Generique);

        if (RecuperationRepository.CodeExpire(demande.Id))
        {
            RecuperationRepository.ChangerStatut(demande.Id, "Expiree");
            return (false, "Ce code a expiré. Demande-en un nouveau.");
        }

        if (demande.Essais >= EssaisMax)
        {
            RecuperationRepository.ChangerStatut(demande.Id, "Refusee");
            return (false, "Trop d'essais. Demande un nouveau code ou utilise un code de secours.");
        }

        // Règles du nouveau mot de passe, vérifiées avant de consommer un essai
        if ((nouveauMotDePasse ?? "").Length < LongueurMinMotDePasse)
            return (false, $"Le mot de passe doit faire au moins {LongueurMinMotDePasse} caractères.");
        if (BCrypt.Net.BCrypt.Verify(nouveauMotDePasse, utilisateur.MotDePasseHash))
            return (false, "Le nouveau mot de passe doit être différent de l'ancien.");

        if (!BCrypt.Net.BCrypt.Verify(code.Trim(), demande.CodeHash))
        {
            var essais = RecuperationRepository.AjouterEssai(demande.Id);
            if (essais >= EssaisMax)
            {
                RecuperationRepository.ChangerStatut(demande.Id, "Refusee");
                return (false, "Trop d'essais. Demande un nouveau code ou utilise un code de secours.");
            }

            var reste = EssaisMax - essais;
            return (false, $"Code incorrect. Il te reste {reste} essai{(reste > 1 ? "s" : "")}.");
        }

        var nouveauHash = BCrypt.Net.BCrypt.HashPassword(nouveauMotDePasse);
        return RecuperationRepository.ConsommerEtChangerMotDePasse(demande.Id, utilisateur.Id, nouveauHash)
            ? (true, "Mot de passe changé. Tu peux te connecter.")
            : (false, "Ce code n'est plus valable. Demande-en un nouveau.");
    }
    // Dernier recours : un code de secours à usage unique. Les règles du nouveau mot de passe sont
    // vérifiées AVANT de consommer le code : une faute de frappe ne doit pas brûler un code.
    public static (bool ok, string message) ValiderCodeSecours(string login, string code, string nouveauMotDePasse)
    {
        const string Generique = "Code de secours incorrect ou déjà utilisé.";

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(code))
            return (false, Generique);

        var utilisateur = UtilisateurRepository.ObtenirParLogin(login.Trim());
        if (utilisateur == null || !utilisateur.Actif || utilisateur.Role != RoleUtilisateur.SuperAdmin)
            return (false, Generique);

        if ((nouveauMotDePasse ?? "").Length < LongueurMinMotDePasse)
            return (false, $"Le mot de passe doit faire au moins {LongueurMinMotDePasse} caractères.");
        if (BCrypt.Net.BCrypt.Verify(nouveauMotDePasse, utilisateur.MotDePasseHash))
            return (false, "Le nouveau mot de passe doit être différent de l'ancien.");

        var nouveauHash = BCrypt.Net.BCrypt.HashPassword(nouveauMotDePasse);
        return CodeSecoursRepository.ConsommerEtChangerMotDePasse(login.Trim(), code, nouveauHash)
            ? (true, "Mot de passe changé. Tu peux te connecter.")
            : (false, Generique);
    }
}