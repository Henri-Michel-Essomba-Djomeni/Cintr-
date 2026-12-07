using System.Text.RegularExpressions;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Raïssa (S2-41)
// Scan d'un badge (douchette USB ou téléphone) : retrouve l'employé et ouvre sa fiche.
// Réservé aux Admin et SuperAdmin connectés.
public static class BadgeScanService
{
    private static readonly Regex Jeton = new("^[0-9a-fA-F]{32}$", RegexOptions.Compiled);
    private static int? _ficheEnAttente;

    // Un écran peut prendre en charge les badges scannés (l'écran Pointage y enregistre l'arrivée ou le départ).
    // Il retourne vrai s'il a traité le badge ; sinon la fiche de l'employé s'ouvre.
    public static Func<EmployeProfil, bool>? GestionnaireBadge { get; set; }

    // Déclenché quand une fiche doit s'ouvrir alors que l'écran Employés est déjà affiché
    public static event Action<int>? FicheDemandee;

    // À appeler à l'ouverture de la fenêtre principale : écoute les badges scannés au téléphone
    public static void Demarrer()
    {
        ScanServeurService.BadgeRecu -= SurBadgeRecu;
        ScanServeurService.BadgeRecu += SurBadgeRecu;
    }

    public static void Arreter() => ScanServeurService.BadgeRecu -= SurBadgeRecu;

    // Contenu du QR -> employé. Vide si le texte n'est pas un badge, si le jeton est inconnu ou si le badge a été
    // régénéré (l'ancien jeton n'existe plus). Lève UnauthorizedAccessException (« Accès refusé ») si la personne
    // connectée n'est pas Admin ou SuperAdmin.
    public static EmployeProfil? TraiterContenu(string contenu)
    {
        if (!Session.EstSuperAdmin && !Session.EstAdmin)
            throw new UnauthorizedAccessException("Accès refusé");

        contenu = (contenu ?? "").Trim();
        if (!contenu.StartsWith(BadgeService.PrefixeQr, StringComparison.OrdinalIgnoreCase))
            return null;

        var jeton = contenu[BadgeService.PrefixeQr.Length..];
        if (!Jeton.IsMatch(jeton))
            return null;

        return EmployeProfilRepository.ObtenirParJeton(jeton.ToLowerInvariant());
    }

    // Va sur l'écran Employés et y ouvre la fiche de cet employé
    public static void OuvrirFiche(EmployeProfil p)
    {
        if (NavigationService.EcranCourant == "Employes")
        {
            FicheDemandee?.Invoke(p.UtilisateurId);
            return;
        }

        // L'écran va se créer : il viendra chercher l'employé en attente
        _ficheEnAttente = p.UtilisateurId;
        NavigationService.Naviguer("Employes");
    }

    // Ouvre la page de scan dans le navigateur de CET ordinateur : la webcam de l'ordinateur sert de lecteur.
    // Aucun réseau entre appareils : c'est la solution la plus sûre pour une démonstration.
    public static void OuvrirScanWebcam()
    {
        if (!ScanServeurService.EstDemarre && !ScanServeurService.Demarrer())
            return;

        try
        {
            var url = $"https://localhost:{ScanServeurService.Port}/scan?t={ScanServeurService.Jeton}";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            MessageService.Info("Page de scan ouverte dans le navigateur. Si Chrome affiche un avertissement : Paramètres avancés, puis Continuer.");
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Impossible d'ouvrir le navigateur : " + ex.Message);
        }
    }

    // Lu (et effacé) par l'écran Employés quand il s'ouvre
    public static int? PrendreFicheEnAttente()
    {
        var id = _ficheEnAttente;
        _ficheEnAttente = null;
        return id;
    }

    // Traite un texte scanné (douchette ou téléphone) et affiche le résultat ; utilisé par tous les écrans
    public static void Scanner(string contenu)
    {
        try
        {
            var profil = TraiterContenu(contenu);
            if (profil == null)
            {
                MessageService.Erreur("Badge inconnu");
                return;
            }
            if (GestionnaireBadge?.Invoke(profil) == true)
                return;
            OuvrirFiche(profil);
        }
        catch (UnauthorizedAccessException)
        {
            MessageService.Erreur("Accès refusé");
        }
    }

    private static void SurBadgeRecu(string contenu) => Scanner(contenu);
}
