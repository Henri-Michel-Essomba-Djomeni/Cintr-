using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Une ligne du tableau « Aujourd'hui » : un employé et ce qu'il a fait aujourd'hui
public class LignePointage
{
    public int UtilisateurId { get; set; }
    public string Nom { get; set; } = "";
    public string Arrivee { get; set; } = "—";
    public string Depart { get; set; } = "—";
    public string Duree { get; set; } = "—";
    public string HeuresSup { get; set; } = "—";
    public string Etat { get; set; } = "";
    public string EtatType { get; set; } = "Attente";   // Ok, Retard, Absent, Attente (couleur de la pastille)
    public long? PointageId { get; set; }                // première ligne du jour (celle qu'on corrige)
    public DateTime Jour { get; set; }
    public DateTime? ArriveeDate { get; set; }
    public DateTime? DepartDate { get; set; }
}

// Propriétaire : Raïssa (S2-42)
public class PointageViewModel : ViewModelBase
{
    private readonly DispatcherTimer _horloge = new() { Interval = TimeSpan.FromSeconds(1) };
    private static readonly CultureInfo Fr = new("fr-FR");

    private string _heure = "";
    private string _etatPersonnel = "";
    private string _texteScan = "";
    private EmployeLigne? _employeMois;
    private DateTime _mois = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private string _totauxMois = "";
    private string _heureDebutTexte = "", _toleranceTexte = "", _heuresJourTexte = "";

    public ObservableCollection<LignePointage> Lignes { get; } = new();
    public ObservableCollection<EmployeLigne> Employes { get; } = new();
    public ObservableCollection<JourCalendrier> Jours { get; } = new();

    public ICommand PointerMoiCommand { get; }
    public ICommand MoisPrecedentCommand { get; }
    public ICommand MoisSuivantCommand { get; }
    public ICommand EnregistrerReglagesCommand { get; }

    public PointageViewModel()
    {
        PointerMoiCommand = new RelayCommand(_ => PointerMoi());
        MoisPrecedentCommand = new RelayCommand(_ => ChangerMois(-1));
        MoisSuivantCommand = new RelayCommand(_ => ChangerMois(1));
        EnregistrerReglagesCommand = new RelayCommand(_ => EnregistrerReglages());

        _horloge.Tick += (_, _) => MettreAJourHeure();
        MettreAJourHeure();
        _horloge.Start();

        Recharger();
    }

    // L'écran arrête l'horloge à sa fermeture
    public void Arreter() => _horloge.Stop();
    public void Demarrer() { MettreAJourHeure(); _horloge.Start(); }

    // ---------- Affichage ----------

    public string Heure { get => _heure; private set => SetProperty(ref _heure, value); }
    public string EtatPersonnel { get => _etatPersonnel; private set => SetProperty(ref _etatPersonnel, value); }
    public string TotauxMois { get => _totauxMois; private set => SetProperty(ref _totauxMois, value); }
    public string LibelleMois => Capitaliser(_mois.ToString("MMMM yyyy", Fr));
    public bool EstVide => Lignes.Count == 0;

    public string TexteScan
    {
        get => _texteScan;
        set { if (SetProperty(ref _texteScan, value)) OnPropertyChanged(nameof(IndiceScanVisible)); }
    }
    public bool IndiceScanVisible => string.IsNullOrEmpty(_texteScan);

    public EmployeLigne? EmployeMois
    {
        get => _employeMois;
        set { if (SetProperty(ref _employeMois, value)) ChargerMois(); }
    }

    // Réglages : visibles pour le SuperAdmin seulement
    public bool PeutRegler => Session.EstSuperAdmin;
    public string HeureDebutTexte { get => _heureDebutTexte; set => SetProperty(ref _heureDebutTexte, value); }
    public string ToleranceTexte { get => _toleranceTexte; set => SetProperty(ref _toleranceTexte, value); }
    public string HeuresJourTexte { get => _heuresJourTexte; set => SetProperty(ref _heuresJourTexte, value); }

    private void MettreAJourHeure()
        => Heure = Capitaliser(DateTime.Now.ToString("dddd d MMMM yyyy · HH:mm:ss", Fr));

    private static string Capitaliser(string t) => t.Length == 0 ? t : char.ToUpper(t[0], Fr) + t[1..];

    // ---------- Chargement ----------

    // Appelée à l'ouverture, après chaque pointage et à chaque changement de pressing
    public void Recharger()
    {
        try
        {
            ChargerReglages();
            ChargerEmployes();
            ChargerAujourdhui();
            ChargerEtatPersonnel();
            ChargerMois();
            OnPropertyChanged(nameof(PeutRegler));
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Impossible de charger le pointage : " + ex.Message);
        }
    }

    private void ChargerEmployes()
    {
        var precedent = _employeMois?.Id;
        Employes.Clear();
        foreach (var e in EmployeProfilRepository.ListerEmployes()) Employes.Add(e);

        var moi = Session.UtilisateurCourant?.Id;
        _employeMois = Employes.FirstOrDefault(e => e.Id == precedent)
                       ?? Employes.FirstOrDefault(e => e.Id == moi)
                       ?? Employes.FirstOrDefault();
        OnPropertyChanged(nameof(EmployeMois));
    }

    // Tous les employés : arrivée, départ, durée, heures sup., pastille d'état
    private void ChargerAujourdhui()
    {
        Lignes.Clear();
        var maintenant = DateTime.Now;
        var r = PointageService.LireReglages();
        var lignes = PointageRepository.Lister(maintenant.Date, maintenant.Date.AddDays(1));
        var limite = maintenant.Date + r.HeureDebut + TimeSpan.FromMinutes(r.ToleranceMinutes);

        foreach (var e in Employes)
        {
            var duJour = lignes.Where(l => l.UtilisateurId == e.Id).OrderBy(l => l.Arrivee).ToList();
            var ligne = new LignePointage { UtilisateurId = e.Id, Nom = e.Nom, Jour = maintenant.Date };

            if (duJour.Count == 0)
            {
                ligne.Etat = maintenant > limite ? "absent" : "pas encore arrivé";
                ligne.EtatType = maintenant > limite ? "Absent" : "Attente";
            }
            else
            {
                var resume = PointageService.Resumer(duJour, r, maintenant);
                var premiere = duJour[0];
                var derniere = duJour[^1];
                ligne.PointageId = premiere.Id;
                ligne.ArriveeDate = premiere.Arrivee;
                ligne.DepartDate = derniere.Depart;
                ligne.Arrivee = premiere.Arrivee.ToString("HH:mm");
                ligne.Depart = derniere.Depart?.ToString("HH:mm") ?? "—";
                ligne.Duree = PointageService.FormaterDuree(resume.Duree);
                ligne.HeuresSup = resume.HeuresSup > TimeSpan.Zero ? PointageService.FormaterDuree(resume.HeuresSup) : "—";

                if (resume.Retard > TimeSpan.Zero)
                {
                    ligne.Etat = $"retard {(int)Math.Round(resume.Retard.TotalMinutes)} min";
                    ligne.EtatType = "Retard";
                }
                else
                {
                    ligne.Etat = "à l'heure";
                    ligne.EtatType = "Ok";
                }
            }
            Lignes.Add(ligne);
        }
        OnPropertyChanged(nameof(EstVide));
    }

    // « Arrivée 08:02 » pour la personne connectée
    private void ChargerEtatPersonnel()
    {
        var moi = Session.UtilisateurCourant?.Id;
        if (moi == null) { EtatPersonnel = ""; return; }

        var aujourdhui = DateTime.Today;
        var mesLignes = PointageRepository.Lister(aujourdhui, aujourdhui.AddDays(1), moi);
        if (mesLignes.Count == 0) { EtatPersonnel = "Vous n'avez pas encore pointé aujourd'hui"; return; }

        var derniere = mesLignes[^1];
        EtatPersonnel = derniere.Depart == null
            ? $"Arrivée {derniere.Arrivee:HH:mm}"
            : $"Départ {derniere.Depart:HH:mm}";
    }

    // Calendrier et totaux du mois pour l'employé choisi
    private void ChargerMois()
    {
        Jours.Clear();
        OnPropertyChanged(nameof(LibelleMois));
        if (_employeMois == null) { TotauxMois = ""; return; }

        try
        {
            var (resume, jours) = PointageService.DetailMois(_employeMois.Id, _mois.Year, _mois.Month);
            foreach (var j in jours) Jours.Add(j);
            TotauxMois = $"Présent {resume.JoursPresents} j · Retards {resume.Retards} · " +
                         $"Total {resume.TotalHeures:0.#} h · Heures sup. {resume.TotalHeuresSup:0.#} h";
        }
        catch (Exception ex)
        {
            TotauxMois = "";
            MessageService.Erreur("Impossible de charger le mois : " + ex.Message);
        }
    }

    private void ChangerMois(int delta)
    {
        _mois = _mois.AddMonths(delta);
        ChargerMois();
    }

    // ---------- Pointer ----------

    private void PointerMoi()
    {
        var moi = Session.UtilisateurCourant?.Id;
        if (moi != null) Pointer(moi.Value, "Manuel");
    }

    // Bouton « Pointer » d'une ligne (à la main)
    public void PointerLigne(LignePointage ligne) => Pointer(ligne.UtilisateurId, "Manuel");

    public void Pointer(int utilisateurId, string mode)
    {
        var (ok, message) = PointageService.Pointer(utilisateurId, mode);
        if (ok) MessageService.Succes(message); else MessageService.Erreur(message);
        Recharger();
    }

    // Texte tapé dans le champ de scan (douchette USB : texte puis Entrée)
    public void ValiderScan()
    {
        var texte = TexteScan;
        TexteScan = "";
        if (!string.IsNullOrWhiteSpace(texte))
            BadgeScanService.Scanner(texte);   // passe par GererBadge, car l'écran s'est déclaré gestionnaire
    }

    // Badge reconnu (champ, webcam ou téléphone) : on pointe l'employé
    public bool GererBadge(EmployeProfil profil)
    {
        Pointer(profil.UtilisateurId, "Badge");
        return true;
    }

    // ---------- Réglages ----------

    private void ChargerReglages()
    {
        var r = PointageService.LireReglages();
        HeureDebutTexte = r.HeureDebut.ToString(@"hh\:mm");
        ToleranceTexte = r.ToleranceMinutes.ToString(CultureInfo.InvariantCulture);
        HeuresJourTexte = r.HeuresParJour.ToString(CultureInfo.InvariantCulture);
    }

    private void EnregistrerReglages()
    {
        if (!TimeSpan.TryParseExact(HeureDebutTexte.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out var debut)
            || debut >= TimeSpan.FromDays(1))
        {
            MessageService.Erreur("Heure de début invalide : écrivez par exemple 08:00.");
            return;
        }
        if (!int.TryParse(ToleranceTexte.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tolerance)
            || tolerance < 0 || tolerance > 120)
        {
            MessageService.Erreur("Tolérance invalide : un nombre de minutes entre 0 et 120.");
            return;
        }
        if (!double.TryParse(HeuresJourTexte.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var heures)
            || heures <= 0 || heures > 24)
        {
            MessageService.Erreur("Heures normales invalides : un nombre entre 1 et 24.");
            return;
        }

        try
        {
            PointageService.EnregistrerReglages(new ReglagesPointage
            {
                HeureDebut = debut,
                ToleranceMinutes = tolerance,
                HeuresParJour = heures
            });
            MessageService.Succes("Réglages du pointage enregistrés.");
            Recharger();
        }
        catch (Exception ex)
        {
            MessageService.Erreur(ex.Message);
        }
    }
}
