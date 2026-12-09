using System.Windows;
using System.Windows.Controls;
using Cintre.App.Services;

namespace Cintre.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Title = BrandingService.NomApplication;
        PiedFenetre.Text = BrandingService.Signature;

        AppliquerDroits();
        MettreAJourContexte();

        BadgeScanService.Demarrer();
        MettreAJourBoutonTheme(ThemeService.EstSombre);
        ThemeService.ThemeChange += MettreAJourBoutonTheme;

        Session.ContexteChange += OnContexteChange;
        NavigationService.EcranChange += SynchroniserMenu;
        Closed += (_, _) =>
        {
            BadgeScanService.Arreter();
            ThemeService.ThemeChange -= MettreAJourBoutonTheme;
            Session.ContexteChange -= OnContexteChange;
            NavigationService.EcranChange -= SynchroniserMenu;

            // S2-36 : on arrête le suivi d'inactivité quand la fenêtre se ferme
            InactiviteService.DeconnexionDemandee -= DeconnecterParInactivite;
            InactiviteService.Arreter();
        };

        var nom = Session.UtilisateurCourant?.Nom;
        TxtUtilisateur.Text = nom ?? "Non connecté";
        TxtInitiale.Text = string.IsNullOrWhiteSpace(nom) ? "?" : nom.Trim()[..1].ToUpper();

        NavigationService.Initialiser(ZoneContenu);
        ToastService.Initialiser(ZoneToasts);
        NavigationService.Naviguer("Dashboard");
        // S2-38 : palette de commandes (Ctrl+K), disponible depuis n'importe quel écran
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.K
                && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                Cintre.App.Views.CommandPaletteWindow.Ouvrir(this);
                e.Handled = true;
            }
        };

        // S2-36 : déconnexion après inactivité. TEST : 2 minutes. Remettre 15 avant le commit final.
        InactiviteService.DeconnexionDemandee -= DeconnecterParInactivite;
        InactiviteService.DeconnexionDemandee += DeconnecterParInactivite;
        InactiviteService.Demarrer(15);
    }

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string ecran })
            NavigationService.Naviguer(ecran);
    }

    private void Theme_Click(object sender, RoutedEventArgs e) => ThemeService.Basculer();

    // En sombre on propose le soleil (retour au clair), en clair on propose la lune
    private void MettreAJourBoutonTheme(bool sombre)
    {
        IconeTheme.Data = (System.Windows.Media.Geometry)FindResource(sombre ? "IconSoleil" : "IconLune");
        TxtTheme.Text = sombre ? "Mode clair" : "Mode sombre";
    }

    private void Deconnexion_Click(object sender, RoutedEventArgs e)
    {
        Cintre.App.App.Deconnecter();
    }

    // S2-36 : même déconnexion que le bouton, déclenchée par l'inactivité
    private void DeconnecterParInactivite()
    {
        InactiviteService.DeconnexionDemandee -= DeconnecterParInactivite;
        Cintre.App.App.Deconnecter();
    }

    private void SynchroniserMenu(string ecran)
    {
        foreach (var bouton in PanneauMenu.Children.OfType<RadioButton>())
            bouton.IsChecked = (string?)bouton.Tag == ecran;
    }

    // Masque les entrées du menu que le rôle n'a pas le droit d'ouvrir
    private void AppliquerDroits()
    {
        // Un titre de groupe disparaît si aucune entrée n'est visible dessous
        TextBlock? titre = null;
        bool groupeAUneEntree = false;

        void FermerGroupe()     
        {
            if (titre != null)
                titre.Visibility = groupeAUneEntree ? Visibility.Visible : Visibility.Collapsed;
}

        foreach (var element in PanneauMenu.Children)
        {
            if (element is TextBlock { Tag: "TitreMenu" } nouveauTitre)
            {
                FermerGroupe();
                titre = nouveauTitre;
                groupeAUneEntree = false;
            }
            else if (element is RadioButton { Tag: string ecran } bouton)
            {
                bool visible = AuthService.PeutAcceder(ecran);
                bouton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (visible) groupeAUneEntree = true;
            }
        }
        FermerGroupe();
    }

    private void MettreAJourContexte()
    {
        TxtPressing.Text = Session.LibelleContexte;
    }

    // Changement de pressing (choix du SuperAdmin)
    private void OnContexteChange()
    {
        MettreAJourContexte();
        ParametresService.Recharger();
        NavigationService.Rafraichir();
    }
}