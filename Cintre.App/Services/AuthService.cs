using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Belvian
public static class AuthService
{
    // Message précis du dernier échec de connexion (vide = message habituel de la fenêtre)
    public static string MessageEchec { get; private set; } = "";

    public static Utilisateur? Connecter(string login, string motDePasse)
    {
        MessageEchec = "";

        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(motDePasse))
            return null;

        // Compte verrouillé après trop d'échecs (S2-36) : même le bon mot de passe est refusé
        var (verrouille, reste) = SecuriteCompteService.EstVerrouille(login);
        if (verrouille)
        {
            MessageEchec = SecuriteCompteService.MessageVerrouillage(reste);
            return null;
        }

        var user = UtilisateurRepository.ObtenirParLogin(login.Trim());

        // Même résultat pour "inconnu", "désactivé" et "mauvais mot de passe"
        if (user == null || !user.Actif)
            return null;

        if (!Verifier(motDePasse, user.MotDePasseHash))
        {
            SecuriteCompteService.EnregistrerEchec(login);   // un seul échec compté, et seulement ici
            AuditService.JournaliserPour(user.PressingId, user.Id, user.Nom, ActionsAudit.ConnexionEchec, "Utilisateur", user.Id.ToString());
            return null;
        }

        var pressing = UtilisateurRepository.ObtenirPressingDeUtilisateur(user.Id);

        if (user.Role != RoleUtilisateur.SuperAdmin)
        {
            if (pressing == null)
                return null;   // compte rattaché à aucun pressing

            if (!pressing.Actif)
            {
                MessageEchec = "Ce pressing est désactivé. Contactez le super administrateur.";
                return null;
            }
        }

        // Connexion réussie : le compteur d'échecs repart de zéro
        SecuriteCompteService.Reinitialiser(login);

        Session.Ouvrir(user, pressing);
        AuditService.Journaliser(ActionsAudit.Connexion, "Utilisateur", user.Id.ToString());

        try
        {
            ParametresService.Recharger();   // paramètres et logo du pressing
        }
        catch (Exception)
        {
            // une lecture ratée des paramètres ne doit pas empêcher la connexion
        }

        return user;
    }

    public static void Deconnecter()
    {
        AuditService.Journaliser(ActionsAudit.Deconnexion, "Utilisateur", Session.UtilisateurCourant?.Id.ToString());
        Session.Fermer();
    }

    // Matrice de droits (cahier des charges v2, section 3)
    public static bool PeutAcceder(string nomEcran)
    {
        var role = Session.UtilisateurCourant?.Role;
        if (role == null) return false;          // personne de connecté

        return role.Value switch
        {
            RoleUtilisateur.SuperAdmin => true,
            RoleUtilisateur.Admin => nomEcran is not ("Pressings" or "Licence"),   // Pressings et Licence : SuperAdmin seulement
            RoleUtilisateur.Caissier => nomEcran is "Dashboard" or "Commandes" or "Incidents" or "Depot" or "Retrait" or "Caisse" or "Clients" or "Rappels" or "Pointage" or "Notation" or "Jeu",
            RoleUtilisateur.Operateur => nomEcran is "Dashboard" or "Commandes" or "Incidents" or "Pointage" or "Notation" or "Jeu",
            _ => false
        };
    }

    // SuperAdmin : les quatre rôles. Admin : Caissier et Opérateur seulement. Les autres : aucun.
    public static bool PeutGererRole(RoleUtilisateur roleCible)
    {
        var role = Session.UtilisateurCourant?.Role;
        return role switch
        {
            RoleUtilisateur.SuperAdmin => true,
            RoleUtilisateur.Admin => roleCible is RoleUtilisateur.Caissier or RoleUtilisateur.Operateur,
            _ => false
        };
    }

    // Rôles à proposer dans la liste déroulante de l'écran Utilisateurs
    public static List<RoleUtilisateur> RolesCreables()
        => Enum.GetValues<RoleUtilisateur>().Where(PeutGererRole).ToList();

    public static string Hacher(string motDePasse)
        => BCrypt.Net.BCrypt.HashPassword(motDePasse);

    public static bool Verifier(string motDePasse, string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(motDePasse, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;   // hash mal formé en base : on refuse au lieu de planter
        }
    }
}