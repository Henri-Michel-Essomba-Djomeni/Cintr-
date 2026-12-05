using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.ViewModels;

// Propriétaire : Valdez (S2-18)
public class SauvegardesViewModel : ViewModelBase
{
    public ICommand CreerCommand { get; set; } = null!;
    public ICommand RestaurerCommand { get; set; } = null!;
    public ICommand SupprimerCommand { get; set; } = null!;
    public ICommand ChoisirFichierCommand { get; set; } = null!;
}