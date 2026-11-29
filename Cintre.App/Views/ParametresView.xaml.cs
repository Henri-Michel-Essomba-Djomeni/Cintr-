using System.Windows.Controls;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class ParametresView : UserControl
{
    public ParametresView()
    {
        InitializeComponent();

        var vm = new ParametresViewModel();
        DataContext = vm;

        // Un PasswordBox ne se lie pas directement : on recopie le mot de passe dans le ViewModel
        MdpEmail.PasswordChanged += (_, _) => vm.MotDePasseEmail = MdpEmail.Password;
        vm.EffacerMotDePasseEmail += () => MdpEmail.Clear();
    }
}