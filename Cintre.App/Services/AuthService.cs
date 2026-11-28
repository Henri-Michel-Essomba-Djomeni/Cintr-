using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Belvian
public static class AuthService
{
    public static Utilisateur? Connecter(string login, string motDePasse)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(motDePasse))
            return null;

        var user = UtilisateurRepository.ObtenirParLogin(login.Trim());

        // Même résultat pour "inconnu", "désactivé" et "mauvais mot de passe"
        if (user == null || !user.Actif)
            return null;
        if (!Verifier(motDePasse, user.MotDePasseHash))
            return null;

        var pressing = UtilisateurRepository.ObtenirPressingDeUtilisateur(user);

        // Un compte rattaché à un pressing introuvable ne se connecte pas
        if (user.Role != RoleUtilisateur.SuperAdmin && pressing == null)
            return null;

        Session.Ouvrir(user, pressing);
        return user;
    }

    public static void Deconnecter()
    {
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
            RoleUtilisateur.Admin => nomEcran != "Pressings",   // tout sauf l'écran réservé au SuperAdmin
            RoleUtilisateur.Caissier => nomEcran is "Dashboard" or "Commandes" or "Incidents"
                                                 or "Depot" or "Retrait" or "Caisse" or "Clients",
            RoleUtilisateur.Operateur => nomEcran is "Dashboard" or "Commandes" or "Incidents",
            _ => false
        };
    }

    // Qui peut créer ou modifier quel rôle :
    // - un Admin gère uniquement des Caissiers et des Opérateurs
    // - le SuperAdmin gère aussi les Admin
    public static bool PeutGererRole(RoleUtilisateur roleCible)
    {
        var role = Session.UtilisateurCourant?.Role;
        return role switch
        {
            RoleUtilisateur.SuperAdmin => roleCible != RoleUtilisateur.SuperAdmin,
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