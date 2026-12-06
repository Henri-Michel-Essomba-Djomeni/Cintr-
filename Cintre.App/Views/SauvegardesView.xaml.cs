using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Cintre.App.ViewModels;
using Microsoft.Win32;

namespace Cintre.App.Views;

public partial class SauvegardesView : UserControl
{
    private readonly SauvegardesViewModel _vm = new();

    public SauvegardesView()
    {
        InitializeComponent();
        DataContext = _vm;

        // Le ViewModel n'ouvre aucune fenêtre : c'est la vue qui lui prête les siennes
        _vm.Confirmer = ConfirmerRouge;
        _vm.DemanderPhrase = DemanderPhrase;
        _vm.ChoisirFichier = ChoisirFichier;
        _vm.Informer = (titre, message) =>
            MessageBox.Show(Window.GetWindow(this), message, titre, MessageBoxButton.OK, MessageBoxImage.Information);

        // Le compteur animé suit le nombre de sauvegardes de la liste
        _vm.Lignes.CollectionChanged += (_, _) => Compteur.Valeur = _vm.Lignes.Count;

        Loaded += async (_, _) => await _vm.ChargerAsync();
    }

    // Confirmation rouge (fenêtre existante de l'application)
    private bool ConfirmerRouge(string titre, string message)
    {
        var fenetre = new ConfirmationWindow(titre + "\n\n" + message, "Restaurer", true)
        {
            Owner = Window.GetWindow(this)
        };
        return fenetre.ShowDialog() == true;
    }

    private string? ChoisirFichier()
    {
        var boite = new OpenFileDialog
        {
            Title = "Choisir une sauvegarde Cintré",
            Filter = "Sauvegardes Cintré (*.sauv)|*.sauv|Tous les fichiers (*.*)|*.*",
            InitialDirectory = Services.BackupService.ObtenirDossier()
        };
        return boite.ShowDialog(Window.GetWindow(this)) == true ? boite.FileName : null;
    }

    // Saisie de la phrase secrète. saisieDouble = true : création (8 caractères minimum, saisie répétée)
    private string? DemanderPhrase(string titre, bool saisieDouble)
    {
        var fenetre = new Window
        {
            Title = titre,
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = (Brush)FindResource("CarteBrush"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14
        };

        var champ = new PasswordBox { Style = (Style)FindResource("ChampMotDePasse") };
        var confirmation = saisieDouble ? new PasswordBox { Style = (Style)FindResource("ChampMotDePasse") } : null;
        var erreur = new TextBlock { Style = (Style)FindResource("MessageErreur"), TextWrapping = TextWrapping.Wrap };

        var panneau = new StackPanel { Width = 340, Margin = new Thickness(24) };
        panneau.Children.Add(new TextBlock { Text = titre, Style = (Style)FindResource("TitreCarte") });
        panneau.Children.Add(new TextBlock
        {
            Text = saisieDouble
                ? "Au moins 8 caractères. Si tu la perds, les sauvegardes deviennent illisibles."
                : "Entre la phrase secrète utilisée pour chiffrer ce fichier.",
            Style = (Style)FindResource("Legende"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 14)
        });
        panneau.Children.Add(champ);
        if (confirmation != null)
        {
            confirmation.Margin = new Thickness(0, 10, 0, 0);
            panneau.Children.Add(confirmation);
        }
        panneau.Children.Add(erreur);

        var valider = new Button { Content = "Valider", Style = (Style)FindResource("BoutonPrimaire"), IsDefault = true, Margin = new Thickness(10, 0, 0, 0) };
        var annuler = new Button { Content = "Annuler", Style = (Style)FindResource("BoutonSecondaire"), IsCancel = true };
        var boutons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        boutons.Children.Add(annuler);
        boutons.Children.Add(valider);
        panneau.Children.Add(boutons);
        fenetre.Content = panneau;

        string? resultat = null;
        valider.Click += (_, _) =>
        {
            if (saisieDouble)
            {
                if (champ.Password.Length < 8) { erreur.Text = "Au moins 8 caractères."; return; }
                if (champ.Password != confirmation!.Password) { erreur.Text = "Les deux saisies sont différentes."; return; }
            }
            else if (champ.Password.Length == 0) return;

            resultat = champ.Password;
            fenetre.DialogResult = true;
        };

        fenetre.Loaded += (_, _) => champ.Focus();
        fenetre.ShowDialog();
        return resultat;
    }
}