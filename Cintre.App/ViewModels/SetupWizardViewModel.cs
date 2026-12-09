using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Propriétaire : Essomba (S2-06). Assistant d'installation : voir la fiche S2-06
public class SetupWizardViewModel : ViewModelBase
{
    public const string MessageAdministrateur = "Relance Cintré en tant qu'administrateur";

    private SetupConfig? _config;
    private string _cheminFichier = "";
    private string _phrase = "";
    private string _motDePasseAdminPostgres;
    private string _message = "";

    public SetupWizardViewModel()
    {
        EstAdministrateur = EstAdminWindows();
        _message = EstAdministrateur ? "" : MessageAdministrateur;
        _motDePasseAdminPostgres = GenererMotDePasseAleatoire(24);

        Etapes = new ObservableCollection<SetupEtape>
        {
            CreerEtape("Fichier", _ =>
            {
                var config = ChargerConfig();
                return Task.FromResult($"Fichier vérifié : {config.Pressings.Count} pressing(s).");
            }),
            CreerEtape("Vérifications", async _ =>
            {
                var prerequis = await Task.Run(SetupService.DetecterPrerequis);
                return string.Join(" ; ", prerequis.Select(p =>
                    $"{p.Nom} : {(p.Present ? "OK" : "manquant")}{(!string.IsNullOrWhiteSpace(p.Detail) ? " - " + p.Detail : "")}"));
            }),
            CreerEtape("Installation", async etape =>
            {
                var progres = new Progress<string>(texte => etape.Message = texte);
                var config = ChargerConfig();
                await SetupService.InstallerPostgresAsync(progres, MotDePasseAdminPostgres, config.Serveur.Port);
                await SetupService.InstallerTailscaleAsync(progres);
                await Task.Run(SetupService.OuvrirPareFeu);
                return "PostgreSQL, Tailscale et pare-feu prêts.";
            }),
            CreerEtape("Base", async _ =>
            {
                var config = ChargerConfig();
                await SetupService.CreerBaseAsync(config, MotDePasseAdminPostgres);
                EcrireAppSettings(config);
                DbConnectionFactory.ReinitialiserHote();
                await Task.Run(DatabaseInitializer.Initialiser);
                return "Base de données prête.";
            }),
            CreerEtape("Pressings", async _ =>
            {
                var config = ChargerConfig();
                await Task.Run(() => SetupService.CreerPressingsEtAdmins(config));
                return $"{config.Pressings.Count} pressing(s) et administrateur(s) prêts.";
            }),
            CreerEtape("Terminé", _ => Task.FromResult("Installation terminée."))
        };

        ChoisirFichierCommand = new RelayCommand(_ => ChoisirFichier());
    }

    public ObservableCollection<SetupEtape> Etapes { get; }

    public bool EstAdministrateur { get; }

    public bool PeutExecuter => EstAdministrateur;

    public int TotalEtapes => Etapes.Count;

    public int Progression => Etapes.Count(e => e.Statut == StatutEtape.Reussi);

    public bool PeutTerminer => EstAdministrateur && Etapes.All(e => e.Statut == StatutEtape.Reussi);

    public ICommand ChoisirFichierCommand { get; }

    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public string CheminFichier
    {
        get => _cheminFichier;
        set
        {
            if (!SetProperty(ref _cheminFichier, value)) return;
            _config = null;
        }
    }

    public string Phrase
    {
        get => _phrase;
        set
        {
            if (!SetProperty(ref _phrase, value)) return;
            _config = null;
        }
    }

    // Mot de passe administrateur PostgreSQL, affiché en clair pour le technicien ; jamais écrit sur disque ni journalisé.
    public string MotDePasseAdminPostgres
    {
        get => _motDePasseAdminPostgres;
        set => SetProperty(ref _motDePasseAdminPostgres, value ?? "");
    }

    private SetupEtape CreerEtape(string nom, Func<SetupEtape, Task<string>> action)
    {
        var etape = new SetupEtape { Nom = nom };
        var commande = new RelayCommand(
            async _ => await ExecuterEtapeAsync(etape, () => action(etape)),
            _ => EstAdministrateur && etape.Statut != StatutEtape.EnCours);
        etape.ExecuterCommand = commande;
        etape.ReessayerCommand = commande;
        return etape;
    }

    private async Task ExecuterEtapeAsync(SetupEtape etape, Func<Task<string>> action)
    {
        if (!EstAdministrateur)
        {
            Message = MessageAdministrateur;
            return;
        }
        if (etape.Statut == StatutEtape.EnCours) return;

        etape.Statut = StatutEtape.EnCours;
        etape.Message = "En cours...";
        MettreAJour();

        try
        {
            string resultat = await action();
            etape.Statut = StatutEtape.Reussi;
            etape.Message = resultat;
        }
        catch (Exception ex)
        {
            etape.Statut = StatutEtape.Erreur;
            etape.Message = MessageErreur(ex);
            // Journal sans contenu sensible ; le détail utilisable reste affiché sur l'étape.
            Journal.Ecrire("Assistant d'installation - " + etape.Nom, new InvalidOperationException(ex.GetType().Name));
        }
        finally
        {
            MettreAJour();
        }
    }

    private SetupConfig ChargerConfig()
    {
        if (_config != null) return _config;

        if (string.IsNullOrWhiteSpace(CheminFichier))
            throw new InvalidOperationException("Choisis le fichier .cintre-setup.");
        if (string.IsNullOrEmpty(Phrase))
            throw new InvalidOperationException("Saisis la phrase de chiffrement.");

        var config = SetupService.LireFichierSetup(CheminFichier, Phrase)
                     ?? throw new InvalidOperationException(
                         "Fichier invalide, modifié, phrase incorrecte ou signature fausse.");
        _config = config;

        string cheminComplet = Path.GetFullPath(CheminFichier);
        SetupService.DossierCleUsb = Path.GetDirectoryName(cheminComplet);
        return config;
    }

    private void ChoisirFichier()
    {
        if (!EstAdministrateur)
        {
            Message = MessageAdministrateur;
            return;
        }

        var dialogue = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choisir le fichier de paramétrage",
            Filter = "Paramétrage Cintré (*.cintre-setup)|*.cintre-setup|Tous les fichiers (*.*)|*.*",
            DefaultExt = ".cintre-setup"
        };

        try
        {
            if (dialogue.ShowDialog() != true) return;

            CheminFichier = dialogue.FileName;
            string cheminComplet = Path.GetFullPath(dialogue.FileName);
            SetupService.DossierCleUsb = Path.GetDirectoryName(cheminComplet);
        }
        catch (Exception ex)
        {
            Message = MessageErreur(ex);
            Journal.Ecrire("Assistant d'installation - fichier", new InvalidOperationException(ex.GetType().Name));
        }
    }

    private static void EcrireAppSettings(SetupConfig config)
    {
        string cheminAppSettings = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        string hote = "localhost";
        if (File.Exists(cheminAppSettings))
        {
            string hoteExistant = ConfigService.Obtenir().Host;
            if (!string.IsNullOrWhiteSpace(hoteExistant)) hote = hoteExistant;
        }

        ConfigService.Enregistrer(new ConfigBase
        {
            Host = hote,
            Port = config.Serveur.Port,
            Base = config.Serveur.Base,
            Utilisateur = config.Serveur.Utilisateur,
            MotDePasse = config.Serveur.MotDePasse
        });
    }

    private string MessageErreur(Exception ex)
    {
        string message = string.IsNullOrWhiteSpace(ex.Message) ? "Une erreur est survenue." : ex.Message;
        if (!string.IsNullOrEmpty(Phrase)) message = message.Replace(Phrase, "***");
        if (!string.IsNullOrEmpty(MotDePasseAdminPostgres)) message = message.Replace(MotDePasseAdminPostgres, "***");
        if (_config?.Serveur.MotDePasse is { Length: > 0 } motDePasseServeur)
            message = message.Replace(motDePasseServeur, "***");
        if (_config?.SuperAdmin.MotDePasseTemporaire is { Length: > 0 } motDePasseSuperAdmin)
            message = message.Replace(motDePasseSuperAdmin, "***");
        foreach (var pressing in _config?.Pressings ?? Enumerable.Empty<SetupPressing>())
        {
            if (pressing.Admin?.MotDePasseTemporaire is { Length: > 0 } motDePasseAdmin)
                message = message.Replace(motDePasseAdmin, "***");
        }
        return message;
    }

    private static string GenererMotDePasseAleatoire(int longueur)
    {
        const string caracteres = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        var resultat = new char[longueur];
        for (int i = 0; i < resultat.Length; i++)
            resultat[i] = caracteres[RandomNumberGenerator.GetInt32(caracteres.Length)];

        string motDePasse = new(resultat);
        Array.Clear(resultat);
        return motDePasse;
    }

    private static bool EstAdminWindows()
    {
        try
        {
            if (!OperatingSystem.IsWindows()) return false;
            using var identite = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identite);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;   // sans certitude, on ne tente rien
        }
    }

    private void MettreAJour()
    {
        OnPropertyChanged(nameof(Progression));
        OnPropertyChanged(nameof(PeutTerminer));
        CommandManager.InvalidateRequerySuggested();
    }
}

public enum StatutEtape { EnAttente, EnCours, Reussi, Erreur }

public class SetupEtape : ViewModelBase
{
    private StatutEtape _statut = StatutEtape.EnAttente;
    private string _message = "";
    private string _nom = "";

    public string Nom
    {
        get => _nom;
        set => SetProperty(ref _nom, value);
    }

    public StatutEtape Statut
    {
        get => _statut;
        set
        {
            if (!SetProperty(ref _statut, value)) return;
            OnPropertyChanged(nameof(StatutTexte));
            OnPropertyChanged(nameof(LibelleBouton));
            OnPropertyChanged(nameof(PeutReessayer));
        }
    }

    public string Message
    {
        get => _message;
        set => SetProperty(ref _message, value);
    }

    public string StatutTexte => Statut switch
    {
        StatutEtape.EnCours => "En cours",
        StatutEtape.Reussi => "Réussi",
        StatutEtape.Erreur => "Erreur",
        _ => "En attente"
    };

    public string LibelleBouton => Statut == StatutEtape.Erreur ? "Réessayer" : "Exécuter";

    public bool PeutReessayer => Statut == StatutEtape.Erreur;

    public ICommand ExecuterCommand { get; set; } = new RelayCommand(_ => { });

    public ICommand ReessayerCommand { get; set; } = new RelayCommand(_ => { });
}
