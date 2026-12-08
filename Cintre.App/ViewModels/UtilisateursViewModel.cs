using System.Collections.ObjectModel;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;
using Npgsql;

namespace Cintre.App.ViewModels;

// Propriétaire : Belvian (S2-35, S2-37)
public class UtilisateursViewModel : ViewModelBase
{
    private const int LongueurMinMotDePasse = 6;

    private Utilisateur? _selection;
    private int _idEnEdition;                 // 0 = nouveau compte
    private bool _nouveauCompte = true;
    private bool _sansUtilisateur;
    private bool _peutEditer = true;
    private bool _peutAnonymiser;
    private bool _pressingModifiable;
    private string _nom = "", _login = "", _email = "", _telephone = "";
    private RoleUtilisateur _role = RoleUtilisateur.Operateur;
    private Pressing? _pressingChoisi;
    private string _texteBasculer = "Désactiver";
    private string _messageErreur = "";

    // Onglet Sanctions
    private Sanction? _sanctionSelectionnee;
    private string _commentaireSanction = "";
    private string _messageErreurSanctions = "";
    private string _texteOngletSanctions = "Sanctions";
    private bool _sansSanction = true;

    public ObservableCollection<Utilisateur> Utilisateurs { get; } = new();

    // Rôles que l'utilisateur connecté a le droit d'attribuer
    public ObservableCollection<RoleUtilisateur> Roles { get; } = new();

    // Pressings proposés au SuperAdmin (vide pour un Admin)
    public ObservableCollection<Pressing> Pressings { get; } = new();

    // Sanctions « Proposées » : celles qui attendent une décision
    public ObservableCollection<Sanction> Sanctions { get; } = new();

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

    // Faux pour un nouveau compte, hors de ta portée, ou pour ton propre compte
    public bool PeutAnonymiser { get => _peutAnonymiser; set => SetProperty(ref _peutAnonymiser, value); }

    // Colonne Pressing du tableau : seulement pour un SuperAdmin en mode « Tous »
    public bool AfficherColonnePressing => Session.EstSuperAdmin && Session.PressingCourantId == null;

    // Liste des pressings : SuperAdmin, et seulement si le rôle choisi a un pressing
    public bool AfficherChoixPressing => Session.EstSuperAdmin && Role != RoleUtilisateur.SuperAdmin;
    public bool PressingModifiable { get => _pressingModifiable; set => SetProperty(ref _pressingModifiable, value); }
    public Pressing? PressingChoisi { get => _pressingChoisi; set => SetProperty(ref _pressingChoisi, value); }

    public string Nom { get => _nom; set => SetProperty(ref _nom, value); }
    public string Login { get => _login; set => SetProperty(ref _login, value); }
    public string Email { get => _email; set => SetProperty(ref _email, value); }
    public string Telephone { get => _telephone; set => SetProperty(ref _telephone, value); }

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

    // ----- Onglet Sanctions -----

    public Sanction? SanctionSelectionnee
    {
        get => _sanctionSelectionnee;
        set
        {
            if (SetProperty(ref _sanctionSelectionnee, value))
            {
                OnPropertyChanged(nameof(SanctionChoisie));
                OnPropertyChanged(nameof(NomSanctionChoisie));
            }
        }
    }

    public bool SanctionChoisie => SanctionSelectionnee != null;
    public string NomSanctionChoisie => SanctionSelectionnee?.NomUtilisateur ?? "Aucune sanction sélectionnée";

    public string CommentaireSanction { get => _commentaireSanction; set => SetProperty(ref _commentaireSanction, value); }
    public string MessageErreurSanctions { get => _messageErreurSanctions; set => SetProperty(ref _messageErreurSanctions, value); }
    public string TexteOngletSanctions { get => _texteOngletSanctions; set => SetProperty(ref _texteOngletSanctions, value); }
    public bool SansSanction { get => _sansSanction; set => SetProperty(ref _sansSanction, value); }

    public RelayCommand NouveauCommand { get; }
    public RelayCommand EnregistrerCommand { get; }
    public RelayCommand BasculerEtatCommand { get; }
    public RelayCommand AnonymiserCommand { get; }
    public RelayCommand ReinitialiserCommand { get; }
    public RelayCommand ChangerMonMotDePasseCommand { get; }
    public RelayCommand GenererMesCodesCommand { get; }
    public RelayCommand ValiderSanctionCommand { get; }
    public RelayCommand AnnulerSanctionCommand { get; }

    private readonly bool _autorise;

    public UtilisateursViewModel()
    {
        NouveauCommand = new RelayCommand(_ => Nouveau());
        EnregistrerCommand = new RelayCommand(_ => Enregistrer());
        BasculerEtatCommand = new RelayCommand(_ => BasculerEtat());
        AnonymiserCommand = new RelayCommand(_ => Anonymiser());
        ReinitialiserCommand = new RelayCommand(_ => Reinitialiser());
        ChangerMonMotDePasseCommand = new RelayCommand(_ => ChangerMonMotDePasse());
        GenererMesCodesCommand = new RelayCommand(_ => GenererMesCodes());
        ValiderSanctionCommand = new RelayCommand(_ => DeciderSanction(true));
        AnnulerSanctionCommand = new RelayCommand(_ => DeciderSanction(false));

        // Écran sensible : on revérifie le droit d'accès (règle 8.7)
        _autorise = AuthService.PeutAcceder("Utilisateurs");
        if (!_autorise)
        {
            MessageErreur = "Accès réservé à l'administrateur.";
            return;
        }

        ChargerPressings();
        ChargerListe(null);
        ChargerSanctions();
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
            PeutAnonymiser = false;
            Nom = "";
            Login = "";
            Email = "";
            Telephone = "";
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
            PeutAnonymiser = PeutEditer && u.Id != Session.UtilisateurCourant?.Id;
            Nom = u.Nom;
            Login = u.Login;
            Email = u.Email ?? "";
            Telephone = u.Telephone ?? "";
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

    // Vrai (et message affiché) si l'e-mail est refusé. Obligatoire et unique pour un super administrateur.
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

    // Vrai (et message affiché) si le téléphone est refusé. Obligatoire pour un administrateur.
    // Le numéro est une donnée personnelle : il n'apparaît jamais dans un message d'erreur.
    private bool TelephoneRefuse()
    {
        var tel = (Telephone ?? "").Trim();

        if (Role == RoleUtilisateur.Admin && tel.Length == 0)
        {
            MessageErreur = "Le téléphone est obligatoire pour un administrateur : il sert à le joindre.";
            return true;
        }

        if (tel.Length > 0)
        {
            var caracteresPermis = tel.All(c => char.IsDigit(c) || c is ' ' or '+' or '-' or '.' or '(' or ')');
            var chiffres = tel.Count(char.IsDigit);
            if (!caracteresPermis || chiffres < 8 || chiffres > 15)
            {
                MessageErreur = "Le numéro de téléphone n'est pas valide (entre 8 et 15 chiffres).";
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
        if (TelephoneRefuse()) return;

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
            Telephone = string.IsNullOrWhiteSpace(Telephone) ? null : Telephone.Trim(),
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
        if (TelephoneRefuse()) return;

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
            UtilisateurRepository.ModifierContacts(_idEnEdition, Telephone, Email);

            ChargerListe(_idEnEdition);
            ToastService.Succes("Modifications enregistrées.");
        }
        catch (Exception ex)
        {
            MessageErreur = MessageTechnique(ex);
        }
    }

    // Désactiver est réversible : le compte ne peut plus se connecter, mais on peut le réactiver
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

    // Remplace la suppression : irréversible, avec double confirmation. L'historique reste.
    private void Anonymiser()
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
        if (u.Id == Session.UtilisateurCourant?.Id)
        {
            MessageErreur = "Tu ne peux pas anonymiser ton propre compte.";
            return;
        }
        if (u.Role == RoleUtilisateur.SuperAdmin && u.Actif && !PlusieursSuperAdminsActifs())
        {
            MessageErreur = "Tu ne peux pas anonymiser le dernier super administrateur actif.";
            return;
        }

        // Première confirmation : ce qui sera effacé et ce qui sera gardé
        if (!MessageService.Confirmer(
                $"Anonymiser « {u.Nom} » ? Son nom, son téléphone, son e-mail et sa photo seront effacés " +
                "et le compte sera désactivé. Ses commandes et son historique seront conservés.",
                "Continuer", danger: true))
            return;

        // Deuxième confirmation : le caractère définitif
        if (!MessageService.Confirmer(
                "Dernière confirmation : cette action est définitive. Les informations effacées ne pourront pas être récupérées.",
                "Anonymiser", danger: true))
            return;

        try
        {
            if (!UtilisateurRepository.Anonymiser(u.Id))
            {
                MessageErreur = "Tu n'as pas le droit de modifier ce compte.";
                return;
            }

            ChargerListe(null);
            ChargerSanctions();
            ToastService.Succes("Compte anonymisé.");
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

    // ---------- Codes de secours ----------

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

    // ---------- Onglet Sanctions ----------

    private void ChargerSanctions()
    {
        try
        {
            var liste = SanctionRepository.ObtenirProposees();
            Sanctions.Clear();
            foreach (var s in liste)
                Sanctions.Add(s);

            SansSanction = Sanctions.Count == 0;
            TexteOngletSanctions = Sanctions.Count > 0 ? $"Sanctions ({Sanctions.Count})" : "Sanctions";
            SanctionSelectionnee = null;
        }
        catch (Exception ex)
        {
            MessageErreurSanctions = MessageTechnique(ex);
        }
    }

    // L'application propose, l'humain décide : valider ou annuler, avec un commentaire facultatif.
    private void DeciderSanction(bool valider)
    {
        if (!_autorise) return;
        MessageErreurSanctions = "";

        var s = SanctionSelectionnee;
        if (s == null)
        {
            MessageErreurSanctions = "Sélectionne d'abord une sanction dans la liste.";
            return;
        }

        try
        {
            // Personne ne décide d'une sanction qui le concerne
            if (s.UtilisateurId == Session.UtilisateurCourant?.Id)
            {
                MessageErreurSanctions = "Tu ne peux pas décider une sanction qui te concerne.";
                return;
            }

            // Même hiérarchie que pour les comptes : un administrateur ne décide pas pour un autre administrateur
            var concerne = RecuperationRepository.ObtenirUtilisateur(s.UtilisateurId);
            if (concerne != null && !AuthService.PeutGererRole(concerne.Role))
            {
                MessageErreurSanctions = "Tu n'as pas le droit de décider cette sanction.";
                return;
            }

            var question = valider
                ? $"Valider la sanction proposée pour « {s.NomUtilisateur} » ?"
                : $"Annuler la sanction proposée pour « {s.NomUtilisateur} » ?";
            if (!MessageService.Confirmer(question, valider ? "Valider" : "Annuler la sanction", danger: valider))
                return;

            SanctionRepository.Decider(s.Id, valider, (CommentaireSanction ?? "").Trim());

            CommentaireSanction = "";
            ChargerSanctions();
            ToastService.Succes(valider ? "Sanction validée." : "Sanction annulée.");
        }
        catch (Exception ex)
        {
            MessageErreurSanctions = MessageTechnique(ex);
        }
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