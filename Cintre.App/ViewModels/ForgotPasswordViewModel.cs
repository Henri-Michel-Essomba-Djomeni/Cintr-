using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.ViewModels;

// Propriétaire : Belvian (S2-33)
public class ForgotPasswordViewModel : ViewModelBase
{
    public ICommand DemanderCommand { get; set; } = null!;
    public ICommand ValiderCommand { get; set; } = null!;
}