using System.Collections.ObjectModel;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;
using Npgsql;

namespace Cintre.App.ViewModels;

// Propriétaire : Belvian
public class UtilisateursViewModel : ViewModelBase
{
    private const int LongueurMinMotDePasse = 6;

    private Utilisateur? _selection;
    private int _idEnEdition;                 // 0 = nouveau compte
    private bool _nouveauCompte = true;
    private bool _sansUtilisateur;
    private bool _peutEditer = true;
    private bool _pressingModifiable;
    private string _nom = "", _login = "", _email = "";
    private RoleUtilisateur _role = RoleUtilisateur.Operateur;
    private Pressing? _pressingChoisi;
    private string _texteBasculer = "Désactiver";
    private string _messageErreur = "";

    public ObservableCollection<Utilisateur> Utilisateurs { get; } = new();

    // Rôles que l'utilisateur connecté a le droit d'attribuer
    public ObservableCollection<RoleUtilisateur> Roles { get; } = new();

    // Pressings proposés au SuperAdmin (vide pour un Admin)
    public ObservableCollection<Pressing> Pressings { get; } = new();

    // Les mots de passe sont recopiés depuis les PasswordBox par la vue (comme ConnexionBaseWindow)
    public string MotDePasseForm { get; set; } = "";
    public string AncienMotDePasse { get; set; } = "";
    public string NouveauMotDePasse { get; set; } = "";
    public string ConfirmationMotDePasse { get; set; } = "";

    // La vue vide les PasswordBox quand ce signal arrive
    public event Action? EffacerMotsDePasse;

    // La vue ouvre la fenêtre des codes de secours quand ce signal arrive (nom du compte, codes)
    public event Action<string, List<string>>? CodesSecoursGeneres;

    public bool PeutGererCodesSecours => Session.EstSuperAdmin;

    public Utilisateur? Selection
    {
        get => _selection;
        set
        {
            SetProperty(ref _selection, value);
            ChargerFormulaire(value);
        }
    }

    public bool NouveauCompte { get => _nouveauCompte; set => SetProperty(ref _nouveauCompte, value); }
    public bool SansUtilisateur { get => _sansUtilisateur; set => SetProperty(ref _sansUtilisateur, value); }

    // Faux quand le compte sélectionné est hors de ta portée (par exemple un Admin pour un Admin)
    public bool PeutEditer { get => _peutEditer; set => SetProperty(ref _peutEditer, value); }

    // Colonne Pressing du tableau : seulement pour un SuperAdmin en mode « Tous »
    public bool AfficherColonnePressing => Session.EstSuperAdmin && Session.PressingCourantId == null;

    // Liste des pressings : SuperAdmin, et seulement si le rôle choisi a un pressing
    public bool AfficherChoixPressing => Session.EstSuperAdmin && Role != RoleUtilisateur.SuperAdmin;
    public bool PressingModifiable { get => _pressingModifiable; set => SetProperty(ref _pressingModifiable, value); }
    public Pressing? PressingChoisi { get => _pressingChoisi; set => SetProperty(ref _pressingChoisi, value); }

    public string Nom { get => _nom; set => SetProperty(ref _nom, value); }
    public string Login { get => _login; set => SetProperty(ref _login, value); }
    public string Email { get => _email; set => SetProperty(ref _email, value); }

    public RoleUtilisateur Role
    {
        get => _role;
        set
        {
            if (SetProperty(ref _role, value))
                OnPropertyChanged(nameof(AfficherChoixPressing));
        }
    }

    public string TexteBasculer { get => _texteBasculer; set => SetProperty(ref _texteBasculer, value); }
    public string MessageErreur { get => _messageErreur; set => SetProperty(ref _messageErreur, value); }

    public RelayCommand NouveauCommand { get; }
    public RelayCommand EnregistrerCommand { get; }
    public RelayCommand BasculerEtatCommand { get; }
    public RelayCommand ReinitialiserCommand { get; }
    public RelayCommand ChangerMonMotDePasseCommand { get; }
    public RelayCommand GenererMesCodesCommand { get; }

    private readonly bool _autorise;

    public UtilisateursViewModel()
    {
        NouveauCommand = new RelayCommand(_ => Nouveau());
        EnregistrerCommand = new RelayCommand(_ => Enregistrer());
        BasculerEtatCommand = new RelayCommand(_ => BasculerEtat());
        ReinitialiserCommand = new RelayCommand(_ => Reinitialiser());
        ChangerMonMotDePasseCommand = new RelayCommand(_ => ChangerMonMotDePasse());
        GenererMesCodesCommand = new RelayCommand(_ => GenererMesCodes());

        // Écran sensible : on revérifie le droit d'accès (règle 8.7)
        _autorise = AuthService.PeutAcceder("Utilisateurs");
        if (!_autorise)
        {
            MessageErreur = "Accès réservé à l'administrateur.";
            return;
        }

        ChargerPressings();
        ChargerListe(null);
    }

    // ---------- Messages d'erreur ----------

    // Traduit une exception technique en message clair pour l'utilisateur
    private static string MessageTechnique(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "Tu n'as pas le droit de faire cette action.",
        InvalidOperationException => "Choisis d'abord un pressing.",
        PostgresException => "La base de données a refusé l'opération.",
        NpgsqlException or TimeoutException or System.Net.Sockets.SocketException
            => "Impossible de joindre la base de données. Vérifie la connexion au serveur.",
        _ => "Une erreur inattendue est survenue."
    };

    // ---------- Liste et formulaire ----------

    private void ChargerPressings()
    {
        if (!Session.EstSuperAdmin) return;
        try
        {
            Pressings.Clear();
            foreach (var p in UtilisateurRepository.ObtenirPressingsActifs())
                Pressings.Add(p);
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    private Pressing? PressingParId(int? id)
        => id == null ? null : Pressings.FirstOrDefault(p => p.Id == id);

    private void ChargerListe(int? idASelectionner)
    {
        try
        {
            var tous = UtilisateurRepository.ObtenirTous(Session.PressingCourantId);
            Utilisateurs.Clear();
            foreach (var u in tous)
                Utilisateurs.Add(u);

            SansUtilisateur = Utilisateurs.Count == 0;

            Selection = idASelectionner == null
                ? null
                : Utilisateurs.FirstOrDefault(u => u.Id == idASelectionner);
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    // Remplit la liste des rôles que tu as le droit d'attribuer.
    // On y ajoute le rôle du compte affiché, pour qu'il reste lisible dans la liste.
    private void ChargerRoles(RoleUtilisateur? roleAffiche)
    {
        Roles.Clear();
        foreach (var r in AuthService.RolesCreables())
            Roles.Add(r);
        if (roleAffiche != null && !Roles.Contains(roleAffiche.Value))
            Roles.Add(roleAffiche.Value);
    }

    private void ChargerFormulaire(Utilisateur? u)
    {
        MessageErreur = "";

        if (u == null)
        {
            ChargerRoles(null);
            _idEnEdition = 0;
            NouveauCompte = true;
            PeutEditer = true;
            Nom = "";
            Login = "";
            Email = "";
            Role = RoleUtilisateur.Operateur;
            PressingChoisi = PressingParId(Session.PressingCourantId);   // pressing déjà choisi dans le menu
            PressingModifiable = Session.EstSuperAdmin;
            TexteBasculer = "Désactiver";
        }
        else
        {
            ChargerRoles(u.Role);
            _idEnEdition = u.Id;
            NouveauCompte = false;       // le login ne change plus après la création
            PeutEditer = AuthService.PeutGererRole(u.Role);
            Nom = u.Nom;
            Login = u.Login;
            Email = u.Email ?? "";
            Role = u.Role;
            PressingChoisi = PressingParId(u.PressingId);
            // Le pressing d'un compte existant ne change que pour un SuperAdmin qu'on rétrograde
            PressingModifiable = Session.EstSuperAdmin && PeutEditer && u.Role == RoleUtilisateur.SuperAdmin;
            TexteBasculer = u.Actif ? "Désactiver" : "Activer";
        }

        EffacerMotsDePasse?.Invoke();
    }

    private void Nouveau()
    {
        if (!_autorise) return;
        Selection = null;
    }

    // ---------- Actions ----------

    private void Enregistrer()
    {
        if (!_autorise) return;
        MessageErreur = "";

        if (string.IsNullOrWhiteSpace(Nom))
        {
            MessageErreur = "Le nom est obligatoire.";
            return;
        }

        if (_idEnEdition == 0)
            Creer();
        else
            Modifier();
    }

    // Vrai (et message affiché) si l'e-mail est refusé. Obligatoire pour un super administrateur.
    private bool EmailRefuse()
    {
        var email = (Email ?? "").Trim();

        if (Role == RoleUtilisateur.SuperAdmin && email.Length == 0)
        {
            MessageErreur = "L'adresse e-mail est obligatoire pour un super administrateur : elle sert à récupérer son compte.";
            return true;
        }
        if (email.Length > 0 && !UtilisateurRepository.EmailValide(email))
        {
            MessageErreur = "L'adresse e-mail n'est pas valide.";
            return true;
        }
        if (Role == RoleUtilisateur.SuperAdmin && email.Length > 0)
        {
            try
            {
                // _idEnEdition vaut 0 pour un nouveau compte : on s'exclut soi-même quand on modifie
                if (UtilisateurRepository.EmailDejaUtilisePourSuperAdmin(email, _idEnEdition))
                {
                    MessageErreur = "Cette adresse e-mail est déjà utilisée par un autre super administrateur.";
                    return true;
                }
            }
            catch (Exception ex)
            {
                MessageErreur = MessageTechnique(ex);
                return true;
            }
        }
        return false;
    }

    private void Creer()
    {
        var login = Login.Trim();
        if (login.Length < 3 || login.Any(char.IsWhiteSpace))
        {
            MessageErreur = "Le login doit faire au moins 3 caractères, sans espace.";
            return;
        }
        if (MotDePasseForm.Length < LongueurMinMotDePasse)
        {
            MessageErreur = $"Le mot de passe doit faire au moins {LongueurMinMotDePasse} caractères.";
            return;
        }
        if (!AuthService.PeutGererRole(Role))
        {
            MessageErreur = "Tu n'as pas le droit de créer ce rôle.";
            return;
        }
        if (EmailRefuse()) return;

        // Un SuperAdmin n'a pas de pressing ; le SuperAdmin choisit celui des autres comptes ;
        // un Admin crée dans le sien
        int? pressingId;
        if (Role == RoleUtilisateur.SuperAdmin)
        {
            pressingId = null;
        }
        else if (Session.EstSuperAdmin)
        {
            pressingId = PressingChoisi?.Id;
            if (pressingId == null)
            {
                MessageErreur = "Choisis le pressing de ce compte.";
                return;
            }
        }
        else
        {
            pressingId = Session.PressingCourantId;
            if (pressingId == null)
            {
                MessageErreur = "Choisis d'abord un pressing.";
                return;
            }
        }

        var u = new Utilisateur
        {
            Nom = Nom.Trim(),
            Login = login,
            Email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim(),
            MotDePasseHash = AuthService.Hacher(MotDePasseForm),   // jamais le mot de passe en clair
            Role = Role,
            Actif = true,
            PressingId = pressingId
        };

        try
        {
            var id = UtilisateurRepository.Ajouter(u);
            ChargerListe(id);
            ToastService.Succes($"Compte « {login} » créé.");
            if (u.Role == RoleUtilisateur.SuperAdmin) MontrerCodesSecours(id, u.Nom);
        }
        catch (PostgresException ex) when (ex.SqlState == "23505")   // violation d'unicité
        {
            MessageErreur = "Ce login est déjà utilisé.";
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    private void Modifier()
    {
        var courant = Session.UtilisateurCourant;
        var cible = Selection;
        if (cible == null) return;

        if (!PeutEditer)
        {
            MessageErreur = "Tu n'as pas le droit de modifier ce compte.";
            return;
        }
        if (EmailRefuse()) return;

        // Interdit de rétrograder son propre compte
        if (courant != null && courant.Id == _idEnEdition && Role != courant.Role)
        {
            MessageErreur = "Tu ne peux pas changer ton propre rôle.";
            Role = courant.Role;
            return;
        }

        // Le dernier SuperAdmin actif ne peut pas être rétrogradé
        if (cible.Role == RoleUtilisateur.SuperAdmin && cible.Actif && Role != RoleUtilisateur.SuperAdmin
            && !PlusieursSuperAdminsActifs())
        {
            MessageErreur = "Tu ne peux pas rétrograder le dernier super administrateur actif.";
            Role = cible.Role;
            return;
        }

        // Pressing du compte : aucun pour un SuperAdmin ; sinon celui du compte,
        // ou celui qu'on choisit quand un SuperAdmin devient Admin, Caissier ou Opérateur
        int? pressingId;
        if (Role == RoleUtilisateur.SuperAdmin)
        {
            pressingId = null;
        }
        else if (cible.Role == RoleUtilisateur.SuperAdmin)
        {
            pressingId = PressingChoisi?.Id;
            if (pressingId == null)
            {
                MessageErreur = "Choisis le pressing de ce compte.";
                return;
            }
        }
        else
        {
            pressingId = cible.PressingId;
        }

        try
        {
            UtilisateurRepository.Modifier(new Utilisateur
            {
                Id = _idEnEdition,
                Nom = Nom.Trim(),
                Email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim(),
                Role = Role,
                PressingId = pressingId
            });
            ChargerListe(_idEnEdition);
            ToastService.Succes("Modifications enregistrées.");
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    private void BasculerEtat()
    {
        if (!_autorise) return;
        MessageErreur = "";

        var u = Selection;
        if (u == null)
        {
            MessageErreur = "Sélectionne d'abord un utilisateur dans la liste.";
            return;
        }
        if (!PeutEditer)
        {
            MessageErreur = "Tu n'as pas le droit de modifier ce compte.";
            return;
        }

        // Interdit de désactiver son propre compte
        if (u.Id == Session.UtilisateurCourant?.Id)
        {
            MessageErreur = "Tu ne peux pas désactiver ton propre compte.";
            return;
        }

        // Le dernier SuperAdmin actif ne peut pas être désactivé
        if (u.Role == RoleUtilisateur.SuperAdmin && u.Actif && !PlusieursSuperAdminsActifs())
        {
            MessageErreur = "Tu ne peux pas désactiver le dernier super administrateur actif.";
            return;
        }

        try
        {
            var nouvelEtat = !u.Actif;
            UtilisateurRepository.ChangerEtat(u.Id, nouvelEtat);
            ChargerListe(u.Id);
            ToastService.Succes(nouvelEtat ? "Compte activé." : "Compte désactivé.");
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    // L'admin choisit un nouveau mot de passe pour l'utilisateur sélectionné
    private void Reinitialiser()
    {
        if (!_autorise) return;
        MessageErreur = "";

        var u = Selection;
        if (u == null)
        {
            MessageErreur = "Sélectionne d'abord un utilisateur dans la liste.";
            return;
        }
        if (!PeutEditer)
        {
            MessageErreur = "Tu n'as pas le droit de modifier ce compte.";
            return;
        }
        if (MotDePasseForm.Length < LongueurMinMotDePasse)
        {
            MessageErreur = $"Saisis un nouveau mot de passe d'au moins {LongueurMinMotDePasse} caractères.";
            return;
        }

        try
        {
            UtilisateurRepository.ChangerMotDePasse(u.Id, AuthService.Hacher(MotDePasseForm));
            var login = u.Login;
            EffacerMotsDePasse?.Invoke();
            ToastService.Succes($"Mot de passe de « {login} » réinitialisé.");
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    // L'utilisateur connecté change son propre mot de passe (l'ancien est demandé)
    private void ChangerMonMotDePasse()
    {
        if (!_autorise) return;
        MessageErreur = "";

        var courant = Session.UtilisateurCourant;
        if (courant == null)
        {
            MessageErreur = "Aucun utilisateur connecté.";
            return;
        }
        if (NouveauMotDePasse.Length < LongueurMinMotDePasse)
        {
            MessageErreur = $"Le nouveau mot de passe doit faire au moins {LongueurMinMotDePasse} caractères.";
            return;
        }
        if (NouveauMotDePasse != ConfirmationMotDePasse)
        {
            MessageErreur = "La confirmation ne correspond pas au nouveau mot de passe.";
            return;
        }

        try
        {
            // On relit le hash en base : celui de la session peut être périmé
            var enBase = UtilisateurRepository.ObtenirParLogin(courant.Login);
            if (enBase == null || !AuthService.Verifier(AncienMotDePasse, enBase.MotDePasseHash))
            {
                MessageErreur = "L'ancien mot de passe est incorrect.";
                return;
            }

            var hash = AuthService.Hacher(NouveauMotDePasse);
            UtilisateurRepository.ChangerMotDePasse(courant.Id, hash);
            courant.MotDePasseHash = hash;

            EffacerMotsDePasse?.Invoke();
            ToastService.Succes("Ton mot de passe a été changé.");
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    // Génère un lot et le montre UNE fois. Les codes ne sont jamais stockés en clair, ni journalisés.
    private void MontrerCodesSecours(int utilisateurId, string nom)
    {
        try
        {
            var codes = CodeSecoursRepository.GenererLot(utilisateurId);
            CodesSecoursGeneres?.Invoke(nom, codes);
        }
        catch (Exception)
        {
            MessageErreur = "Les codes de secours n'ont pas pu être générés. Le super administrateur pourra les créer avec « Mes codes de secours ».";
        }
    }

    // Le super administrateur connecté génère les codes de SON compte (jamais ceux d'un autre)
    private void GenererMesCodes()
    {
        if (!_autorise) return;
        MessageErreur = "";

        var courant = Session.UtilisateurCourant;
        if (courant == null || !Session.EstSuperAdmin)
        {
            MessageErreur = "Réservé au super administrateur.";
            return;
        }

        if (!MessageService.Confirmer(
                "Générer 8 nouveaux codes de secours ? Les anciens codes non utilisés ne fonctionneront plus.",
                "Générer", danger: true))
            return;

        MontrerCodesSecours(courant.Id, courant.Nom);
    }

    // Vrai s'il reste au moins un autre SuperAdmin actif ; en cas d'erreur de lecture, on refuse par prudence
    private bool PlusieursSuperAdminsActifs()
    {
        try
        {
            return UtilisateurRepository.CompterSuperAdminsActifs() > 1;
        }
        catch (Exception)
        {
            return false;
        }
    }
}