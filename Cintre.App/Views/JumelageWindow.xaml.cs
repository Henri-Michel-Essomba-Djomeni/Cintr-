using System.Windows;
using System.Windows.Media;
using Cintre.App.Helpers;
using Cintre.App.Services;

namespace Cintre.App.Views;

/// Fenêtre modale affichant le QR code de jumelage pour connecter un téléphone au serveur de scan.
/// Fermer cette fenêtre n'arrête pas le serveur : les scans continuent tant que l'écran Retrait est ouvert.
public partial class JumelageWindow : Window
{
    public JumelageWindow()
    {
        InitializeComponent();

        var url = ScanServeurService.ObtenirUrlJumelage();
        if (string.IsNullOrEmpty(url))
        {
            // Pas de réseau : on affiche l'état vide à la place du QR
            EtatVide.Visibility = Visibility.Visible;
            return;
        }

        PanneauQr.Visibility = Visibility.Visible;

        // QR de l'URL de jumelage avec 6 pixels par module, affiché en 220 px
        ImageQr.Source = QrHelper.GenererQr(url, 6);
        ChampUrl.Text = url;

        ScanServeurService.TelephoneConnecte += OnTelephoneConnecte;
        ScanServeurService.TicketRecu += OnTicketRecu;

        // Se désabonner à la fermeture pour éviter toute fuite mémoire
        Closed += (_, _) =>
        {
            ScanServeurService.TelephoneConnecte -= OnTelephoneConnecte;
            ScanServeurService.TicketRecu -= OnTicketRecu;
        };
    }

    /// Passe l'indicateur de « En attente du téléphone… » à « Téléphone connecté ».
    private void OnTelephoneConnecte()
    {
        if (!IsLoaded) return;

        SpinnerAttente.EstActif = false;
        SpinnerAttente.Visibility = Visibility.Collapsed;
        PointConnecte.Visibility = Visibility.Visible;
        TexteEtat.Text = "Téléphone connecté";
        TexteEtat.Foreground = TryFindResource("SuccesBrush") as Brush ?? TexteEtat.Foreground;
    }

    /// Ferme automatiquement la modale dès le premier ticket scanné pour laisser voir le détail sans toucher au PC.
    private void OnTicketRecu(string _)
    {
        if (!IsLoaded) return;
        Close();
    }
}
