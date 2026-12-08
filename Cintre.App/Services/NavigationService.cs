using System.Windows.Controls;
using Cintre.App.Helpers;

namespace Cintre.App.Services;

// Affiche un écran dans la zone de contenu de la fenêtre principale.
// Convention : l'écran « Clients » est la classe Cintre.App.Views.ClientsView.
public static class NavigationService
{
    public static readonly string[] Ecrans =
    {
        "Dashboard", "Depot", "Commandes", "Retrait", "Caisse", "Incidents",
        "Clients", "Tarifs", "Statistiques", "Utilisateurs", "Parametres", "Pressings",
        // Semaine 2
        "Rappels", "ModelesMessages", "Sauvegardes", "Machines", "Audit",
        "Recuperations", "Employes", "Pointage", "Notation", "Licence"
    };

    private static ContentControl? _zone;

    public static string? EcranCourant { get; private set; }

    // Déclenché après chaque navigation réussie (sert à surligner le menu)
    public static event Action<string>? EcranChange;

    public static void Initialiser(ContentControl zone) => _zone = zone;

    public static void Naviguer(string ecran)
    {
        if (_zone == null)
            throw new InvalidOperationException("NavigationService.Initialiser n'a pas été appelé.");
        
        if (!AuthService.PeutAcceder(ecran))
        {
            MessageService.Erreur("Accès refusé.");
            return;
        }

        if (EcransEcriture.Contains(ecran) && !Session.PeutEcrire)
        {
            MessageService.Info("Choisis d'abord un pressing dans le menu.");
            return;
        }

        var type = Type.GetType($"Cintre.App.Views.{ecran}View");
        if (type == null)
        {
            MessageService.Erreur($"L'écran « {ecran} » n'existe pas.");
            return;
        }

        try
        {
            var vue = (UserControl)Activator.CreateInstance(type)!;
            _zone.Content = vue;
            AnimationHelper.SlideIn(vue, 300);
            EcranCourant = ecran;
            EcranChange?.Invoke(ecran);
        }
        catch (Exception ex)
        {
            var cause = ex.InnerException ?? ex;
            MessageService.Erreur($"Impossible d'ouvrir l'écran « {ecran} » :\n{cause.Message}");
        }
    }

    private static readonly string[] EcransEcriture = { "Depot", "Retrait", "Caisse" };

    // Recrée l'écran courant (après un changement de pressing)
    public static void Rafraichir()
    {
        var courant = EcranCourant ?? "Dashboard";
        Naviguer(EcransEcriture.Contains(courant) && !Session.PeutEcrire ? "Dashboard" : courant);
    }

    // La vue affichée dans la zone de contenu (la messagerie s'en sert pour pré-remplir un écran)
    public static System.Windows.FrameworkElement? VueCourante => _zone?.Content as System.Windows.FrameworkElement;

}