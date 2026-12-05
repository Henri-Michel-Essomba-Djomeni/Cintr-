using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.ViewModels;

// Propriétaire : Hugo (S2-26)
public class RappelsViewModel : ViewModelBase
{
    public ICommand RelancerCommand { get; set; } = null!;
}