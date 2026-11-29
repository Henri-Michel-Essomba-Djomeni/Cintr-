using System.Windows.Controls;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class StatistiquesView : UserControl
{
    private readonly StatistiquesViewModel _vm = new();

    public StatistiquesView()
    {
        InitializeComponent();
        DataContext = _vm;

        // L'écran se recharge à chaque changement de pressing et se désabonne à sa fermeture
        Loaded += (_, _) =>
        {
            Session.ContexteChange -= _vm.Recharger;
            Session.ContexteChange += _vm.Recharger;
        };
        Unloaded += (_, _) => Session.ContexteChange -= _vm.Recharger;
    }
}
