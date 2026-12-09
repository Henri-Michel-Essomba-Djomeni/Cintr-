using System.Security.Cryptography;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Belvian (S2-32)
public static class RecuperationService
{
    private const int DureeCodeMinutes = 10;
    private const int EssaisMax = 5;
    private const int LongueurMinMotDePasse = 6;

    // La réponse de l'écran « Mot de passe oublié » : toujours la même, que le compte existe ou non
    public const string MessageDemandeEnvoyee = "Si ce compte existe, votre administrateur a été prévenu.";

    // Crée une demande Ouverte si le compte existe et est actif. Ne dit jamais si le compte existe.
    // Crée une demande Ouverte si le compte existe et est actif. Ne dit jamais si le compte existe.
    public static void DemanderRecuperation(string login)
    {
        if (string.IsNullOrWhiteSpace(login)) return;

        var utilisateur = UtilisateurRepository.ObtenirParLogin(login.Trim());
        if (utilisateur == null || !utilisateur.Actif) return;

        // Le super administrateur ne passe pas par ce circuit (S2-35 : e-mail ou codes de secours)
        if (utilisateur.Role == RoleUtilisateur.SuperAdmin) return;

        RecuperationRepository.AnnulerDemandesEnCours(utilisateur.Id);
        var demandeId = RecuperationRepository.CreerDemande(utilisateur.Id, utilisateur.PressingId);


        NotifierLesAdministrateurs(utilisateur, demandeId);

        AuditService.JournaliserPour(utilisateur.PressingId, utilisateur.Id, utilisateur.Nom, ActionsAudit.RecuperationDemandee, "Utilisateur", utilisateur.Id.ToString());

    }

    // Message système dans la messagerie des administrateurs concernés.
    // La demande est déjà enregistrée : une panne de messagerie ne doit jamais l'empêcher.
    private static void NotifierLesAdministrateurs(Utilisateur demandeur, int demandeId)
    {
        try
        {
            var destinataires = RecuperationRepository.ObtenirDestinataires(demandeur);
            if (destinataires.Count == 0) return;

            // Jamais de code ni de mot de passe dans un message
            var contenu = $"{demandeur.Nom} a oublié son mot de passe. " +
                          "Ouvre « Récupérations » pour traiter sa demande.";

            ChatService.EnvoyerSysteme(destinataires, contenu, TypeMessage.Alerte,
                                       "recuperation", demandeId.ToString());
        }
        catch (Exception)
        {
            // Pas de message à l'utilisateur : il ne doit pas savoir que la messagerie a échoué.
            // Cette erreur sera journalisée quand l'audit sera disponible.
        }

    }
    // Génère un code à 6 chiffres. Le code en clair est retourné UNE seule fois et n'est jamais stocké.
    // Lève une InvalidOperationException avec un message affichable si la génération est refusée.
    public static string GenererCode(int demandeId, bool identiteVerifiee)
    {
        if (!identiteVerifiee)
            throw new InvalidOperationException("Vérifie l'identité de la personne avant de générer le code.");

        var traitant = Session.UtilisateurCourant
            ?? throw new InvalidOperationException("Aucun administrateur connecté.");

        var demande = RecuperationRepository.ObtenirParId(demandeId)
            ?? throw new InvalidOperationException("Cette demande n'existe plus.");

        if (demande.Statut != "Ouverte" && demande.Statut != "CodeGenere")
            throw new InvalidOperationException("Cette demande n'est plus en cours.");

        var demandeur = RecuperationRepository.ObtenirUtilisateur(demande.UtilisateurId)
            ?? throw new InvalidOperationException("Ce compte n'existe plus.");

        if (!PeutTraiter(traitant, demandeur))
            throw new InvalidOperationException("Tu ne peux pas traiter la demande de cette personne.");

        // GetInt32 tire un nombre sans biais ; "D6" garde les zéros du début
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var hash = BCrypt.Net.BCrypt.HashPassword(code);

        if (!RecuperationRepository.EnregistrerCode(demandeId, hash, traitant.Id, DureeCodeMinutes))
            throw new InvalidOperationException("Cette demande n'est plus en cours.");

        AuditService.Journaliser(ActionsAudit.CodeGenere, "Recuperation", demandeId.ToString());
        return code;
    }

    public static (bool ok, string message) ValiderCode(string login, string code, string nouveauMotDePasse)
    {
        const string Generique = "Code incorrect ou expiré.";

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(code))
            return (false, Generique);

        var utilisateur = UtilisateurRepository.ObtenirParLogin(login.Trim());
        if (utilisateur == null || !utilisateur.Actif)
            return (false, Generique);

        var demande = RecuperationRepository.ObtenirCodeActif(utilisateur.Id);
        if (demande == null || demande.CodeHash == null)
            return (false, Generique);

        if (RecuperationRepository.CodeExpire(demande.Id))
        {
            RecuperationRepository.ChangerStatut(demande.Id, "Expiree");
            return (false, "Ce code a expiré. Fais une nouvelle demande.");
        }

        if (demande.Essais >= EssaisMax)
        {
            RecuperationRepository.ChangerStatut(demande.Id, "Refusee");
            return (false, "Trop d'essais : la demande est refusée. Fais une nouvelle demande.");
        }

        // Règles du nouveau mot de passe, vérifiées avant de consommer un essai
        if ((nouveauMotDePasse ?? "").Length < LongueurMinMotDePasse)
            return (false, $"Le mot de passe doit faire au moins {LongueurMinMotDePasse} caractères.");
        if (BCrypt.Net.BCrypt.Verify(nouveauMotDePasse, utilisateur.MotDePasseHash))
            return (false, "Le nouveau mot de passe doit être différent de l'ancien.");

        // Comparaison par BCrypt.Verify, jamais avec ==
        if (!BCrypt.Net.BCrypt.Verify(code.Trim(), demande.CodeHash))
        {
            var essais = RecuperationRepository.AjouterEssai(demande.Id);
            if (essais >= EssaisMax)
            {
                RecuperationRepository.ChangerStatut(demande.Id, "Refusee");
                return (false, "Trop d'essais : la demande est refusée. Fais une nouvelle demande.");
            }

            var reste = EssaisMax - essais;
            return (false, $"Code incorrect. Il te reste {reste} essai{(reste > 1 ? "s" : "")}.");
        }

        var nouveauHash = BCrypt.Net.BCrypt.HashPassword(nouveauMotDePasse);
        SanctionService.EvaluerApresRecuperation(utilisateur.Id);
        return RecuperationRepository.ConsommerEtChangerMotDePasse(demande.Id, utilisateur.Id, nouveauHash)
            ? (true, "Mot de passe changé. Tu peux te connecter.")
            : (false, "Ce code n'est plus valable. Fais une nouvelle demande.");
    }

    // Administrateur : les employés de son pressing. Super administrateur : les administrateurs.
    public static List<DemandeRecuperation> ObtenirDemandesOuvertes()
    {
        var courant = Session.UtilisateurCourant;
        if (courant == null) return new List<DemandeRecuperation>();

        if (courant.Role == RoleUtilisateur.SuperAdmin)
            return RecuperationRepository.ObtenirOuvertesPourSuperAdmin();

        if (courant.Role == RoleUtilisateur.Admin && courant.PressingId != null)
            return RecuperationRepository.ObtenirOuvertesPourAdmin(courant.PressingId.Value);

        return new List<DemandeRecuperation>();
    }

    // Employé vers Administrateur du même pressing ; Administrateur vers SuperAdmin ; jamais un autre.
    // Ici « traitant » est celui qui génère le code, « demandeur » celui qui l'a demandé.
    public static bool PeutTraiter(Utilisateur traitant, Utilisateur demandeur)
    {
        if (traitant == null || demandeur == null) return false;
        if (!traitant.Actif || traitant.Id == demandeur.Id) return false;

        if (traitant.Role == RoleUtilisateur.Admin)
            return (demandeur.Role == RoleUtilisateur.Caissier || demandeur.Role == RoleUtilisateur.Operateur)
                   && traitant.PressingId != null
                   && traitant.PressingId == demandeur.PressingId;

        if (traitant.Role == RoleUtilisateur.SuperAdmin)
            return demandeur.Role == RoleUtilisateur.Admin;

        return false;   // un employé ne traite jamais la demande de quelqu'un
    }

    // Demandes Utilisee sur les 30 derniers jours (utilisé par S2-36)
    public static int CompterOublisSur30Jours(int utilisateurId)
        => RecuperationRepository.CompterUtilisees30Jours(utilisateurId);

    // Pour le compteur de l'écran « Mot de passe oublié ». Retourne null s'il n'y a rien à compter.
    public static int? SecondesRestantes(string login)
    {
        if (string.IsNullOrWhiteSpace(login)) return null;

        var utilisateur = UtilisateurRepository.ObtenirParLogin(login.Trim());
        if (utilisateur == null || !utilisateur.Actif) return null;

        var secondes = RecuperationRepository.SecondesRestantes(utilisateur.Id);
        return secondes is > 0 ? secondes : null;
    }

    // L'administrateur refuse une demande. Même contrôle de hiérarchie que pour générer un code.
    public static bool Refuser(int demandeId)
    {
        var traitant = Session.UtilisateurCourant
            ?? throw new InvalidOperationException("Aucun administrateur connecté.");

        var demande = RecuperationRepository.ObtenirParId(demandeId)
            ?? throw new InvalidOperationException("Cette demande n'existe plus.");

        var demandeur = RecuperationRepository.ObtenirUtilisateur(demande.UtilisateurId)
            ?? throw new InvalidOperationException("Ce compte n'existe plus.");

        if (!PeutTraiter(traitant, demandeur))
            throw new InvalidOperationException("Tu ne peux pas traiter la demande de cette personne.");

        // TODO audit : journaliser le refus quand AuditService sera disponible
        return RecuperationRepository.Refuser(demandeId);
    }

}