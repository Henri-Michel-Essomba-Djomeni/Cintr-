using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.Controls;

public partial class BandeauConnexion : UserControl
{
    public BandeauConnexion()
    {
        InitializeComponent();
        Loaded += Charge;
        Unloaded += Decharge;
    }

    private void Charge(object sender, RoutedEventArgs e)
    {
        ConnectionMonitor.EtatChange += SurChangement;
        ConnectionMonitor.Demarrer();
        Afficher(ConnectionMonitor.Etat);
    }

    private void Decharge(object sender, RoutedEventArgs e)
    {
        ConnectionMonitor.EtatChange -= SurChangement;
    }

    // L'événement arrive d'un autre thread : on repasse par l'interface
    private void SurChangement(EtatConnexion etat)
    {
        Dispatcher.BeginInvoke(new Action(() => Afficher(etat)));
    }

    private void Afficher(EtatConnexion etat)
    {
        switch (etat)
        {
            case EtatConnexion.Reconnexion:
                Zone.Background = Couleur("#B45309");
                Message.Text = "Connexion au serveur perdue. Reconnexion en cours…";
                BoutonReessayer.Visibility = Visibility.Collapsed;
                Visibility = Visibility.Visible;
                break;
            case EtatConnexion.Perdue:
                Zone.Background = Couleur("#B91C1C");
                Message.Text = "Serveur injoignable. Les opérations ne peuvent pas être enregistrées pour l'instant.";
                BoutonReessayer.Visibility = Visibility.Visible;
                Visibility = Visibility.Visible;
                break;
            default:
                Visibility = Visibility.Collapsed;
                break;
        }
    }

    private static Brush Couleur(string hex) =>
        new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    private void Reessayer_Click(object sender, RoutedEventArgs e)
    {
        ConnectionMonitor.ReessayerMaintenant();
    }
}