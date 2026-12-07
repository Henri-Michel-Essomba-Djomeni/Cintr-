using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Cintre.App.Models;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class MachinesView : UserControl
{
    public MachinesView()
    {
        InitializeComponent();
        DataContext = new MachinesViewModel();
    }
}

// Affiche le badge maintenance uniquement si la date de fin n'est pas encore dépassée
public class EnMaintenanceConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        value is DateTime jusqua && jusqua > DateTime.Now
            ? Visibility.Visible
            : Visibility.Collapsed;

    public object ConvertBack(object value, Type t, object p, CultureInfo c) =>
        throw new NotSupportedException();
}

// Formate l'identifiant du pressing rattaché à la machine (ou Global s'il est absent)
public class PressingLibelleConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        value is int id ? $"Pressing #{id}" : "Tous les pressings";

    public object ConvertBack(object value, Type t, object p, CultureInfo c) =>
        throw new NotSupportedException();
}

// Résume l'état de sauvegarde ou le retard de réplication d'une machine pour sa carte
public class SynchroMachineConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        if (value is not Machine m) return "";

        var parties = new List<string>();
        if (m.DernierBackup is DateTime sauvegarde)
        {
            int minutes = Math.Max(0, (int)Math.Round((DateTime.Now - sauvegarde).TotalMinutes));
            parties.Add(minutes == 0 ? "Dernière sauv. à l'instant" : $"Dernière sauv. il y a {minutes} min");
        }
        if (m.RetardOctets is long retard)
        {
            long ko = Math.Max(0, retard / 1024);
            parties.Add($"Retard réplication {ko} Ko");
        }

        if (parties.Count > 0)
            return string.Join(" · ", parties);

        return m.RoleActuel == "Client" ? "Poste client" : "Aucune donnée de synchronisation";
    }

    public object ConvertBack(object value, Type t, object p, CultureInfo c) =>
        throw new NotSupportedException();
}
