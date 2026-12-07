using System.Windows;
using System.Windows.Controls;
using Cintre.App.Helpers;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class CaisseView : UserControl
{
    public CaisseView()
    {
        InitializeComponent();
        DataContext = new CaisseViewModel();

        // Le total glisse doucement à l'ouverture de l'écran
        Loaded += (_, _) => AnimationHelper.SlideIn(CarteTotal);
    }

    // Exporte le jour affiché à l'écran, pas forcément aujourd'hui
    private void Exporter_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CaisseViewModel vm) return;

        DateTime jour = vm.Date;
        ExportDialog.Afficher(
            $"caisse_{jour:yyyy-MM-dd}",
            () => ExportPdfService.GenererRapportCaisse(jour),
            () => ExportExcelService.GenererRapportCaisse(jour));
    }
}