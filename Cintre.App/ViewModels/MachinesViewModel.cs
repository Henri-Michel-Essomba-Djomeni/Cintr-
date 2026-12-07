using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Une entrée affichée dans la carte « Journal du cluster »
public class LigneJournalCluster
{
    public string Heure { get; set; } = "";
    public string Texte { get; set; } = "";
}

// Propriétaire : Valdez (S2-20)
public class MachinesViewModel : ViewModelBase
{
    private bool _enChargement;

    public ObservableCollection<Machine> Machines { get; } = new();
    public ObservableCollection<LigneJournalCluster> Journal { get; } = new();

    public bool EnChargement
    {
        get => _enChargement;
        private set
        {
            if (SetProperty(ref _enChargement, value))
                OnPropertyChanged(nameof(EstVide));
        }
    }

    public bool EstVide => !EnChargement && Machines.Count == 0;
    public bool EstSuperAdmin => Session.EstSuperAdmin;

    public ICommand PromouvoirCommand { get; set; } = null!;
    public ICommand MaintenanceCommand { get; set; } = null!;
    public ICommand EligibleCommand { get; set; } = null!;
    public ICommand PrioriteHautCommand { get; set; } = null!;
    public ICommand PrioriteBasCommand { get; set; } = null!;
    public ICommand AfficherScriptSecoursCommand { get; set; } = null!;

    public MachinesViewModel()
    {
        // Les deux actions sensibles (promotion et script de secours) restent désactivées tant qu'elles ne sont pas branchées
        PromouvoirCommand = new RelayCommand(_ => ToastService.Info("Promotion d'une machine : à venir."), _ => false);
        AfficherScriptSecoursCommand = new RelayCommand(_ => ToastService.Info("Aide installation : à venir."), _ => false);
        MaintenanceCommand = new RelayCommand(_ => ToastService.Info("Mode maintenance : à venir."));
        EligibleCommand = new RelayCommand(_ => ToastService.Info("Modification d'éligibilité : à venir."));
        PrioriteHautCommand = new RelayCommand(_ => ToastService.Info("Changement de priorité : à venir."));
        PrioriteBasCommand = new RelayCommand(_ => ToastService.Info("Changement de priorité : à venir."));

        Machines.CollectionChanged += (_, _) => OnPropertyChanged(nameof(EstVide));
        ChargerDonneesFictives();
    }

    // Jeu d'essai visuel en attendant le branchement sur MachineRepository (étape suivante)
    private void ChargerDonneesFictives()
    {
        var maintenant = DateTime.Now;

        Machines.Add(new Machine
        {
            Id = 1,
            Nom = "POSTE-COMPTOIR",
            Adresse = "100.64.0.10",
            PressingId = 1,
            RoleActuel = "Principale",
            EligibleHote = true,
            Priorite = 10,
            EnLigne = true,
            DerniereVue = maintenant,
            DernierBackup = maintenant.AddMinutes(-12),
            VersionApp = "1.0.0"
        });

        Machines.Add(new Machine
        {
            Id = 2,
            Nom = "PC-BUREAU-ADMIN",
            Adresse = "100.64.0.21",
            PressingId = 1,
            RoleActuel = "Secours",
            EligibleHote = true,
            Priorite = 20,
            EnLigne = true,
            DerniereVue = maintenant.AddSeconds(-4),
            RetardOctets = 16 * 1024,
            VersionApp = "1.0.0"
        });

        Machines.Add(new Machine
        {
            Id = 3,
            Nom = "CAISSE-ENTREE",
            Adresse = "100.64.0.35",
            PressingId = 2,
            RoleActuel = "Client",
            EligibleHote = false,
            Priorite = 100,
            EnLigne = false,
            DerniereVue = maintenant.AddHours(-2),
            VersionApp = "1.0.0"
        });

        Machines.Add(new Machine
        {
            Id = 4,
            Nom = "PORTABLE-DIRECTION",
            Adresse = "100.64.0.42",
            PressingId = 2,
            RoleActuel = "Secours",
            EligibleHote = true,
            Priorite = 30,
            EnLigne = true,
            DerniereVue = maintenant.AddSeconds(-6),
            DernierBackup = maintenant.AddMinutes(-45),
            RetardOctets = 0,
            MaintenanceJusqua = maintenant.AddHours(2),
            VersionApp = "1.0.0"
        });

        Journal.Add(new LigneJournalCluster { Heure = "09:15", Texte = "POSTE-COMPTOIR confirmée comme machine Principale." });
        Journal.Add(new LigneJournalCluster { Heure = "09:18", Texte = "PC-BUREAU-ADMIN synchronisée en Secours (retard 16 Ko)." });
        Journal.Add(new LigneJournalCluster { Heure = "09:24", Texte = "PORTABLE-DIRECTION placée en maintenance pour 2 heures." });
    }
}
