using System.Windows.Controls;
using System.Windows.Threading;
using Cintre.App.Helpers;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class RetraitView : UserControl
{
    public RetraitView()
    {
        InitializeComponent();

        var vm = new RetraitViewModel();
        // Animation de succès quand le linge est remis
        vm.RetraitReussi += () => AnimationHelper.SlideIn(BandeauSucces);
        // Après chaque recherche ou retrait, le curseur revient dans le champ du ticket
        vm.FocusTicketDemande += RedonnerFocusAuTicket;
        DataContext = vm;

        // Le curseur est dans le champ dès l'ouverture : le lecteur peut scanner sans clic
        Loaded += (_, _) =>
        {
            RedonnerFocusAuTicket();
            // S'abonner aux scans du téléphone uniquement pendant que l'écran Retrait est affiché (T51)
            vm.SAbonnerAuScanMobile();
        };

        // Se désabonner quand on quitte l'écran pour ignorer les scans hors Retrait et éviter toute fuite (T51)
        Unloaded += (_, _) => vm.SeDesabonnerDuScanMobile();
    }

    // Le focus est redonné après le traitement du clic, sinon le bouton le reprendrait.
    // SelectAll : le scan suivant remplace l'ancien texte au lieu de s'y ajouter.
    private void RedonnerFocusAuTicket()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!IsLoaded) return;
            ChampTicket.Focus();
            ChampTicket.SelectAll();
        }));
    }
}
