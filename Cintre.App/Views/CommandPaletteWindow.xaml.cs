using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Cintre.App.Models;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

// Palette de commandes Ctrl+K (S2-38)
public partial class CommandPaletteWindow : Window
{
    private static CommandPaletteWindow? _ouverte;
    private static bool _registreInitialise;

    private readonly CommandePaletteViewModel _vm;
    private bool _fermeture;

    // Point d'entrée : une seule palette à la fois. Appelé par le raccourci de MainWindow.
    public static void Ouvrir(Window proprietaire)
    {
        if (_ouverte != null)
        {
            _ouverte.Activate();
            return;
        }

        // Les commandes sont enregistrées une fois ; leur visibilité est recalculée à chaque recherche
        if (!_registreInitialise)
        {
            CommandeRegistry.Initialiser();
            _registreInitialise = true;
        }

        var fenetre = new CommandPaletteWindow { Owner = proprietaire };
        _ouverte = fenetre;
        fenetre.Show();
    }

    private CommandPaletteWindow()
    {
        InitializeComponent();
        _vm = new CommandePaletteViewModel();
        DataContext = _vm;

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CommandePaletteViewModel.Selection) && _vm.Selection != null)
                ListeResultats.ScrollIntoView(_vm.Selection);
        };

        Closed += (_, _) =>
        {
            _ouverte = null;
            Owner?.Activate();
        };
    }

    private void Fenetre_Loaded(object sender, RoutedEventArgs e) => TxtRecherche.Focus();

    // Un clic en dehors de la palette la ferme
    private void Fenetre_Deactivated(object? sender, EventArgs e) => Fermer();

    private void Fenetre_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Fermer();
                e.Handled = true;
                break;
            case Key.Down:
                _vm.Descendre();
                e.Handled = true;
                break;
            case Key.Up:
                _vm.Monter();
                e.Handled = true;
                break;
            case Key.Enter:
                Lancer(_vm.Selection);
                e.Handled = true;
                break;
            case Key.K when Keyboard.Modifiers == ModifierKeys.Control:   // Ctrl+K referme la palette
                Fermer();
                e.Handled = true;
                break;
        }
    }

    private void Ligne_Clic(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: CommandePalette commande })
            Lancer(commande);
    }

    private void Fermer()
    {
        if (_fermeture) return;
        _fermeture = true;
        Close();
    }

    // On ferme d'abord la palette, puis on lance la commande : une confirmation
    // ou un changement d'écran ne doit pas s'ouvrir derrière elle.
    private void Lancer(CommandePalette? commande)
    {
        if (commande == null || _fermeture) return;
        Fermer();
        Dispatcher.BeginInvoke(() => CommandePaletteViewModel.Executer(commande), DispatcherPriority.Background);
    }
}