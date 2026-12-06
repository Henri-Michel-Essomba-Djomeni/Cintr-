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

    // Chaque carte glisse doucement à son apparition
    private void Carte_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement el) AnimationHelper.SlideIn(el, 280);
    }
}
