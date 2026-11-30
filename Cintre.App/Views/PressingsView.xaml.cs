using System.Windows;
using System.Windows.Controls;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class PressingsView : UserControl
{
    private readonly PressingsViewModel _vm = new();

    public PressingsView()
    {
        InitializeComponent();
        DataContext = _vm;

        // Le ViewModel demande de vider les mots de passe (après une création, un changement de ligne)
        _vm.EffacerMotsDePasse += () =>
        {
            MdpAdmin.Clear();
            MdpConfirmation.Clear();
        };
    }

    // Les PasswordBox ne se lient pas : on recopie leur contenu dans le ViewModel
    private void Mdp_Changed(object sender, RoutedEventArgs e)
    {
        _vm.MotDePasseAdmin = MdpAdmin.Password;
        _vm.ConfirmationAdmin = MdpConfirmation.Password;
    }
}