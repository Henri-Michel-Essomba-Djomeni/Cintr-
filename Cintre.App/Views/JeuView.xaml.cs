using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cintre.App.Controls;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.Views;

// Propriétaire : Raïssa (S2-44)
// Onglet « Jeu » : le mini-jeu Cintré Runner. Les touches sont lues sur la fenêtre principale tant
// que l'onglet est affiché ; en le quittant, le jeu se met en pause et plus rien ne tourne.
public partial class JeuView : UserControl
{
    private Window? _fenetre;
    private bool _horsLigne;

    public JeuView()
    {
        InitializeComponent();

        _horsLigne = ConnectionMonitor.Etat != EtatConnexion.Connecte;
        TxtMeilleur.Text = TexteMeilleur(JeuService.ObtenirMeilleurScore());
        TxtScore.Text = TexteScore(0);

        Runner.EtatChange += SurEtat;
        Runner.ScoreChange += score => TxtScore.Text = TexteScore(score);
        SurEtat(Runner.Etat);

        Loaded += (_, _) =>
        {
            ConnectionMonitor.EtatChange -= SurConnexion;
            ConnectionMonitor.EtatChange += SurConnexion;

            _fenetre = Window.GetWindow(this);
            if (_fenetre != null)
            {
                _fenetre.PreviewKeyDown += Fenetre_PreviewKeyDown;
                _fenetre.PreviewKeyUp += Fenetre_PreviewKeyUp;
                _fenetre.Deactivated += Fenetre_Deactivated;
            }
        };
        Unloaded += (_, _) =>
        {
            ConnectionMonitor.EtatChange -= SurConnexion;
            if (_fenetre != null)
            {
                _fenetre.PreviewKeyDown -= Fenetre_PreviewKeyDown;
                _fenetre.PreviewKeyUp -= Fenetre_PreviewKeyUp;
                _fenetre.Deactivated -= Fenetre_Deactivated;
                _fenetre = null;
            }
            Runner.Pause();
        };
    }

    // ---------- Textes ----------

    private static string Milliers(int n) => n.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');
    private static string TexteMeilleur(int n) => "Meilleur " + Milliers(n);
    private static string TexteScore(int n) => "Score " + n.ToString("0000");

    // ---------- État du jeu ----------

    private void SurEtat(EtatJeu etat)
    {
        switch (etat)
        {
            case EtatJeu.Pret:
                Voile.Visibility = Visibility.Visible;
                TxtVoileTitre.Text = "Prêt ?";
                TxtVoileTexte.Text = "Appuyez sur Espace pour commencer";
                BoutonRejouer.Visibility = Visibility.Collapsed;
                break;
            case EtatJeu.Pause:
                Voile.Visibility = Visibility.Visible;
                TxtVoileTitre.Text = "Pause";
                TxtVoileTexte.Text = "Appuyez sur Espace pour reprendre";
                BoutonRejouer.Visibility = Visibility.Collapsed;
                break;
            case EtatJeu.Perdu:
                JeuService.EnregistrerScore(Runner.Score);
                TxtMeilleur.Text = TexteMeilleur(JeuService.ObtenirMeilleurScore());
                Voile.Visibility = Visibility.Visible;
                TxtVoileTitre.Text = "Perdu";
                TxtVoileTexte.Text = $"Score {Milliers(Runner.Score)} · {TexteMeilleur(JeuService.ObtenirMeilleurScore())}";
                BoutonRejouer.Visibility = Visibility.Visible;
                break;
            default:
                Voile.Visibility = Visibility.Collapsed;
                break;
        }
    }

    // ---------- Clavier et souris ----------

    private void Fenetre_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Pas de touches du jeu quand on tape dans un champ de texte
        if (Keyboard.FocusedElement is TextBox) return;

        switch (e.Key)
        {
            case Key.Space:
            case Key.Up:
            case Key.W:
                e.Handled = true;
                if (e.IsRepeat) return;
                Agir();
                break;
            case Key.Down:
            case Key.S:
                e.Handled = true;
                Runner.SeBaisser(true);
                break;
            case Key.Enter when Runner.Etat == EtatJeu.Perdu:
                e.Handled = true;
                if (Runner.PeutRejouer) Runner.Rejouer();
                break;
            case Key.P:
                e.Handled = true;
                if (Runner.Etat == EtatJeu.EnCours) Runner.Pause();
                else if (Runner.Etat == EtatJeu.Pause) Runner.Demarrer();
                break;
        }
    }

    private void Fenetre_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Down or Key.S) Runner.SeBaisser(false);
    }

    // Un clic dans le terrain fait sauter (pratique sans clavier)
    private void Terrain_Clic(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && IsDansBouton(source)) return;
        Agir();
    }

    private static bool IsDansBouton(DependencyObject element)
    {
        for (var courant = element; courant != null; courant = System.Windows.Media.VisualTreeHelper.GetParent(courant))
            if (courant is Button) return true;
        return false;
    }

    // Espace / flèche haut / clic : démarre, reprend, rejoue ou saute selon l'état
    private void Agir()
    {
        switch (Runner.Etat)
        {
            case EtatJeu.Pret:
            case EtatJeu.Pause:
                Runner.Demarrer();
                break;
            case EtatJeu.Perdu:
                if (Runner.PeutRejouer) Runner.Rejouer();
                break;
            default:
                Runner.Sauter();
                break;
        }
    }

    // Si on change de fenêtre, le jeu se met en pause tout seul
    private void Fenetre_Deactivated(object? sender, EventArgs e) => Runner.Pause();

    private void Rejouer_Click(object sender, RoutedEventArgs e)
    {
        if (Runner.PeutRejouer) Runner.Rejouer();
    }

    // ---------- Connexion ----------

    // L'événement arrive d'un autre thread : on repasse par l'interface
    private void SurConnexion(EtatConnexion etat)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (etat != EtatConnexion.Connecte) _horsLigne = true;
            else if (_horsLigne)
            {
                _horsLigne = false;
                BandeauRetabli.Visibility = Visibility.Visible;
            }
        }));
    }

    private void Revenir_Click(object sender, RoutedEventArgs e) => NavigationService.Naviguer("Dashboard");
}
