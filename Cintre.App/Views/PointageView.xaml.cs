using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class PointageView : UserControl
{
    private readonly PointageViewModel _vm = new();

    public PointageView()
    {
        InitializeComponent();
        DataContext = _vm;

        Loaded += (_, _) =>
        {
            _vm.Demarrer();
            Session.ContexteChange -= _vm.Recharger;
            Session.ContexteChange += _vm.Recharger;
            // Sur cet écran, un badge scanné (champ, webcam, téléphone) sert à pointer
            BadgeScanService.GestionnaireBadge = _vm.GererBadge;
            ChampScan.Focus();
        };
        Unloaded += (_, _) =>
        {
            _vm.Arreter();
            Session.ContexteChange -= _vm.Recharger;
            if (BadgeScanService.GestionnaireBadge == (Func<Cintre.App.Models.EmployeProfil, bool>)_vm.GererBadge)
                BadgeScanService.GestionnaireBadge = null;
        };
    }

    // Une douchette USB tape le texte du badge puis Entrée
    private void ChampScan_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        _vm.ValiderScan();
        ChampScan.Focus();
    }

    private void Webcam_Click(object sender, RoutedEventArgs e) => BadgeScanService.OuvrirScanWebcam();

    private void PointerLigne_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LignePointage ligne })
            _vm.PointerLigne(ligne);
    }

    // Correction manuelle d'un pointage (administrateurs)
    private void Corriger_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: LignePointage ligne }) return;
        if (ligne.PointageId == null)
        {
            Services.MessageService.Info("Aucun pointage à corriger aujourd'hui pour cet employé.");
            return;
        }

        var fenetre = new CorrectionPointageWindow(ligne);
        if (Application.Current.MainWindow is { IsVisible: true } principale)
            fenetre.Owner = principale;
        if (fenetre.ShowDialog() == true)
            _vm.Recharger();
    }
}
