using System.Windows;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        Title = BrandingService.NomApplication + " - Connexion";

        var vm = new LoginViewModel();
        // La fenêtre dit seulement « connexion réussie » : c'est App qui ouvre la fenêtre principale
        vm.ConnexionReussie += () => DialogResult = true;
        DataContext = vm;

        Loaded += (_, _) => TxtLogin.Focus();
    }
}