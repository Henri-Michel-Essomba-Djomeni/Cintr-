#nullable disable
using System.Windows;
using System.Windows.Input;
using Cintre.App.Models;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

// T54 : fenêtre « Envoyer au client » (dépôt, prêt, retrait)
public partial class EnvoiClientWindow : Window
{
    public EnvoiClientWindow(EvenementNotification evenement, Commande c, Client client)
    {
        InitializeComponent();

        var vm = new EnvoiClientViewModel(evenement, c, client);
        vm.Termine += () => Close();
        DataContext = vm;

        if (Application.Current?.MainWindow != null && Application.Current.MainWindow != this)
            Owner = Application.Current.MainWindow;
    }

    // La fenêtre n'a pas de barre de titre : on la déplace en glissant la carte
    private void Fond_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}