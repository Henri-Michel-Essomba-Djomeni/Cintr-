using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Une ligne de la liste des demandes (propre à cet écran, pas dans Models)
public class LigneDemandeRecuperation
{
    public int DemandeId { get; init; }
    public int UtilisateurId { get; init; }
    public string Nom { get; init; } = "";
    public string Role { get; init; } = "";
    public string Telephone { get; init; } = "";
    public string Heure { get; init; } = "";
    public string Initiale { get; init; } = "?";
    public string CompteurTexte { get; init; } = "";
    public int Niveau { get; init; }               // 0 normal, 1 orange (2e demande), 2 rouge (3e et plus)
    public bool CodeDejaGenere { get; init; }
}

// Propriétaire : Belvian (S2-34)
public class RecuperationsViewModel : ViewModelBase
{
    private const int DureeCodeSecondes = 600;     // 10 minutes, comme le service

    private readonly DispatcherTimer _minuteur = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly bool _autorise;

    private LigneDemandeRecuperation? _selection;
    private bool _uneSelection, _sansSelection = true, _sansDemande, _codeDejaGenere;
    private bool _identiteVerifiee, _codeVisible;
    private string _codeAffiche = "", _tempsRestant = "", _messageErreur = "";
    private string? _codeClair;                    // gardé en mémoire seulement, jamais réaffiché
    private int _secondesRestantes;

    public ObservableCollection<LigneDemandeRecuperation> Demandes { get; } = new();

    public LigneDemandeRecuperation? Selection
    {
        get => _selection;
        set
        {
            SetProperty(ref _selection, value);
            UneSelection = value != null;
            SansSelection = value == null;
            CodeDejaGenere = value?.CodeDejaGenere ?? false;
            IdentiteVerifiee = false;
            ReinitialiserCode();          // changer de personne efface le code affiché
            MessageErreur = "";
        }
    }

    public bool UneSelection { get => _uneSelection; set => SetProperty(ref _uneSelection, value); }
    public bool SansSelection { get => _sansSelection; set => SetProperty(ref _sansSelection, value); }
    public bool SansDemande { get => _sansDemande; set => SetProperty(ref _sansDemande, value); }
    public bool CodeDejaGenere { get => _codeDejaGenere; set => SetProperty(ref _codeDejaGenere, value); }
    public bool IdentiteVerifiee { get => _identiteVerifiee; set => SetProperty(ref _identiteVerifiee, value); }
    public bool CodeVisible { get => _codeVisible; set => SetProperty(ref _codeVisible, value); }
    public string CodeAffiche { get => _codeAffiche; set => SetProperty(ref _codeAffiche, value); }
    public string TempsRestant { get => _tempsRestant; set => SetProperty(ref _tempsRestant, value); }
    public string MessageErreur { get => _messageErreur; set => SetProperty(ref _messageErreur, value); }

    public RelayCommand ActualiserCommand { get; }
    public RelayCommand GenererCommand { get; }
    public RelayCommand CopierCommand { get; }
    public RelayCommand EnvoyerWhatsAppCommand { get; }
    public RelayCommand RefuserCommand { get; }

    public RecuperationsViewModel()
    {
        ActualiserCommand = new RelayCommand(_ => Charger());
        // « Générer » ne s'active que si la case d'identité est cochée
        GenererCommand = new RelayCommand(_ => Generer(), _ => Selection != null && IdentiteVerifiee && !CodeVisible);
        CopierCommand = new RelayCommand(_ => Copier(), _ => CodeVisible);
        EnvoyerWhatsAppCommand = new RelayCommand(_ => EnvoyerWhatsApp(), _ => CodeVisible);
        RefuserCommand = new RelayCommand(_ => Refuser(), _ => Selection != null);

        _minuteur.Tick += (_, _) => Decompter();

        // Écran sensible : on revérifie le droit d'accès
        _autorise = AuthService.PeutAcceder("Recuperations");
        if (!_autorise)
        {
            MessageErreur = "Accès réservé à l'administrateur.";
            return;
        }

        Charger();
    }

    // Appelé quand l'écran se ferme : le code ne reste nulle part
    public void Quitter()
    {
        _minuteur.Stop();
        _codeClair = null;
        CodeAffiche = "";
    }

    // ---------- Liste ----------

    private void Charger()
    {
        if (!_autorise) return;

        try
        {
            var demandes = RecuperationService.ObtenirDemandesOuvertes();

            Demandes.Clear();
            foreach (var d in demandes)
            {
                var utilisateur = RecuperationRepository.ObtenirUtilisateur(d.UtilisateurId);
                var nom = d.UtilisateurNom ?? utilisateur?.Nom ?? "";
                var rang = RecuperationService.CompterOublisSur30Jours(d.UtilisateurId) + 1;

                Demandes.Add(new LigneDemandeRecuperation
                {
                    DemandeId = d.Id,
                    UtilisateurId = d.UtilisateurId,
                    Nom = nom,
                    Role = utilisateur != null ? LibelleRole(utilisateur.Role) : "",
                    Telephone = d.UtilisateurTelephone ?? utilisateur?.Telephone ?? "",
                    Heure = d.DemandeeLe.ToString("HH:mm"),
                    Initiale = string.IsNullOrWhiteSpace(nom) ? "?" : nom.Trim()[..1].ToUpper(),
                    CompteurTexte = rang == 1 ? "1re demande" : $"{rang}e demande ce mois",
                    Niveau = rang >= 3 ? 2 : rang == 2 ? 1 : 0,
                    CodeDejaGenere = d.Statut == "CodeGenere"
                });
            }

            SansDemande = Demandes.Count == 0;
            Selection = null;
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    // ---------- Actions ----------

    private void Generer()
    {
        MessageErreur = "";
        var ligne = Selection;
        if (ligne == null || !IdentiteVerifiee) return;

        try
        {
            // Le service refuse si l'identité n'est pas vérifiée ou si la hiérarchie n'est pas respectée
            var code = RecuperationService.GenererCode(ligne.DemandeId, IdentiteVerifiee);

            _codeClair = code;
            CodeAffiche = string.Join(" ", code.Select(c => c.ToString()));   // « 4 8 2 1 9 6 »
            CodeVisible = true;

            _secondesRestantes = DureeCodeSecondes;
            AfficherTemps();
            _minuteur.Start();

            // TODO audit : action CodeGenere (jamais le code lui-même) quand AuditService sera disponible
        }
        catch (InvalidOperationException ex)
        {
            MessageErreur = ex.Message;
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    private void Copier()
    {
        if (_codeClair == null) return;

        try
        {
            Clipboard.SetText(_codeClair);
            ToastService.Succes("Code copié.");
        }
        catch (Exception)
        {
            MessageErreur = "Impossible de copier le code. Recopie-le à la main.";
        }
    }

    // Ouvre WhatsApp vers le téléphone de l'employé, avec le message déjà écrit
    private void EnvoyerWhatsApp()
    {
        MessageErreur = "";
        var ligne = Selection;
        if (ligne == null || _codeClair == null) return;

        if (string.IsNullOrWhiteSpace(ligne.Telephone))
        {
            MessageErreur = "Cette personne n'a pas de numéro de téléphone enregistré.";
            return;
        }

        var chiffres = new string(ligne.Telephone.Where(char.IsDigit).ToArray());
        if (chiffres.Length == 9)
            chiffres = "237" + chiffres;      // numéro camerounais saisi sans l'indicatif

        var message = $"Votre code Cintré : {_codeClair} (valable 10 minutes)";
        var adresse = "https://wa.me/" + chiffres + "?text=" + Uri.EscapeDataString(message);

        try
        {
            Process.Start(new ProcessStartInfo(adresse) { UseShellExecute = true });
        }
        catch (Exception)
        {
            MessageErreur = "Impossible d'ouvrir WhatsApp. Copie le code et envoie-le à la main.";
        }
    }

    private void Refuser()
    {
        MessageErreur = "";
        var ligne = Selection;
        if (ligne == null) return;

        try
        {
            if (RecuperationService.Refuser(ligne.DemandeId))
            {
                ToastService.Succes("Demande refusée.");
                Charger();
            }
            else
            {
                MessageErreur = "Cette demande n'est plus en cours.";
            }
        }
        catch (InvalidOperationException ex)
        {
            MessageErreur = ex.Message;
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    // ---------- Compte à rebours du code ----------

    private void Decompter()
    {
        _secondesRestantes--;
        if (_secondesRestantes <= 0)
        {
            ReinitialiserCode();
            MessageErreur = "Le code a expiré. Génère-en un nouveau si besoin.";
            return;
        }
        AfficherTemps();
    }

    private void AfficherTemps()
        => TempsRestant = $"Valable {_secondesRestantes / 60:00}:{_secondesRestantes % 60:00}";

    // Efface le code de l'écran et de la mémoire : il ne peut pas être réaffiché
    private void ReinitialiserCode()
    {
        _minuteur.Stop();
        _codeClair = null;
        CodeAffiche = "";
        TempsRestant = "";
        CodeVisible = false;
    }

    // ---------- Utilitaires ----------

    private static string LibelleRole(RoleUtilisateur role) => role switch
    {
        RoleUtilisateur.Operateur => "Opérateur",
        RoleUtilisateur.SuperAdmin => "Super administrateur",
        _ => role.ToString()
    };

    private static string MessageTechnique(Exception ex) => ex switch
    {
        Npgsql.PostgresException => "La base de données a refusé l'opération.",
        Npgsql.NpgsqlException or TimeoutException or System.Net.Sockets.SocketException
            => "Impossible de joindre la base de données. Vérifie la connexion au serveur.",
        _ => "Une erreur inattendue est survenue."
    };
}