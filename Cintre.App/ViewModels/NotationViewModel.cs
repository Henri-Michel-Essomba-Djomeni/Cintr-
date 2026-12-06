using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Une ligne du classement du mois
public class LigneClassement
{
    public int Rang { get; set; }
    public int UtilisateurId { get; set; }
    public string Nom { get; set; } = "";
    public double Score { get; set; }
    public string ScoreTexte => $"{Score:0} / 100";
    public string Etat => Score < 50 ? "Rouge" : Score <= 80 ? "Orange" : "Vert";
    public string Tendance { get; set; } = "=";          // ▲ ▼ =
    public string HeuresSup { get; set; } = "0 h sup.";
    public BitmapSource? Photo { get; set; }
    public ScoreEmploye Detail { get; set; } = new();
}

// Une des cinq barres de la fiche (présence, ponctualité…)
public class BarreCritere
{
    public string Libelle { get; set; } = "";
    public double Valeur { get; set; }
    public double Maximum { get; set; }
    public string Texte { get; set; } = "";
}

// Propriétaire : Raïssa (S2-43)
public class NotationViewModel : ViewModelBase
{
    private static readonly CultureInfo Fr = new("fr-FR");

    private DateTime _mois = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private LigneClassement? _selection;
    private string _message = "";

    public ObservableCollection<LigneClassement> Classement { get; } = new();
    public ObservableCollection<BarreCritere> Criteres { get; } = new();
    public ObservableCollection<PointManuel> Points { get; } = new();
    public ObservableCollection<PrimeADecider> Primes { get; } = new();

    public ICommand MoisPrecedentCommand { get; }
    public ICommand MoisSuivantCommand { get; }

    public NotationViewModel()
    {
        MoisPrecedentCommand = new RelayCommand(_ => ChangerMois(-1));
        MoisSuivantCommand = new RelayCommand(_ => ChangerMois(1), _ => _mois < MoisCourant);
        Recharger();
    }

    private static DateTime MoisCourant => new(DateTime.Today.Year, DateTime.Today.Month, 1);

    // ---------- Affichage ----------

    public static bool EstAdmin => Session.EstSuperAdmin || Session.EstAdmin;
    public string Titre => EstAdmin ? "Notation et primes" : "Mon score";
    public string LibelleMois => Capitaliser(_mois.ToString("MMMM yyyy", Fr));
    public string Message { get => _message; private set { if (SetProperty(ref _message, value)) OnPropertyChanged(nameof(AMessage)); } }
    public bool AMessage => !string.IsNullOrEmpty(_message);
    public bool AClassement => Classement.Count > 0;
    public bool EstVide => Classement.Count == 0 && !AMessage;
    public bool PeutAjouterPoints => EstAdmin && _selection != null && _mois == MoisCourant;
    public bool APrimes => Primes.Count > 0;
    public bool AFiche => _selection != null;
    public string TitreFiche => _selection == null ? "" : $"Fiche de {_selection.Nom}";
    public string TotalFiche => _selection == null ? "" : $"{_selection.Score:0} / 100";
    public string PointsManuelsTexte => _selection == null ? "" : _selection.Detail.PointsManuels switch
    {
        > 0 => $"Points manuels : +{_selection.Detail.PointsManuels}",
        < 0 => $"Points manuels : {_selection.Detail.PointsManuels}",
        _ => "Points manuels : aucun"
    };
    public bool APoints => Points.Count > 0;

    public LigneClassement? Selection
    {
        get => _selection;
        set
        {
            if (!SetProperty(ref _selection, value)) return;
            ChargerFiche();
        }
    }

    // ---------- Chargement ----------

    public void Recharger()
    {
        var idSelection = _selection?.UtilisateurId;
        Classement.Clear(); Criteres.Clear(); Points.Clear(); Primes.Clear();
        _selection = null;
        Message = "";

        try
        {
            if (Session.UtilisateurCourant == null) return;
            if (EstAdmin && !Session.PeutEcrire)
            {
                Message = "Choisis d'abord un pressing dans le menu pour voir la notation.";
                return;
            }

            ChargerClassement();
            ChargerPrimes();
            _selection = Classement.FirstOrDefault(l => l.UtilisateurId == idSelection) ?? Classement.FirstOrDefault();
        }
        catch (Exception ex)
        {
            Classement.Clear();
            Message = "Impossible de charger la notation : " + ex.Message;
        }

        OnPropertyChanged(nameof(Selection));
        ChargerFiche();
        OnPropertyChanged(nameof(Titre));
        OnPropertyChanged(nameof(LibelleMois));
        OnPropertyChanged(nameof(EstVide));
        OnPropertyChanged(nameof(AClassement));
    }

    private void ChargerClassement()
    {
        // Un employé ne voit que lui-même ; un administrateur voit tous les employés notés de son pressing
        var employes = EstAdmin
            ? EmployeProfilRepository.ListerEmployes().Where(e => e.Role != "Admin").ToList()
            : new List<EmployeLigne> { new() { Id = Session.UtilisateurCourant!.Id, Nom = Session.UtilisateurCourant.Nom } };

        var precedent = _mois.AddMonths(-1);
        var lignes = new List<LigneClassement>();
        foreach (var e in employes)
        {
            ScoreEmploye score;
            try { score = NotationService.CalculerScore(e.Id, _mois.Year, _mois.Month); }
            catch (InvalidOperationException) { continue; }   // compte non noté (administrateur…)

            var ligne = new LigneClassement
            {
                UtilisateurId = e.Id,
                Nom = e.Nom,
                Score = score.Total,
                Detail = score,
                Photo = AvatarService.ObtenirImage(e.Id)
            };

            try
            {
                var avant = NotationService.CalculerScore(e.Id, precedent.Year, precedent.Month);
                ligne.Tendance = score.Total > avant.Total ? "▲" : score.Total < avant.Total ? "▼" : "=";
            }
            catch (Exception) { ligne.Tendance = "="; }

            var sup = PointageService.CalculerMois(e.Id, _mois.Year, _mois.Month).TotalHeuresSup;
            ligne.HeuresSup = sup > 0 ? $"+{sup.ToString("0.#", Fr)} h sup." : "0 h sup.";
            lignes.Add(ligne);
        }

        int rang = 1;
        foreach (var l in lignes.OrderByDescending(l => l.Score).ThenBy(l => l.Nom))
        {
            l.Rang = rang++;
            Classement.Add(l);
        }
    }

    // Les administrateurs voient les propositions de prime ; elles sont créées ici dès qu'un score atteint le seuil
    private void ChargerPrimes()
    {
        if (!EstAdmin) return;
        foreach (var l in Classement)
        {
            try { NotationService.ProposerPrime(l.UtilisateurId, _mois.Year, _mois.Month); }
            catch (Exception) { /* une proposition qui échoue ne bloque pas l'écran */ }
        }
        foreach (var p in EvaluationRepository.ListerAdecider()) Primes.Add(p);
        OnPropertyChanged(nameof(APrimes));
    }

    private void ChargerFiche()
    {
        Criteres.Clear();
        Points.Clear();
        if (_selection != null)
        {
            var d = _selection.Detail;
            Criteres.Add(Barre("Présence", d.Presence, 30));
            Criteres.Add(Barre("Ponctualité", d.Ponctualite, 20));
            Criteres.Add(Barre("Productivité", d.Productivite, 30));
            Criteres.Add(Barre("Qualité", d.Qualite, 10));
            try
            {
                foreach (var p in EvaluationRepository.ListerPoints(_selection.UtilisateurId, _mois)) Points.Add(p);
            }
            catch (Exception ex) { Message = "Points manuels indisponibles : " + ex.Message; }
        }

        OnPropertyChanged(nameof(AFiche));
        OnPropertyChanged(nameof(TitreFiche));
        OnPropertyChanged(nameof(TotalFiche));
        OnPropertyChanged(nameof(PointsManuelsTexte));
        OnPropertyChanged(nameof(APoints));
        OnPropertyChanged(nameof(PeutAjouterPoints));
    }

    private static BarreCritere Barre(string libelle, double valeur, double max) => new()
    {
        Libelle = libelle,
        Valeur = valeur,
        Maximum = max,
        Texte = $"{valeur.ToString("0.#", Fr)} / {max:0}"
    };

    private void ChangerMois(int delta)
    {
        var nouveau = _mois.AddMonths(delta);
        if (nouveau > MoisCourant) return;
        _mois = nouveau;
        Recharger();
    }

    // ---------- Actions (appelées par la vue) ----------

    // Nom de l'employé sélectionné, pour la fenêtre « Ajouter des points »
    public (int id, string nom)? EmployeChoisi => _selection == null ? null : (_selection.UtilisateurId, _selection.Nom);

    public void Decider(PrimeADecider prime, bool valider)
    {
        var verbe = valider ? "valider" : "refuser";
        if (!MessageService.Confirmer($"Voulez-vous {verbe} la prime de {prime.Texte} ?", valider ? "Valider" : "Refuser", !valider))
            return;
        try
        {
            NotationService.DeciderPrime(prime.Id, valider, "");
            MessageService.Succes(valider ? "Prime validée." : "Prime refusée.");
        }
        catch (Exception ex)
        {
            MessageService.Erreur(ex.Message);
        }
        Recharger();
    }

    private static string Capitaliser(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Fr) + s[1..];
}
