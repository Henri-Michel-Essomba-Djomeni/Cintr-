using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using Cintre.App.Models;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class NotationView : UserControl
{
    private readonly NotationViewModel _vm = new();

    public NotationView()
    {
        InitializeComponent();
        DataContext = _vm;

        Loaded += (_, _) =>
        {
            Session.ContexteChange -= _vm.Recharger;
            Session.ContexteChange += _vm.Recharger;
        };
        Unloaded += (_, _) => Session.ContexteChange -= _vm.Recharger;
    }

    // La jauge se remplit en 0,6 s jusqu'à sa valeur (la valeur est dans Tag)
    private void Jauge_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ProgressBar barre || barre.Tag is not double cible) return;
        barre.BeginAnimation(RangeBase.ValueProperty, new DoubleAnimation(0, cible, TimeSpan.FromMilliseconds(600))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void AjouterPoints_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.EmployeChoisi is not { } choisi) return;
        var fenetre = new AjoutPointsWindow(choisi.id, choisi.nom);
        if (Application.Current.MainWindow is { IsVisible: true } principale)
            fenetre.Owner = principale;
        if (fenetre.ShowDialog() == true)
            _vm.Recharger();
    }

    private void ValiderPrime_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PrimeADecider prime }) _vm.Decider(prime, true);
    }

    private void RefuserPrime_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PrimeADecider prime }) _vm.Decider(prime, false);
    }
}
