using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Cintre.App.Services;

// Propriétaire : Belvian (S2-36)
// Déconnecte après N minutes sans clic ni touche, avec un avertissement 60 secondes avant.
// MainWindow appelle Demarrer au démarrage et fait la déconnexion quand DeconnexionDemandee se déclenche.
public static class InactiviteService
{
    public const int SecondesAvertissement = 60;

    private static DispatcherTimer? _minuteur;
    private static DateTime _derniereActivite = DateTime.Now;
    private static int _minutes = 15;
    private static bool _avertissementVisible;
    private static FenetreAvertissement? _avertissement;
    private static bool _enCours;

    // MainWindow s'abonne à cet événement : il ferme la session quand il se déclenche
    public static event Action? DeconnexionDemandee;

    public static void Demarrer(int minutes)
    {
        _minutes = Math.Max(1, minutes);
        _derniereActivite = DateTime.Now;
        _avertissementVisible = false;

        // Les « -= » évitent de s'abonner deux fois si MainWindow est recréé
        InputManager.Current.PreProcessInput -= SurActivite;
        InputManager.Current.PreProcessInput += SurActivite;

        if (_minuteur == null)
        {
            _minuteur = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _minuteur.Tick += (_, _) => Verifier();
        }
        _minuteur.Start();
        _enCours = true;
    }

    public static void Arreter()
    {
        _enCours = false;
        _minuteur?.Stop();
        InputManager.Current.PreProcessInput -= SurActivite;
        FermerAvertissement();
    }

    // Chaque clic, chaque touche, chaque mouvement de souris : tout remet le compteur à zéro
    private static void SurActivite(object? sender, PreProcessInputEventArgs e)
    {
        _derniereActivite = DateTime.Now;
        if (_avertissementVisible) FermerAvertissement();
    }

    private static void Verifier()
    {
        if (!_enCours) return;

        var ecoule = DateTime.Now - _derniereActivite;
        var limite = TimeSpan.FromMinutes(_minutes);

        if (ecoule >= limite)
        {
            // Temps écoulé : on prévient MainWindow, qui ferme la session
            _enCours = false;
            _minuteur?.Stop();
            FermerAvertissement();
            DeconnexionDemandee?.Invoke();
            return;
        }

        var restant = limite - ecoule;
        if (restant.TotalSeconds <= SecondesAvertissement)
        {
            if (!_avertissementVisible)
                AfficherAvertissement((int)restant.TotalSeconds);
            else if (_avertissement is FenetreAvertissement fenetre)
                fenetre.MettreAJour((int)restant.TotalSeconds);
        }
    }

    private static void AfficherAvertissement(int secondesRestantes)
    {
        _avertissement = new FenetreAvertissement();
        _avertissement.MettreAJour(secondesRestantes);
        _avertissement.Show();
        _avertissementVisible = true;
    }

    private static void FermerAvertissement()
    {
        _avertissementVisible = false;
        _avertissement?.Close();
        _avertissement = null;
    }
}

// Petite fenêtre d'avertissement : fond rouge, compte à rebours visible, sans bordure.
// Écrite en code (sans XAML) pour rester dans ce seul fichier.
internal class FenetreAvertissement : Window
{
    private readonly TextBlock _texte = new()
    {
        TextWrapping = TextWrapping.Wrap,
        FontSize = 14,
        TextAlignment = TextAlignment.Center,
        Foreground = Brushes.White
    };

    public FenetreAvertissement()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = 460;
        SizeToContent = SizeToContent.Height;

        // La couleur « danger » du thème, avec un rouge de secours si la ressource n'existe pas
        Background = Application.Current.TryFindResource("DangerBrush") as Brush
                     ?? new SolidColorBrush(Color.FromRgb(0xB3, 0x26, 0x1E));

        Content = new Border { Padding = new Thickness(24), Child = _texte };
    }

    public void MettreAJour(int secondesRestantes)
    {
        _texte.Text = "Vous allez être déconnecté dans " + secondesRestantes +
                      " secondes. Bougez la souris ou appuyez sur une touche pour rester connecté.";
    }
}