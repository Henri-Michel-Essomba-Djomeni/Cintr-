using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.ViewModels;

// Propriétaire : Valdez (S2-20)
public class MachinesViewModel : ViewModelBase
{
    public ICommand PromouvoirCommand { get; set; } = null!;
    public ICommand MaintenanceCommand { get; set; } = null!;
    public ICommand EligibleCommand { get; set; } = null!;
    public ICommand PrioriteHautCommand { get; set; } = null!;
    public ICommand PrioriteBasCommand { get; set; } = null!;
    public ICommand AfficherScriptSecoursCommand { get; set; } = null!;
}