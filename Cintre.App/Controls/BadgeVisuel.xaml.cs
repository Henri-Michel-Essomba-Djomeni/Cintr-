using System.Windows;
using System.Windows.Controls;
using Cintre.App.Models;

namespace Cintre.App.Controls;

// Badge employé : 323 x 204 pixels logiques à 96 dpi = 85,5 x 54 mm. Dessiné pour l'impression (toujours clair).
public partial class BadgeVisuel : UserControl
{
    public const double LargeurLogique = 323;
    public const double HauteurLogique = 204;

    public BadgeVisuel()
    {
        InitializeComponent();
    }

    // Remplit le badge et choisit la face à montrer
    public void Afficher(BadgeDonnees donnees, bool recto)
    {
        DataContext = donnees;
        Recto.Visibility = recto ? Visibility.Visible : Visibility.Collapsed;
        Verso.Visibility = recto ? Visibility.Collapsed : Visibility.Visible;

        ImgLogo.Source = donnees.Logo;
        ImgLogo.Visibility = donnees.Logo != null ? Visibility.Visible : Visibility.Collapsed;
        IconeCintre.Visibility = donnees.Logo != null ? Visibility.Collapsed : Visibility.Visible;
    }
}
