using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Une ligne du tableau, avec les textes déjà formatés pour l'affichage
public class LigneSauvegarde
{
    public Sauvegarde Source { get; }
    public string Date { get; }
    public string Taille { get; }
    public string Type { get; }
    public string Machine { get; }
    public string Copies { get; }
    public string Statut { get; }
    public bool EstOk => Source.Statut == "Ok";

    public LigneSauvegarde(Sauvegarde s)
    {
        Source = s;
        Date = string.Format("{0:dd/MM/yyyy HH:mm}", s.CreeLe);
        Taille = SauvegardesViewModel.FormaterTaille(Convert.ToInt64((object?)s.TailleOctets));
        Type = s.Type?.ToString() ?? "";
        Machine = s.Machine ?? "";
        object? copies = s.CopiesVers;
        Copies = copies is IEnumerable<string> liste ? string.Join(", ", liste) : copies?.ToString() ?? "";
        Statut = s.Statut ?? "";
    }
}

// Propriétaire : Valdez (S2-18)
public class SauvegardesViewModel : ViewModelBase
{
    // Branchés par la vue : le ViewModel n'ouvre aucune fenêtre lui-même
    public Func<string, string, bool>? Confirmer { get; set; }          // (titre, message) -> OK ?
    public Func<string, bool, string?>? DemanderPhrase { get; set; }    // (titre, saisieDouble) -> phrase ou null
    public Func<string?>? ChoisirFichier { get; set; }                  // boîte « Ouvrir » -> chemin ou null
    public Action<string, string>? Informer { get; set; }               // (titre, message)

    public ObservableCollection<LigneSauvegarde> Lignes { get; } = new();

    private bool _enChargement;
    private bool _occupe;
    private string _progression = "";
    private string _derniereDate = "Aucune sauvegarde";
    private string _derniereTaille = "";
    private bool _autoActif = true;
    private int _intervalleMinutes = 60;

    public bool EnChargement { get => _enChargement; private set { if (SetProperty(ref _enChargement, value)) OnPropertyChanged(nameof(EstVide)); } }
    public bool Occupe { get => _occupe; private set => SetProperty(ref _occupe, value); }
    public string Progression { get => _progression; private set => SetProperty(ref _progression, value); }
    public string DerniereDate { get => _derniereDate; private set => SetProperty(ref _derniereDate, value); }
    public string DerniereTaille { get => _derniereTaille; private set => SetProperty(ref _derniereTaille, value); }
    public bool EstVide => !EnChargement && Lignes.Count == 0;

    // Réglages de la sauvegarde automatique : branchés sur BackupScheduler à l'étape S2-17
    public bool AutoActif { get => _autoActif; set => SetProperty(ref _autoActif, value); }
    public int IntervalleMinutes { get => _intervalleMinutes; set => SetProperty(ref _intervalleMinutes, Math.Max(5, value)); }

    public bool PeutSauvegarder => Session.EstSuperAdmin || Session.EstAdmin;
    // Une restauration remplace TOUTE la base (tous les pressings) : réservée au SuperAdmin
    public bool PeutRestaurer => Session.EstSuperAdmin;
    public bool PeutDefinirPhrase => Session.EstSuperAdmin;
    public bool PhraseDefinie => BackupService.PhraseDefinie();

    public ICommand ActualiserCommand { get; }
    public ICommand CreerCommand { get; }
    public ICommand RestaurerCommand { get; }
    public ICommand ChoisirFichierCommand { get; }
    public ICommand DefinirPhraseCommand { get; }

    public SauvegardesViewModel()
    {
        ActualiserCommand = new RelayCommand(_ => _ = ChargerAsync(), _ => !Occupe);
        CreerCommand = new RelayCommand(_ => _ = CreerAsync(), _ => !Occupe && PeutSauvegarder);
        RestaurerCommand = new RelayCommand(
            p => { if (p is LigneSauvegarde l) _ = RestaurerAsync(Path.Combine(BackupService.ObtenirDossier(), l.Source.Fichier), false); },
            p => !Occupe && PeutRestaurer && p is LigneSauvegarde { EstOk: true });
        ChoisirFichierCommand = new RelayCommand(
            _ => { var f = ChoisirFichier?.Invoke(); if (!string.IsNullOrEmpty(f)) _ = RestaurerAsync(f, true); },
            _ => !Occupe && PeutRestaurer);
        DefinirPhraseCommand = new RelayCommand(_ => DefinirPhrase(), _ => !Occupe && PeutDefinirPhrase);
    }

    public async Task ChargerAsync()
    {
        EnChargement = true;
        try
        {
            var lignes = await Task.Run(() => SauvegardeRepository.ObtenirToutes().Select(s => new LigneSauvegarde(s)).ToList());
            Lignes.Clear();
            foreach (var l in lignes) Lignes.Add(l);

            var derniere = lignes.FirstOrDefault(l => l.EstOk);
            DerniereDate = derniere?.Date ?? "Aucune sauvegarde";
            DerniereTaille = derniere?.Taille ?? "";
        }
        catch (Exception ex)
        {
            ToastService.Erreur("Impossible de charger les sauvegardes : " + ex.Message);
        }
        finally
        {
            EnChargement = false;
            OnPropertyChanged(nameof(EstVide));
            OnPropertyChanged(nameof(PhraseDefinie));
        }
    }

    private void DefinirPhrase()
    {
        string? phrase = DemanderPhrase?.Invoke("Phrase secrète de chiffrement", true);
        if (string.IsNullOrEmpty(phrase)) return;
        try
        {
            BackupService.DefinirPhrase(phrase);
            ToastService.Succes("Phrase secrète enregistrée.");
            OnPropertyChanged(nameof(PhraseDefinie));
        }
        catch (Exception ex)
        {
            ToastService.Erreur(ex.Message);
        }
    }

    private async Task CreerAsync()
    {
        if (!BackupService.PhraseDefinie())
        {
            ToastService.Erreur(PeutDefinirPhrase
                ? "Définis d'abord la phrase secrète de chiffrement."
                : "La phrase secrète n'est pas définie : demande au SuperAdmin de la définir.");
            return;
        }

        Occupe = true;
        Progression = "Sauvegarde en cours…";
        try
        {
            var s = await BackupService.CreerSauvegardeAsync(false);
            if (s.Statut == "Ok") ToastService.Succes("Sauvegarde créée.");
            else ToastService.Erreur("Sauvegarde échouée : " + s.Detail);
        }
        finally
        {
            Occupe = false;
            Progression = "";
        }
        await ChargerAsync();
    }

    private async Task RestaurerAsync(string fichier, bool depuisFichier)
    {
        if (Confirmer == null) return;

        // Confirmation rouge : la restauration remplace toute la base
        if (!Confirmer("Restaurer cette sauvegarde ?",
            "Cette action REMPLACE toute la base de données (tous les pressings) par le contenu de la sauvegarde. " +
            "Tout ce qui a été saisi depuis sera perdu. Une sauvegarde de sécurité de l'état actuel est faite juste avant. " +
            "L'application redémarrera ensuite."))
            return;

        bool devenirHote = depuisFichier && Confirmer("Devenir l'hôte ?",
            "Cette machine doit-elle devenir l'hôte du cluster après la restauration ? " +
            "Choisis OUI seulement si l'ancienne machine hôte est perdue.");

        // Phrase locale d'abord ; si elle ne convient pas (fichier venant d'ailleurs), on la demande
        string? phrase = BackupService.PhraseDefinie() ? BackupService.ObtenirPhrase() : null;
        if (phrase == null || !await Task.Run(() => RestoreService.VerifierFichier(fichier, phrase).ok))
        {
            phrase = DemanderPhrase?.Invoke("Phrase secrète de cette sauvegarde", false);
            if (string.IsNullOrEmpty(phrase)) return;
        }

        Occupe = true;
        try
        {
            var progres = new Progress<string>(etape => Progression = etape + "…");
            var (ok, message) = await RestoreService.RestaurerAsync(fichier, phrase, devenirHote, progres);

            if (!ok)
            {
                Informer?.Invoke("Restauration échouée", message);
                return;
            }

            Informer?.Invoke("Restauration terminée", message + "\n\nL'application va redémarrer.");
            Redemarrer();
        }
        finally
        {
            Occupe = false;
            Progression = "";
        }
        await ChargerAsync();
    }

    // Après une restauration, utilisateurs, sessions et caches peuvent avoir changé : on repart de zéro
    private static void Redemarrer()
    {
        string? exe = Environment.ProcessPath;
        if (exe != null) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        Application.Current.Shutdown();
    }

    public static string FormaterTaille(long octets) => octets switch
    {
        < 1024 => $"{octets} o",
        < 1024 * 1024 => $"{octets / 1024.0:0.#} Ko",
        < 1024L * 1024 * 1024 => $"{octets / 1024.0 / 1024:0.#} Mo",
        _ => $"{octets / 1024.0 / 1024 / 1024:0.##} Go"
    };
}