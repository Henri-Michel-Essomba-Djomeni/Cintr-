using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows.Input;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;
using Microsoft.Win32;

namespace Cintre.App.ViewModels;

// Propriétaire : Hugo (S2-31)
public class AuditViewModel : ViewModelBase
{
    private const int Taille = 50;
    private const string TousUtilisateurs = "(Tous les utilisateurs)";
    private const string ToutesActions = "(Toutes les actions)";

    public FiltreAudit Filtre { get; set; } = new();
    public ObservableCollection<EntreeAudit> Entrees { get; } = new();

    public List<UtilisateurAudit> Utilisateurs { get; } = new();
    public List<string> Actions { get; } = new();

    private UtilisateurAudit? _utilisateurChoisi;
    public UtilisateurAudit? UtilisateurChoisi
    {
        get => _utilisateurChoisi;
        set => SetProperty(ref _utilisateurChoisi, value);
    }

    private string? _actionChoisie;
    public string? ActionChoisie
    {
        get => _actionChoisie;
        set => SetProperty(ref _actionChoisie, value);
    }

    private int _pageCourante = 1;
    public int PageCourante
    {
        get => _pageCourante;
        set { SetProperty(ref _pageCourante, value); OnPropertyChanged(nameof(Resume)); }
    }

    private int _totalPages = 1;
    public int TotalPages
    {
        get => _totalPages;
        set { SetProperty(ref _totalPages, value); OnPropertyChanged(nameof(Resume)); }
    }

    private int _total;
    public int Total
    {
        get => _total;
        set { SetProperty(ref _total, value); OnPropertyChanged(nameof(Resume)); }
    }

    public string Resume => $"{Total} entrée(s) — page {PageCourante} / {TotalPages}";

    public ICommand RechercherCommand { get; set; } = null!;
    public ICommand PagePrecedenteCommand { get; set; } = null!;
    public ICommand PageSuivanteCommand { get; set; } = null!;
    public ICommand ExporterCommand { get; set; } = null!;

    public AuditViewModel()
    {
        RechercherCommand = new RelayCommand(_ => Rechercher());
        PagePrecedenteCommand = new RelayCommand(_ => AllerA(PageCourante - 1));
        PageSuivanteCommand = new RelayCommand(_ => AllerA(PageCourante + 1));
        ExporterCommand = new RelayCommand(_ => Exporter());

        ChargerListes();
        Rechercher();
    }

    private void ChargerListes()
    {
        try
        {
            Utilisateurs.Add(new UtilisateurAudit { Id = 0, Nom = TousUtilisateurs });
            Utilisateurs.AddRange(AuditRepository.ListerUtilisateurs());
            Actions.Add(ToutesActions);
            Actions.AddRange(AuditRepository.ListerActions());
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Audit : " + ex.Message);
        }
        UtilisateurChoisi = Utilisateurs.FirstOrDefault();
        ActionChoisie = Actions.FirstOrDefault();
    }

    // Nouvelle recherche : retour à la page 1
    private void Rechercher()
    {
        AppliquerListes();
        try
        {
            Total = AuditRepository.Compter(Filtre);
            TotalPages = Math.Max(1, (int)Math.Ceiling(Total / (double)Taille));
            PageCourante = 1;
            Charger();
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Audit : " + ex.Message);
        }
    }

    private void AllerA(int page)
    {
        if (page < 1 || page > TotalPages) return;
        PageCourante = page;
        try { Charger(); }
        catch (Exception ex) { MessageService.Erreur("Audit : " + ex.Message); }
    }

    private void Charger()
    {
        Entrees.Clear();
        foreach (var e in AuditRepository.Rechercher(Filtre, PageCourante, Taille))
            Entrees.Add(e);
    }

    // Traduit les choix des listes dans le filtre
    private void AppliquerListes()
    {
        Filtre.UtilisateurId = UtilisateurChoisi is { Id: > 0 } u ? u.Id : null;
        Filtre.Action = ActionChoisie is null || ActionChoisie == ToutesActions ? null : ActionChoisie;
    }

    // Exporte toutes les lignes correspondant au filtre (pas seulement la page affichée)
    private void Exporter()
    {
        try
        {
            AppliquerListes();
            var dialogue = new SaveFileDialog
            {
                Filter = "Fichier CSV (.csv)|.csv",
                FileName = $"audit_{DateTime.Now:yyyyMMdd_HHmm}.csv"
            };
            if (dialogue.ShowDialog() != true) return;

            var lignes = AuditRepository.Rechercher(Filtre, 1, 100000);
            var sb = new StringBuilder();
            sb.AppendLine("Date;Utilisateur;Rôle;Action;Entité;Identifiant;Détails;Machine");
            foreach (var e in lignes)
            {
                sb.AppendLine(string.Join(";", new[]
                {
                    e.CreeLe.ToString("dd/MM/yyyy HH:mm:ss"),
                    Csv(e.UtilisateurNom), Csv(e.Role), Csv(e.Action),
                    Csv(e.Entite), Csv(e.EntiteId), Csv(e.Details), Csv(e.Machine)
                }));
            }
            File.WriteAllText(dialogue.FileName, sb.ToString(), new UTF8Encoding(true));
            ToastService.Succes($"{lignes.Count} ligne(s) exportée(s)");
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Export : " + ex.Message);
        }
    }

    private static string Csv(string? texte)
    {
        if (string.IsNullOrEmpty(texte)) return "";
        return "\"" + texte.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
    }
}