using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Cintre.App.Services;

namespace Cintre.App.Controls;

// Bleu : essai gratuit. Jaune : la licence expire bientôt. Rouge : période de grâce.
public partial class BandeauLicence : UserControl
{
    public BandeauLicence()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            LicenceService.LicenceChangee += Actualiser;
            ThemeService.ThemeChange += OnThemeChange;
            Actualiser();
        };
        Unloaded += (_, _) =>
        {
            LicenceService.LicenceChangee -= Actualiser;
            ThemeService.ThemeChange -= OnThemeChange;
        };
    }

    private void OnThemeChange(bool sombre) => Actualiser();

    public void Actualiser()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(Actualiser);
            return;
        }

        var (texte, niveau) = LicenceGuard.ObtenirBandeau();
        if (niveau == NiveauBandeau.Aucun)
        {
            Visibility = Visibility.Collapsed;
            return;
        }

        bool sombre = ThemeService.EstSombre;
        var (fond, encre) = niveau switch
        {
            NiveauBandeau.Info => sombre ? ("#16324D", "#9CC7F0") : ("#E6F0FA", "#1F5C99"),
            NiveauBandeau.Avertissement => sombre ? ("#3A2F10", "#F5C86B") : ("#FFF6E0", "#8A5A00"),
            _ => sombre ? ("#3D1F1F", "#F29B93") : ("#FBEAEA", "#C0392B")
        };

        Fond.Background = Pinceau(fond);
        Texte.Foreground = Pinceau(encre);
        Texte.Text = texte;
        BtnDetails.Visibility = AuthService.PeutAcceder("Licence") ? Visibility.Visible : Visibility.Collapsed;
        Visibility = Visibility.Visible;
    }

    private static Brush Pinceau(string couleur) => (Brush)new BrushConverter().ConvertFromString(couleur)!;

    private void Details_Click(object sender, RoutedEventArgs e) => NavigationService.Naviguer("Licence");
}