using System.Windows;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class ActivationWindow : Window
{
    public ActivationWindow()
    {
        InitializeComponent();

        var vm = new ActivationViewModel();
        vm.ActivationReussie += () =>
        {
            MessageBox.Show(this, vm.Message, "Licence installée", MessageBoxButton.OK, MessageBoxImage.Information);
            try { DialogResult = true; }
            catch (InvalidOperationException) { Close(); }   // fenêtre ouverte sans ShowDialog
        };
        DataContext = vm;
    }
}