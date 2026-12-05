using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.ViewModels;

// Propriétaire : Essomba (S2-04)
public class ActivationViewModel : ViewModelBase
{
    public ICommand InstallerCommand { get; set; } = null!;
}