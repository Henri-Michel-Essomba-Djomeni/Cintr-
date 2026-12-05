using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.ViewModels;

// Propriétaire : Hugo (S2-31)
public class AuditViewModel : ViewModelBase
{
    public FiltreAudit Filtre { get; set; } = new();
    public ObservableCollection<EntreeAudit> Entrees { get; } = new();

    private int _pageCourante = 1;
    public int PageCourante { get => _pageCourante; set => SetProperty(ref _pageCourante, value); }

    private int _totalPages = 1;
    public int TotalPages { get => _totalPages; set => SetProperty(ref _totalPages, value); }

    public ICommand RechercherCommand { get; set; } = null!;
    public ICommand PagePrecedenteCommand { get; set; } = null!;
    public ICommand PageSuivanteCommand { get; set; } = null!;
    public ICommand ExporterCommand { get; set; } = null!;
}