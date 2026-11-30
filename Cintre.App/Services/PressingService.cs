using System.Text.RegularExpressions;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Valdez
public static class PressingService
{
    // Retourne le message d'erreur à afficher sous le champ, ou vide si tout est correct.
    // Met le code en majuscules et nettoie les espaces (le pressing reçu est modifié).
    public static string? Valider(Pressing p, int? sauf)
    {
        p.Code = (p.Code ?? "").Trim().ToUpperInvariant();
        p.Nom = (p.Nom ?? "").Trim();

        if (p.Code.Length == 0)
            return "Le code est obligatoire.";
        if (!Regex.IsMatch(p.Code, "^[A-Z0-9]{2,6}$"))
            return "Le code doit avoir de 2 à 6 caractères : lettres A à Z ou chiffres 0 à 9.";
        if (PressingRepository.CodeExiste(p.Code, sauf))
            return $"Le code {p.Code} est déjà utilisé par un autre pressing.";

        if (p.Nom.Length == 0)
            return "Le nom est obligatoire.";
        if (p.Nom.Length > 120)
            return "Le nom est trop long (120 caractères au plus).";
        if ((p.Adresse ?? "").Length > 200)
            return "L'adresse est trop longue (200 caractères au plus).";
        if ((p.Telephone ?? "").Length > 30)
            return "Le téléphone est trop long (30 caractères au plus).";

        return null;
    }

    // Même principe pour l'administrateur du nouveau pressing (écran Pressings, T43)
    public static string? ValiderAdmin(string nomAdmin, string loginAdmin, string motDePasseAdmin, string? confirmation = null)
    {
        nomAdmin = (nomAdmin ?? "").Trim();
        loginAdmin = (loginAdmin ?? "").Trim();

        if (nomAdmin.Length == 0)
            return "Le nom de l'administrateur est obligatoire.";
        if (nomAdmin.Length > 100)
            return "Le nom de l'administrateur est trop long (100 caractères au plus).";

        if (loginAdmin.Length == 0)
            return "L'identifiant de l'administrateur est obligatoire.";
        if (loginAdmin.Length > 50)
            return "L'identifiant est trop long (50 caractères au plus).";
        if (loginAdmin.Contains(' '))
            return "L'identifiant ne doit pas contenir d'espace.";
        // Unique dans toute la base (la table utilisateur n'est pas filtrée par pressing)
        if (UtilisateurRepository.ObtenirParLogin(loginAdmin) != null)
            return "Cet identifiant est déjà utilisé.";

        if ((motDePasseAdmin ?? "").Length < 6)
            return "Le mot de passe doit avoir 6 caractères au moins.";
        if (confirmation != null && confirmation != motDePasseAdmin)
            return "La confirmation ne correspond pas au mot de passe.";

        return null;
    }

    // SuperAdmin seulement. Tout se passe dans une transaction : si l'administrateur ne peut pas
    // être créé, le pressing n'existe pas non plus. Une erreur de saisie lève InvalidOperationException
    // avec le message à afficher.
    public static int CreerAvecAdmin(Pressing p, int? copierCatalogueDepuis,
        string nomAdmin, string loginAdmin, string motDePasseAdmin)
    {
        if (!Session.EstSuperAdmin)
            throw new UnauthorizedAccessException("Opération réservée au SuperAdmin.");

        var erreur = Valider(p, null) ?? ValiderAdmin(nomAdmin, loginAdmin, motDePasseAdmin);
        if (erreur != null)
            throw new InvalidOperationException(erreur);

        if (copierCatalogueDepuis != null && PressingRepository.ObtenirParId(copierCatalogueDepuis.Value) == null)
            throw new InvalidOperationException("Le pressing dont copier le catalogue est introuvable.");

        var admin = new Utilisateur
        {
            Nom = nomAdmin.Trim(),
            Login = loginAdmin.Trim(),
            MotDePasseHash = AuthService.Hacher(motDePasseAdmin),
            Role = RoleUtilisateur.Admin,
            Actif = true
        };

        return PressingRepository.Creer(p, copierCatalogueDepuis, admin);
    }

    // Refuse de désactiver le dernier pressing actif
    public static void Desactiver(int id)
    {
        var p = PressingRepository.ObtenirParId(id)
            ?? throw new InvalidOperationException("Pressing introuvable.");

        if (p.Actif && PressingRepository.CompterActifs() <= 1)
            throw new InvalidOperationException("Impossible de désactiver le dernier pressing actif.");

        PressingRepository.ChangerActif(id, false);
    }

    public static void Reactiver(int id)
    {
        if (PressingRepository.ObtenirParId(id) == null)
            throw new InvalidOperationException("Pressing introuvable.");

        PressingRepository.ChangerActif(id, true);
    }

    // SuperAdmin : choisit le pressing courant ; vide = mode Tous
    public static void SelectionnerContexte(int? pressingId)
    {
        if (pressingId == null)
        {
            Session.ChoisirPressing(null);
            return;
        }

        var p = PressingRepository.ObtenirParId(pressingId.Value)
            ?? throw new InvalidOperationException("Pressing introuvable.");

        if (!p.Actif)
            throw new InvalidOperationException("Ce pressing est désactivé.");

        Session.ChoisirPressing(p);
    }
}