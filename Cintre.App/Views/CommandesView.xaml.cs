using Cintre.App.Helpers;
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Cintre.App.Models;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class CommandesView : UserControl
{
    public CommandesView()
    {
        InitializeComponent();
        AnimationHelper.FadeIn(this);
        DataContext = new CommandesViewModel();
    }

    // le badge rouge "En retard" pulse doucement pour attirer l'oeil
    private void BadgeRetard_Loaded(object sender, RoutedEventArgs e)
    {
        AnimationHelper.Pulse((FrameworkElement)sender);
    }

    // Exporte exactement ce que l'écran affiche (filtre de statut et recherche compris)
    private void Exporter_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CommandesViewModel vm) return;

        var commandes = vm.Commandes.ToList();
        if (commandes.Count == 0)
        {
            MessageService.Info("Aucune commande à exporter.");
            return;
        }

        var colonnes = new[] { "Ticket", "Client", "Dépôt", "Statut", "Total", "Payé", "Reste" };
        var lignes = commandes.Select(c => new object?[]
        {
            c.NumeroTicket, c.ClientNom, c.DateDepot, LibelleStatut(c.Statut),
            c.MontantTotal, c.MontantPaye, c.Reste
        }).ToList();

        string sousTitre = $"{commandes.Count} commande(s)  ·  {DateTime.Today:dd/MM/yyyy}";
        ExportDialog.Afficher(
            $"commandes_{DateTime.Today:yyyy-MM-dd}",
            () => ExportPdfService.GenererTableau("Commandes", sousTitre, colonnes, lignes),
            () => ExportExcelService.GenererTableau("Commandes", colonnes, lignes));
    }

    private static string LibelleStatut(StatutCommande statut) => statut switch
    {
        StatutCommande.Recu => "Reçu",
        StatutCommande.EnTraitement => "En traitement",
        StatutCommande.Pret => "Prêt",
        StatutCommande.Retire => "Retiré",
        StatutCommande.Annule => "Annulé",
        _ => statut.ToString()
    };
}

// Affiche les statuts en français lisible
public class StatutTexteConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => (value?.ToString()) switch
    {
        "Recu" => "Reçu", "EnTraitement" => "En traitement", "Pret" => "Prêt",
        "Retire" => "Retiré", "Annule" => "Annulé", _ => value?.ToString() ?? ""
    };
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}