using System.Windows;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();

        var vm = new LoginViewModel();
        // La fenêtre se contente de dire « connexion réussie » : c'est App qui ouvre la fenêtre principale
        vm.ConnexionReussie += () => DialogResult = true;
        DataContext = vm;

        Loaded += (_, _) => TxtLogin.Focus();
    }
}