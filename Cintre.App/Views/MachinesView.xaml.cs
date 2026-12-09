using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Cintre.App.Helpers;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class MachinesView : UserControl
{
    private readonly MachinesViewModel _vm = new();

    public MachinesView()
    {
        InitializeComponent();
        DataContext = _vm;

        _vm.ChoisirDureeMaintenance = DemanderDureeMaintenance;
        _vm.OuvrirScriptsSecours = adressePrincipale =>
        {
            var fenetre = new ScriptsSecoursWindow(adressePrincipale);
            fenetre.ShowDialog();
        };
        _vm.CartesReordonnees += cartes => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            foreach (var carte in cartes)
            {
                if (GrilleMachines.ItemContainerGenerator.ContainerFromItem(carte) is FrameworkElement el)
                    AnimationHelper.SlideIn(el, 280);
            }
        });

        Loaded += async (_, _) =>
        {
            await _vm.ChargerAsync();
            _vm.DemarrerRafraichissement();
        };
        Unloaded += (_, _) => _vm.ArreterRafraichissement();
    }

    // Fenêtre modale simple sur le modèle de SauvegardesView pour choisir la durée de maintenance
    private DateTime? DemanderDureeMaintenance(string nomMachine)
    {
        var fenetre = new Window
        {
            Title = "Mise en maintenance",
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = (Brush)FindResource("CarteBrush"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14
        };

        var panneau = new StackPanel { Width = 340, Margin = new Thickness(24) };
        panneau.Children.Add(new TextBlock { Text = "Mise en maintenance", Style = (Style)FindResource("TitreCarte") });
        panneau.Children.Add(new TextBlock
        {
            Text = $"Pendant combien de temps « {nomMachine} » doit-elle rester en maintenance ?",
            Style = (Style)FindResource("Legende"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 16)
        });

        DateTime? choix = null;
        var styleChoix = (Style)FindResource("BoutonSecondaire");

        void AjouterChoix(string libelle, Func<DateTime> calculerDate)
        {
            var btn = new Button
            {
                Content = libelle,
                Style = styleChoix,
                Margin = new Thickness(0, 8, 0, 0)
            };
            btn.Click += (_, _) =>
            {
                choix = calculerDate();
                fenetre.DialogResult = true;
            };
            panneau.Children.Add(btn);
        }

        AjouterChoix("1 heure", () => DateTime.Now.AddHours(1));
        AjouterChoix("2 heures", () => DateTime.Now.AddHours(2));
        AjouterChoix("4 heures", () => DateTime.Now.AddHours(4));
        AjouterChoix("Jusqu'à demain", () => DateTime.Today.AddDays(1).AddHours(8));

        var annuler = new Button
        {
            Content = "Annuler",
            Style = styleChoix,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        panneau.Children.Add(annuler);

        fenetre.Content = panneau;
        return fenetre.ShowDialog() == true ? choix : null;
    }
}
