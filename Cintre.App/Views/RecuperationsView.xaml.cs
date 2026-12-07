using System.Windows.Controls;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class RecuperationsView : UserControl
{
    private readonly RecuperationsViewModel _vm = new();

    public RecuperationsView()
    {
        InitializeComponent();
        DataContext = _vm;

        // Le code ne reste nulle part quand on quitte l'écran
        Unloaded += (_, _) => _vm.Quitter();
    }
}