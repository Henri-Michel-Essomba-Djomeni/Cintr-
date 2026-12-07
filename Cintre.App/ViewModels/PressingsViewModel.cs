using System.Collections.ObjectModel;
using System.Windows.Input;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Une ligne du tableau des pressings
public class LignePressing
{
    public Pressing Source { get; set; } = new();
    public int Id => Source.Id;
    public string Code => Source.Code;
    public string Nom => Source.Nom;
    public string AdresseAffichee => string.IsNullOrWhiteSpace(Source.Adresse) ? "—" : Source.Adresse;
    public string TelephoneAffiche => string.IsNullOrWhiteSpace(Source.Telephone) ? "—" : Source.Telephone;
    public int NbUtilisateurs { get; set; }
    public bool Actif => Source.Actif;
}

// Propriétaire : Valdez
public class PressingsViewModel : ViewModelBase
{
    private LignePressing? _selection;
    private bool _enCours;
    private bool _sansPressing;
    private string _code = "", _nom = "", _adresse = "", _telephone = "";
    private string _nomAdmin = "", _loginAdmin = "";
    private Pressing? _copieDepuis;
    private string _erreurPressing = "", _erreurAdmin = "", _messageErreur = "";

    public ObservableCollection<LignePressing> Pressings { get; } = new();

    // Pressings actifs proposés pour « Copier le catalogue depuis »
    public ObservableCollection<Pressing> PressingsActifs { get; } = new();

    // Les mots de passe sont recopiés depuis les PasswordBox par la vue
    public string MotDePasseAdmin { get; set; } = "";
    public string ConfirmationAdmin { get; set; } = "";

    // La vue vide les PasswordBox quand ce signal arrive
    public event Action? EffacerMotsDePasse;

    public RelayCommand NouveauCommand { get; }
    public RelayCommand CreerCommand { get; }
    public RelayCommand EnregistrerCommand { get; }
    public RelayCommand BasculerActifCommand { get; }
    public RelayCommand OuvrirCommand { get; }

    public PressingsViewModel()
    {
        NouveauCommand = new RelayCommand(_ => Selection = null);
        CreerCommand = new RelayCommand(_ => Creer(), _ => !EnCours);
        EnregistrerCommand = new RelayCommand(_ => Enregistrer(), _ => !EnCours);
        BasculerActifCommand = new RelayCommand(_ => BasculerActif());
        OuvrirCommand = new RelayCommand(_ => Ouvrir());

        // Écran réservé au SuperAdmin : on revérifie le droit d'accès
        if (!Session.EstSuperAdmin)
        {
            MessageErreur = "Accès réservé au super administrateur.";
            return;
        }

        ChargerListe(null);
    }

    // ===== Sélection et titres =====

    public LignePressing? Selection
    {
        get => _selection;
        set
        {
            SetProperty(ref _selection, value);
            OnPropertyChanged(nameof(NouveauPressing));
            OnPropertyChanged(nameof(EditionPressing));
            OnPropertyChanged(nameof(TitreFormulaire));
            OnPropertyChanged(nameof(TexteBasculer));
            OnPropertyChanged(nameof(PeutOuvrir));
            ChargerFormulaire(value);
        }
    }

    public bool NouveauPressing => _selection == null;
    public bool EditionPressing => _selection != null;
    public string TitreFormulaire => NouveauPressing ? "Nouveau pressing" : "Modifier le pressing";
    public string TexteBasculer => _selection is { Actif: true } ? "Désactiver ce pressing" : "Réactiver ce pressing";
    public bool PeutOuvrir => _selection is { Actif: true };

    public bool SansPressing { get => _sansPressing; private set => SetProperty(ref _sansPressing, value); }

    // Vrai pendant l'enregistrement : le bouton est désactivé et le spinner tourne
    public bool EnCours { get => _enCours; private set => SetProperty(ref _enCours, value); }

    // ===== Champs du formulaire =====

    public string Code { get => _code; set => SetProperty(ref _code, value); }
    public string Nom { get => _nom; set => SetProperty(ref _nom, value); }
    public string Adresse { get => _adresse; set => SetProperty(ref _adresse, value); }
    public string Telephone { get => _telephone; set => SetProperty(ref _telephone, value); }
    public Pressing? CopieDepuis { get => _copieDepuis; set => SetProperty(ref _copieDepuis, value); }
    public string NomAdmin { get => _nomAdmin; set => SetProperty(ref _nomAdmin, value); }
    public string LoginAdmin { get => _loginAdmin; set => SetProperty(ref _loginAdmin, value); }

    // Erreurs affichées sous les champs concernés
    public string ErreurPressing { get => _erreurPressing; private set => SetProperty(ref _erreurPressing, value); }
    public string ErreurAdmin { get => _erreurAdmin; private set => SetProperty(ref _erreurAdmin, value); }
    public string MessageErreur { get => _messageErreur; private set => SetProperty(ref _messageErreur, value); }

    // ===== Chargement =====

    private void ChargerListe(int? idASelectionner)
    {
        try
        {
            var tous = PressingRepository.ObtenirTous(false);

            Pressings.Clear();
            PressingsActifs.Clear();
            foreach (var p in tous)
            {
                Pressings.Add(new LignePressing
                {
                    Source = p,
                    NbUtilisateurs = PressingRepository.CompterUtilisateurs(p.Id)
                });
                if (p.Actif)
                    PressingsActifs.Add(p);
            }

            SansPressing = Pressings.Count == 0;

            Selection = idASelectionner == null
                ? null
                : Pressings.FirstOrDefault(l => l.Id == idASelectionner);
        }
        catch (Exception ex)
        {
            MessageErreur = "Chargement impossible : " + ex.Message;
        }
    }

    private void ChargerFormulaire(LignePressing? l)
    {
        ErreurPressing = "";
        ErreurAdmin = "";
        MessageErreur = "";

        if (l == null)
        {
            Code = "";
            Nom = "";
            Adresse = "";
            Telephone = "";
            // Le pressing 1 sert de modèle par défaut
            CopieDepuis = PressingsActifs.FirstOrDefault(p => p.Id == 1) ?? PressingsActifs.FirstOrDefault();
        }
        else
        {
            Code = l.Code;
            Nom = l.Source.Nom;
            Adresse = l.Source.Adresse ?? "";
            Telephone = l.Source.Telephone ?? "";
        }

        NomAdmin = "";
        LoginAdmin = "";
        MotDePasseAdmin = "";
        ConfirmationAdmin = "";
        EffacerMotsDePasse?.Invoke();
    }

    // ===== Actions =====

    // Création du pressing et de son administrateur (tout ou rien, voir PressingService)
    private async void Creer()
    {
        if (EnCours) return;
        ErreurPressing = "";
        ErreurAdmin = "";
        MessageErreur = "";

        var p = new Pressing { Code = Code, Nom = Nom, Adresse = Adresse, Telephone = Telephone };

        try
        {
            ErreurPressing = PressingService.Valider(p, null) ?? "";
            ErreurAdmin = PressingService.ValiderAdmin(NomAdmin, LoginAdmin, MotDePasseAdmin, ConfirmationAdmin) ?? "";
        }
        catch (Exception ex)
        {
            MessageErreur = "Vérification impossible : " + ex.Message;
            return;
        }

        if (ErreurPressing.Length > 0 || ErreurAdmin.Length > 0)
            return;

        // On copie les valeurs avant l'attente : le formulaire ne doit plus compter pendant l'envoi
        int? source = CopieDepuis?.Id;
        string nomAdmin = NomAdmin, loginAdmin = LoginAdmin, motDePasse = MotDePasseAdmin;

        EnCours = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            // Le hachage BCrypt et les écritures se font hors du fil de l'interface
            await Task.Run(() => PressingService.CreerAvecAdmin(p, source, nomAdmin, loginAdmin, motDePasse));
            ToastService.Succes($"Pressing {p.Code} créé avec son administrateur.");
            ChargerListe(null);
        }
        catch (InvalidOperationException ex)
        {
            MessageErreur = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            MessageErreur = "Opération réservée au super administrateur.";
        }
        catch (Exception ex)
        {
            MessageErreur = "Création impossible : " + ex.Message;
        }
        finally
        {
            EnCours = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    // Modification : nom, adresse, téléphone. Le code ne change jamais.
    private void Enregistrer()
    {
        var l = _selection;
        if (l == null) return;

        ErreurPressing = "";
        MessageErreur = "";

        var p = new Pressing { Id = l.Id, Code = l.Code, Nom = Nom, Adresse = Adresse, Telephone = Telephone };
        try
        {
            var erreur = PressingService.Valider(p, p.Id);
            if (erreur != null)
            {
                ErreurPressing = erreur;
                return;
            }

            PressingRepository.Modifier(p);
            ChargerListe(p.Id);
            ToastService.Succes("Modifications enregistrées.");
        }
        catch (UnauthorizedAccessException)
        {
            MessageErreur = "Opération réservée au super administrateur.";
        }
        catch (Exception ex)
        {
            MessageErreur = "Enregistrement impossible : " + ex.Message;
        }
    }

    private void BasculerActif()
    {
        var l = _selection;
        if (l == null) return;
        MessageErreur = "";

        try
        {
            if (l.Actif)
            {
                if (!MessageService.Confirmer(
                        $"Désactiver le pressing « {l.Nom} » ? Ses utilisateurs ne pourront plus se connecter.",
                        "Désactiver", danger: true))
                    return;

                PressingService.Desactiver(l.Id);
                ToastService.Succes("Pressing désactivé.");
                ChargerListe(l.Id);

                // Si c'était le pressing ouvert, on repasse en mode Tous
                if (Session.PressingCourantId == l.Id)
                    PressingService.SelectionnerContexte(null);
            }
            else
            {
                PressingService.Reactiver(l.Id);
                ToastService.Succes("Pressing réactivé.");
                ChargerListe(l.Id);
            }
        }
        catch (InvalidOperationException ex)
        {
            MessageErreur = ex.Message;
        }
        catch (UnauthorizedAccessException)
        {
            MessageErreur = "Opération réservée au super administrateur.";
        }
        catch (Exception ex)
        {
            MessageErreur = "Opération impossible : " + ex.Message;
        }
    }

    // Choisit ce pressing comme pressing courant (le menu et l'écran se rechargent)
    private void Ouvrir()
    {
        var l = _selection;
        if (l == null) return;
        MessageErreur = "";

        try
        {
            PressingService.SelectionnerContexte(l.Id);
            ToastService.Info($"Pressing « {l.Nom} » ouvert.");
        }
        catch (InvalidOperationException ex)
        {
            MessageErreur = ex.Message;
        }
        catch (Exception ex)
        {
            MessageErreur = "Opération impossible : " + ex.Message;
        }
    }
}