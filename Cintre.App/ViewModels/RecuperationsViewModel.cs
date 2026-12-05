using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.ViewModels;

// Propriétaire : Belvian (S2-34)
public class RecuperationsViewModel : ViewModelBase
{
    public ICommand GenererCommand { get; set; } = null!;
    public ICommand EnvoyerWhatsAppCommand { get; set; } = null!;
    public ICommand RefuserCommand { get; set; } = null!;
}