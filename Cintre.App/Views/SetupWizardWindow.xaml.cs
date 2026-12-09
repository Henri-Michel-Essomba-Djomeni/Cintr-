using System.Windows;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class SetupWizardWindow : Window
{
    public SetupWizardWindow()
    {
        InitializeComponent();
        DataContext = new SetupWizardViewModel();
    }

    private void PhraseBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SetupWizardViewModel vm)
            vm.Phrase = PhraseBox.Password;
    }

    private void BtnAnnuler_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void BtnTerminer_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
