using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.Controls;

public partial class BandeauConnexion : UserControl
{
    // Raccourci secret du mini-jeu (S2-44) : Ctrl + Maj + J, depuis n'importe quel écran.
    // Enregistré une fois pour toute l'application : il ne dépend pas de l'affichage du bandeau.
    static BandeauConnexion()
    {
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent,
            new KeyEventHandler(RaccourciJeu));
    }

    private static void RaccourciJeu(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.J || Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Shift)) return;
        if (Session.UtilisateurCourant == null) return;   // pas de jeu sur l'écran de connexion
        e.Handled = true;
        JeuService.Ouvrir();
    }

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

    private void Jouer_Click(object sender, RoutedEventArgs e) => JeuService.Ouvrir();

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
                BoutonJouer.Visibility = Visibility.Visible;
                Visibility = Visibility.Visible;
                break;
            case EtatConnexion.Perdue:
                Zone.Background = Couleur("#B91C1C");
                Message.Text = "Serveur injoignable. Les opérations ne peuvent pas être enregistrées pour l'instant.";
                BoutonReessayer.Visibility = Visibility.Visible;
                BoutonJouer.Visibility = Visibility.Visible;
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