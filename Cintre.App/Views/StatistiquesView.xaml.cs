using System.Windows;
using System.Windows.Controls;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class StatistiquesView : UserControl
{
    private readonly StatistiquesViewModel _vm = new();

    public StatistiquesView()
    {
        InitializeComponent();
        DataContext = _vm;

        // L'écran se recharge à chaque changement de pressing et se désabonne à sa fermeture
        Loaded += (_, _) =>
        {
            Session.ContexteChange -= _vm.Recharger;
            Session.ContexteChange += _vm.Recharger;
        };
        Unloaded += (_, _) => Session.ContexteChange -= _vm.Recharger;
    }

    // Exporte les chiffres du jour et la recette de la période affichée
    private void Exporter_Click(object sender, RoutedEventArgs e)
    {
        var colonnes = new[] { "Indicateur", "Valeur" };

        // Les compteurs sont convertis en entiers : sinon ils s'afficheraient « 5 FCFA »
        var lignes = new List<object?[]>
        {
            new object?[] { "Dépôts du jour", (int)_vm.DepotsJour },
            new object?[] { "Retraits du jour", (int)_vm.RetraitsJour },
            new object?[] { "Recette du jour", _vm.RecetteJour },
            new object?[] { "Commandes en retard", (int)_vm.EnRetard },
            new object?[] { "Prêts non retirés", (int)_vm.PretsNonRetires },
            new object?[] { "Impayés", _vm.Impayes }
        };

        foreach (var p in _vm.Recettes ?? new())
            lignes.Add(new object?[] { "Recette · " + p.Libelle, Convert.ToDecimal(p.Valeur) });

        string sousTitre = $"{Session.LibelleContexte}  ·  {_vm.TextePeriode}";
        ExportDialog.Afficher(
            $"statistiques_{DateTime.Today:yyyy-MM-dd}",
            () => ExportPdfService.GenererTableau("Statistiques", sousTitre, colonnes, lignes, _vm.TexteTotal),
            () => ExportExcelService.GenererTableau("Statistiques", colonnes, lignes));
    }
}