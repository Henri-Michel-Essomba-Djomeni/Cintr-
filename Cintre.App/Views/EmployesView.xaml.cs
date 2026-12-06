using System.Windows;
using System.Windows.Controls;
using Cintre.App.Helpers;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class EmployesView : UserControl
{
    private readonly EmployesViewModel _vm = new();

    public EmployesView()
    {
        InitializeComponent();
        DataContext = _vm;

        // Recharge à chaque changement de pressing, se désabonne à la fermeture
        Loaded += (_, _) =>
        {
            Session.ContexteChange -= _vm.Recharger;
            Session.ContexteChange += _vm.Recharger;
        };
        Unloaded += (_, _) => Session.ContexteChange -= _vm.Recharger;
    }

    private void Badge_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: EmployeCarte carte }) return;

        var fenetre = new BadgeWindow(carte.Id, carte.Nom);
        if (Application.Current.MainWindow is { IsVisible: true } principale)
            fenetre.Owner = principale;
        fenetre.ShowDialog();
    }

    // Tous les employés affichés, 8 badges par page A4
    private void Planche_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var ids = _vm.Employes.Select(c => c.Id).ToList();
            if (ids.Count == 0)
            {
                MessageService.Info("Aucun employé à imprimer.");
                return;
            }
            BadgeService.OuvrirPdfTemporaire(BadgeService.GenererPlanche(ids), "Planche-badges.pdf");
            MessageService.Info("Planche ouverte : imprimez-la à 100 % (taille réelle).");
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Impossible de créer la planche : " + ex.Message);
        }
    }

    // Chaque carte glisse doucement à son apparition
    private void Carte_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement el) AnimationHelper.SlideIn(el, 280);
    }
}
