using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using Cintre.App.Data;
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

// Enveloppe observable d'une Machine pour mettre à jour les cartes sur place sans clignotement
public class CarteMachine : ViewModelBase
{
    private string _nom = "";
    private string _adresse = "";
    private string _roleActuel = "Client";
    private string _pressingNom = "Sans pressing";
    private string _etatSynchro = "";
    private bool _enLigne;
    private bool _eligibleHote;
    private bool _enMaintenance;
    private int _priorite = 100;

    public Machine Source { get; private set; }
    public int Id => Source.Id;

    public string Nom { get => _nom; private set => SetProperty(ref _nom, value); }
    public string Adresse { get => _adresse; private set => SetProperty(ref _adresse, value); }
    public string RoleActuel { get => _roleActuel; private set => SetProperty(ref _roleActuel, value); }
    public string PressingNom { get => _pressingNom; private set => SetProperty(ref _pressingNom, value); }
    public string EtatSynchro { get => _etatSynchro; private set => SetProperty(ref _etatSynchro, value); }
    public bool EnLigne { get => _enLigne; private set => SetProperty(ref _enLigne, value); }
    public bool EligibleHote { get => _eligibleHote; private set => SetProperty(ref _eligibleHote, value); }
    public int Priorite { get => _priorite; private set => SetProperty(ref _priorite, value); }

    public bool EnMaintenance
    {
        get => _enMaintenance;
        private set
        {
            if (SetProperty(ref _enMaintenance, value))
                OnPropertyChanged(nameof(TexteBoutonMaintenance));
        }
    }

    public string TexteBoutonMaintenance => EnMaintenance ? "Sortir de maintenance" : "Maintenance";

    public CarteMachine(Machine m, string pressingNom)
    {
        Source = m;
        MettreAJour(m, pressingNom);
    }

    // Actualise uniquement les champs qui ont changé afin que WPF ne redessine pas toute la carte
    public void MettreAJour(Machine m, string pressingNom)
    {
        Source = m;
        Nom = m.Nom;
        Adresse = m.Adresse;
        RoleActuel = m.RoleActuel;
        PressingNom = pressingNom;
        EtatSynchro = FormaterSynchro(m);
        EnLigne = m.EnLigne;
        EligibleHote = m.EligibleHote;
        Priorite = m.Priorite;
        EnMaintenance = m.MaintenanceJusqua is DateTime jusqua && jusqua > DateTime.Now;
    }

    // Force la case à revenir à son vrai état si l'appel en base a été refusé
    public void RevenirEtatEligible() => OnPropertyChanged(nameof(EligibleHote));

    private static string FormaterSynchro(Machine m)
    {
        var parties = new List<string>();
        if (m.DernierBackup is DateTime sauvegarde)
        {
            int minutes = Math.Max(0, (int)Math.Round((DateTime.Now - sauvegarde).TotalMinutes));
            parties.Add(minutes == 0 ? "Dernière sauv. à l'instant" : $"Dernière sauv. il y a {minutes} min");
        }
        if (m.RetardOctets is long retard)
        {
            long ko = Math.Max(0, retard / 1024);
            parties.Add($"Retard réplication {ko} Ko");
        }

        if (parties.Count > 0)
            return string.Join(" · ", parties);

        return m.RoleActuel == "Client" ? "Poste client" : "Aucune donnée de synchronisation";
    }
}

// Propriétaire : Valdez (S2-20)
public class MachinesViewModel : ViewModelBase
{
    private readonly DispatcherTimer _minuteur = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly SemaphoreSlim _verrouChargement = new(1, 1);
    private Dictionary<int, string>? _cachePressings;
    private bool _enChargement;
    private bool _actionEnCours;

    // Fourni par la vue : fenêtre de choix de durée pour la mise en maintenance
    public Func<string, DateTime?>? ChoisirDureeMaintenance { get; set; }

    // Fourni par la vue : fenêtre des scripts d'installation principale / secours
    public Action<string?>? OuvrirScriptsSecours { get; set; }

    // Notifie la vue des cartes déplacées après un changement de priorité pour lancer l'animation
    public event Action<List<CarteMachine>>? CartesReordonnees;

    public ObservableCollection<CarteMachine> Machines { get; } = new();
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
    public bool JournalVide => Journal.Count == 0;

    public string MessageVide => Session.EstSuperAdmin
        ? "Les postes connectés au cluster apparaîtront ici dès leur démarrage."
        : "Aucune machine n'est rattachée à ce pressing.";

    public ICommand PromouvoirCommand { get; set; } = null!;
    public ICommand MaintenanceCommand { get; set; } = null!;
    public ICommand EligibleCommand { get; set; } = null!;
    public ICommand PrioriteHautCommand { get; set; } = null!;
    public ICommand PrioriteBasCommand { get; set; } = null!;
    public ICommand AfficherScriptSecoursCommand { get; set; } = null!;

    public MachinesViewModel()
    {
        // Promotion manuelle réservée au SuperAdmin sur un poste en ligne, hors maintenance et pas déjà Principal
        PromouvoirCommand = new RelayCommand(
            p => _ = PromouvoirAsync(p),
            p => !_actionEnCours && Session.EstSuperAdmin && p is CarteMachine c
                 && c.EnLigne && !c.EnMaintenance && c.RoleActuel != "Principale");
        AfficherScriptSecoursCommand = new RelayCommand(_ =>
        {
            var adressePrincipale = Machines.FirstOrDefault(m => m.RoleActuel == "Principale")?.Adresse;
            OuvrirScriptsSecours?.Invoke(adressePrincipale);
        });

        MaintenanceCommand = new RelayCommand(
            p => _ = BasculerMaintenanceAsync(p),
            p => !_actionEnCours && p is CarteMachine);
        EligibleCommand = new RelayCommand(
            p => _ = BasculerEligibiliteAsync(p),
            p => !_actionEnCours && Session.EstSuperAdmin && p is CarteMachine);
        PrioriteHautCommand = new RelayCommand(
            p => _ = DeplacerPrioriteAsync(p, -1),
            p => PeutDeplacerPriorite(p, -1));
        PrioriteBasCommand = new RelayCommand(
            p => _ = DeplacerPrioriteAsync(p, +1),
            p => PeutDeplacerPriorite(p, +1));

        Machines.CollectionChanged += (_, _) => OnPropertyChanged(nameof(EstVide));
        Journal.CollectionChanged += (_, _) => OnPropertyChanged(nameof(JournalVide));
        _minuteur.Tick += async (_, _) => await RafraichirSilencieusementAsync();
    }

    public Task ChargerAsync() =>
        ChargerDepuisBaseAsync(afficherSpinner: Machines.Count == 0, signalerErreur: true, attendreVerrou: true, animerReordonnancement: false);

    public void DemarrerRafraichissement() => _minuteur.Start();
    public void ArreterRafraichissement() => _minuteur.Stop();

    private Task RafraichirSilencieusementAsync() =>
        ChargerDepuisBaseAsync(afficherSpinner: false, signalerErreur: false, attendreVerrou: false, animerReordonnancement: false);

    private async Task ChargerDepuisBaseAsync(bool afficherSpinner, bool signalerErreur, bool attendreVerrou, bool animerReordonnancement)
    {
        bool pris = attendreVerrou
            ? await _verrouChargement.WaitAsync(Timeout.Infinite)
            : await _verrouChargement.WaitAsync(0);
        if (!pris)
            return;

        if (afficherSpinner)
            EnChargement = true;

        try
        {
            var chargerPressings = _cachePressings == null;
            var resultat = await Task.Run(() =>
            {
                Dictionary<int, string>? pressings = null;
                if (chargerPressings)
                {
                    try
                    {
                        pressings = PressingRepository.ObtenirTous(false).ToDictionary(p => p.Id, p => p.Nom);
                    }
                    catch
                    {
                        // Si la lecture des pressings échoue, on affichera « Sans pressing » et on réessayera plus tard
                    }
                }

                var machines = MachineRepository.ObtenirToutes();
                var evenements = MachineRepository.ObtenirDerniersEvenements(20);
                return (machines, evenements, pressings);
            });

            if (resultat.pressings != null)
                _cachePressings = resultat.pressings;

            AppliquerDonnees(resultat.machines, resultat.evenements, animerReordonnancement);
        }
        catch (Exception ex)
        {
            if (signalerErreur)
                ToastService.Erreur("Impossible de charger les machines : " + ex.Message);
        }
        finally
        {
            _verrouChargement.Release();
            if (afficherSpinner)
                EnChargement = false;
            OnPropertyChanged(nameof(EstVide));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void AppliquerDonnees(
        List<Machine> machinesBrutes,
        List<LigneJournalCluster> evenements,
        bool animerReordonnancement)
    {
        // Visibilité : toutes pour le SuperAdmin, uniquement celles du pressing courant pour un Admin
        var filtrees = Session.EstSuperAdmin
            ? machinesBrutes
            : machinesBrutes.Where(m => m.PressingId == Session.PressingCourantId).ToList();

        var idsPresents = filtrees.Select(m => m.Id).ToHashSet();
        for (int i = Machines.Count - 1; i >= 0; i--)
        {
            if (!idsPresents.Contains(Machines[i].Id))
                Machines.RemoveAt(i);
        }

        var deplacees = new List<CarteMachine>();
        for (int i = 0; i < filtrees.Count; i++)
        {
            var m = filtrees[i];
            string pressingNom = ObtenirNomPressing(m.PressingId);

            int indexActuel = -1;
            for (int j = 0; j < Machines.Count; j++)
            {
                if (Machines[j].Id == m.Id)
                {
                    indexActuel = j;
                    break;
                }
            }

            if (indexActuel >= 0)
            {
                var carte = Machines[indexActuel];
                carte.MettreAJour(m, pressingNom);
                if (indexActuel != i)
                {
                    Machines.Move(indexActuel, i);
                    deplacees.Add(carte);
                }
            }
            else
            {
                Machines.Insert(i, new CarteMachine(m, pressingNom));
            }
        }

        MettreAJourJournal(evenements);

        if (animerReordonnancement && deplacees.Count > 0)
            CartesReordonnees?.Invoke(deplacees);
    }

    private void MettreAJourJournal(List<LigneJournalCluster> evenements)
    {
        bool identique = Journal.Count == evenements.Count
            && !Journal.Where((l, idx) => l.Heure != evenements[idx].Heure || l.Texte != evenements[idx].Texte).Any();
        if (identique)
            return;

        Journal.Clear();
        foreach (var e in evenements)
            Journal.Add(e);
    }

    private string ObtenirNomPressing(int? pressingId)
    {
        if (pressingId is int id && _cachePressings != null && _cachePressings.TryGetValue(id, out var nom)
            && !string.IsNullOrWhiteSpace(nom))
            return nom;
        return "Sans pressing";
    }

    private bool PeutDeplacerPriorite(object? param, int direction)
    {
        if (_actionEnCours || !Session.EstSuperAdmin || param is not CarteMachine carte)
            return false;

        int index = Machines.IndexOf(carte);
        int cible = index + direction;
        return index >= 0 && cible >= 0 && cible < Machines.Count;
    }

    private async Task BasculerEligibiliteAsync(object? param)
    {
        if (_actionEnCours || param is not CarteMachine carte)
            return;

        _actionEnCours = true;
        CommandManager.InvalidateRequerySuggested();
        bool nouvelEtat = !carte.EligibleHote;
        try
        {
            await Task.Run(() => MachineRepository.DefinirEligibilite(carte.Id, nouvelEtat, carte.Priorite));
        }
        catch (UnauthorizedAccessException ex)
        {
            carte.RevenirEtatEligible();
            ToastService.Erreur(ex.Message);
            return;
        }
        catch (Exception ex)
        {
            carte.RevenirEtatEligible();
            ToastService.Erreur("Impossible de modifier l'éligibilité : " + ex.Message);
            return;
        }
        finally
        {
            _actionEnCours = false;
            CommandManager.InvalidateRequerySuggested();
        }

        await ChargerDepuisBaseAsync(afficherSpinner: false, signalerErreur: true, attendreVerrou: true, animerReordonnancement: false);
    }

    private async Task DeplacerPrioriteAsync(object? param, int direction)
    {
        if (_actionEnCours || param is not CarteMachine carte)
            return;

        int index = Machines.IndexOf(carte);
        int indexVoisin = index + direction;
        if (index < 0 || indexVoisin < 0 || indexVoisin >= Machines.Count)
            return;

        _actionEnCours = true;
        CommandManager.InvalidateRequerySuggested();
        var liste = Machines.ToList();
        var voisine = liste[indexVoisin];

        try
        {
            await Task.Run(() =>
            {
                var priorites = liste.Select(c => c.Priorite).ToArray();

                // Si au moins deux machines ont la même priorité, on renumérote d'abord (10, 20, 30...) pour garantir un échange net
                if (priorites.Distinct().Count() != priorites.Length)
                {
                    for (int k = 0; k < liste.Count; k++)
                    {
                        priorites[k] = (k + 1) * 10;
                        MachineRepository.DefinirEligibilite(liste[k].Id, liste[k].EligibleHote, priorites[k]);
                    }
                }

                MachineRepository.DefinirEligibilite(carte.Id, carte.EligibleHote, priorites[indexVoisin]);
                MachineRepository.DefinirEligibilite(voisine.Id, voisine.EligibleHote, priorites[index]);
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            ToastService.Erreur(ex.Message);
            return;
        }
        catch (Exception ex)
        {
            ToastService.Erreur("Impossible de changer la priorité : " + ex.Message);
            return;
        }
        finally
        {
            _actionEnCours = false;
            CommandManager.InvalidateRequerySuggested();
        }

        await ChargerDepuisBaseAsync(afficherSpinner: false, signalerErreur: true, attendreVerrou: true, animerReordonnancement: true);
    }

    private async Task BasculerMaintenanceAsync(object? param)
    {
        if (_actionEnCours || param is not CarteMachine carte)
            return;

        _actionEnCours = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            if (carte.EnMaintenance)
            {
                await Task.Run(() => MachineRepository.SortirDeMaintenance(carte.Id));
                ToastService.Succes($"« {carte.Nom} » est sortie de maintenance.");
            }
            else
            {
                DateTime? jusqua = ChoisirDureeMaintenance?.Invoke(carte.Nom);
                if (jusqua is null)
                    return;

                await Task.Run(() => MachineRepository.MettreEnMaintenance(carte.Id, jusqua.Value));
                ToastService.Succes($"« {carte.Nom} » mise en maintenance.");
            }
        }
        catch (Exception ex)
        {
            ToastService.Erreur("Action maintenance impossible : " + ex.Message);
            return;
        }
        finally
        {
            _actionEnCours = false;
            CommandManager.InvalidateRequerySuggested();
        }

        await ChargerDepuisBaseAsync(afficherSpinner: false, signalerErreur: true, attendreVerrou: true, animerReordonnancement: false);
    }

    private async Task PromouvoirAsync(object? param)
    {
        if (_actionEnCours || !Session.EstSuperAdmin || param is not CarteMachine carte)
            return;
        if (!carte.EnLigne || carte.EnMaintenance || carte.RoleActuel == "Principale")
            return;

        bool confirme = MessageService.Confirmer(
            $"Promouvoir « {carte.Nom} » ({carte.Adresse}) comme machine principale du cluster ?\n\n" +
            "L'ancienne machine principale devra être basculée en secours.",
            "Promouvoir",
            danger: true);
        if (!confirme)
            return;

        // Bloque les autres actions sur la carte pendant l'exécution de la promotion
        _actionEnCours = true;
        CommandManager.InvalidateRequerySuggested();
        bool reussi = false;
        try
        {
            await Task.Run(() => FailoverCoordinator.PromouvoirManuellement(carte.Id));
            reussi = true;
        }
        catch (NotImplementedException)
        {
            ToastService.Info("Promotion pas encore disponible (haute disponibilité en cours de livraison)");
        }
        catch (Exception ex)
        {
            ToastService.Erreur("Impossible de promouvoir cette machine : " + ex.Message);
        }
        finally
        {
            _actionEnCours = false;
            CommandManager.InvalidateRequerySuggested();
        }

        if (reussi)
        {
            ToastService.Succes($"Nouvel hôte : {carte.Nom}");
            await ChargerDepuisBaseAsync(afficherSpinner: false, signalerErreur: true, attendreVerrou: true, animerReordonnancement: false);
        }
    }
}
