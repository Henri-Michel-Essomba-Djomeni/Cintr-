using System.Collections.ObjectModel;
using System.IO;
using System.Media;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Un collègue dans la colonne de gauche : point vert (en ligne) ou gris, et ses messages non lus
public class ContactChat : ViewModelBase
{
    public int Id { get; init; }
    public string Nom { get; init; } = "";

    private bool _enLigne;
    public bool EnLigne { get => _enLigne; set => SetProperty(ref _enLigne, value); }

    private int _nonLus;
    public int NonLus { get => _nonLus; set => SetProperty(ref _nonLus, value); }
}

// Propriétaire : Essomba (S2-08)
public class ChatViewModel : ViewModelBase, IDisposable
{
    private const int TaillePage = 50;

    private static readonly Dictionary<int, string> _noms = new();
    private static readonly string FichierPrefs = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cintre", "messagerie.json");

    public sealed class PreferencesChat
    {
        public bool SonActif { get; set; } = true;
    }

    private readonly DispatcherTimer _minuteurPresence = new() { Interval = TimeSpan.FromSeconds(20) };
    private bool _enMiseAJour;                 // vrai pendant la reconstruction des listes : la sélection ne rouvre rien
    private int? _conversationCouranteId;
    private int? _contactCourantId;

    // ---------- Propriétés liées à l'interface ----------

    public ObservableCollection<ConversationResume> Conversations { get; } = new();        // toutes mes conversations
    public ObservableCollection<ConversationResume> ConversationsFixes { get; } = new();   // « Équipe » et « Alertes »
    public ObservableCollection<ContactChat> Collegues { get; } = new();
    public ObservableCollection<Message> MessagesCourants { get; } = new();

    private string _texteSaisi = "";
    public string TexteSaisi { get => _texteSaisi; set => SetProperty(ref _texteSaisi, value); }

    private int _nonLus;
    public int NonLus { get => _nonLus; set => SetProperty(ref _nonLus, value); }

    private bool _estOuvert;
    public bool EstOuvert
    {
        get => _estOuvert;
        set
        {
            if (!SetProperty(ref _estOuvert, value)) return;
            if (value) _ = AuOuvertureAsync();
            else _minuteurPresence.Stop();
        }
    }

    private string _titreConversation = "";
    public string TitreConversation { get => _titreConversation; private set => SetProperty(ref _titreConversation, value); }

    private bool _peutEcrire;
    public bool PeutEcrire { get => _peutEcrire; private set => SetProperty(ref _peutEcrire, value); }

    private bool _peutChargerPlus;
    public bool PeutChargerPlus { get => _peutChargerPlus; private set => SetProperty(ref _peutChargerPlus, value); }

    private bool _aucuneConversation = true;
    public bool AucuneConversation { get => _aucuneConversation; private set => SetProperty(ref _aucuneConversation, value); }

    private bool _sonActif;
    public bool SonActif
    {
        get => _sonActif;
        set
        {
            if (SetProperty(ref _sonActif, value))
                EcrirePreferences(value);
        }
    }

    private ConversationResume? _fixeSelectionnee;
    public ConversationResume? FixeSelectionnee
    {
        get => _fixeSelectionnee;
        set
        {
            if (!SetProperty(ref _fixeSelectionnee, value) || _enMiseAJour || value == null) return;

            if (_contactSelectionne != null)
            {
                _contactSelectionne = null;
                _contactCourantId = null;
                OnPropertyChanged(nameof(ContactSelectionne));
            }
            _ = OuvrirConversationAsync(value.Id, value.Nom, value.Type == TypeConversation.Systeme);
        }
    }

    private ContactChat? _contactSelectionne;
    public ContactChat? ContactSelectionne
    {
        get => _contactSelectionne;
        set
        {
            if (!SetProperty(ref _contactSelectionne, value) || _enMiseAJour || value == null) return;

            if (_fixeSelectionnee != null)
            {
                _fixeSelectionnee = null;
                OnPropertyChanged(nameof(FixeSelectionnee));
            }
            _ = OuvrirDirectAsync(value);
        }
    }

    public ICommand EnvoyerCommand { get; set; } = null!;
    public ICommand OuvrirConversationCommand { get; set; } = null!;
    public ICommand ExecuterActionCommand { get; set; } = null!;
    public ICommand OuvrirTicketCommand { get; }
    public ICommand BasculerPanneauCommand { get; }
    public ICommand FermerCommand { get; }
    public ICommand ChargerPlusCommand { get; }

    public ChatViewModel()
    {
        _sonActif = LirePreferences();

        EnvoyerCommand = new RelayCommand(async _ => await EnvoyerAsync());
        OuvrirConversationCommand = new RelayCommand(async p => await OuvrirDepuisParametreAsync(p));
        ExecuterActionCommand = new RelayCommand(p => { if (p is ActionRapide action) ExecuterAction(action); });
        OuvrirTicketCommand = new RelayCommand(p => { if (p is string ticket) OuvrirTicket(ticket); });
        BasculerPanneauCommand = new RelayCommand(_ => EstOuvert = !EstOuvert);
        FermerCommand = new RelayCommand(_ => EstOuvert = false);
        ChargerPlusCommand = new RelayCommand(async _ => await ChargerPlusAnciensAsync());

        _minuteurPresence.Tick += (_, _) => _ = ActualiserListesAsync();
    }

    // Nom affiché au-dessus d'un message : « Cintré » pour l'application, « Collègue » si la personne n'est plus dans la liste
    public static string NomDe(int? utilisateurId)
    {
        if (utilisateurId == null) return "Cintré";
        return _noms.TryGetValue(utilisateurId.Value, out var nom) ? nom : "Collègue";
    }

    // À appeler une fois la fenêtre principale ouverte : écoute les messages et charge le badge
    public void Demarrer()
    {
        ChatListener.MessageRecu += OnMessageRecu;
        _ = ActualiserListesAsync();
    }

    public void Dispose()
    {
        ChatListener.MessageRecu -= OnMessageRecu;
        _minuteurPresence.Stop();
    }

    // ---------- Chargement ----------

    // Conversations, collègues, présence et badge : lus hors du fil d'interface, affichés ensuite
    private async Task ActualiserListesAsync()
    {
        try
        {
            var moi = Session.UtilisateurCourant;
            if (moi == null) return;
            int? pressing = Session.PressingCourantId;

            var (conversations, utilisateurs, enLigne) = await Task.Run(() =>
            {
                var liste = ChatService.ObtenirConversations();
                // Sans pressing choisi (super administrateur en mode « Tous »), pas de liste de collègues
                var gens = pressing != null ? UtilisateurRepository.ObtenirTous(pressing) : new List<Utilisateur>();
                var presents = pressing != null ? PresenceService.ObtenirEnLigne() : new HashSet<int>();
                return (liste, gens, presents);
            });

            _enMiseAJour = true;
            try
            {
                Conversations.Clear();
                foreach (var c in conversations) Conversations.Add(c);

                ConversationsFixes.Clear();
                foreach (var c in conversations
                             .Where(c => c.Type != TypeConversation.Direct)
                             .OrderBy(c => c.Type == TypeConversation.Systeme ? 1 : 0)
                             .ThenBy(c => c.Nom))
                    ConversationsFixes.Add(PourAffichage(c));

                _noms[moi.Id] = moi.Nom;
                foreach (var u in utilisateurs) _noms[u.Id] = u.Nom;

                var visibles = utilisateurs.Where(u => u.Actif && u.Id != moi.Id).OrderBy(u => u.Nom).ToList();

                // Mise à jour sur place : la sélection et la position dans la liste ne bougent pas
                foreach (var parti in Collegues.Where(c => visibles.All(u => u.Id != c.Id)).ToList())
                    Collegues.Remove(parti);

                foreach (var u in visibles)
                {
                    var contact = Collegues.FirstOrDefault(c => c.Id == u.Id);
                    if (contact == null)
                    {
                        contact = new ContactChat { Id = u.Id, Nom = u.Nom };
                        Collegues.Add(contact);
                    }
                    contact.EnLigne = enLigne.Contains(u.Id);
                    contact.NonLus = conversations
                        .FirstOrDefault(c => c.Type == TypeConversation.Direct && c.AutreUtilisateurId == u.Id)?.NonLus ?? 0;
                }

                NonLus = conversations.Sum(c => c.NonLus);

                FixeSelectionnee = ConversationsFixes.FirstOrDefault(c => c.Id == _conversationCouranteId);
                ContactSelectionne = Collegues.FirstOrDefault(c => c.Id == _contactCourantId);
            }
            finally
            {
                _enMiseAJour = false;
            }
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Messagerie : actualisation des listes", ex);
        }
    }

    // La conversation « système » s'appelle « Alertes » dans l'interface
    private static ConversationResume PourAffichage(ConversationResume c)
        => c.Type != TypeConversation.Systeme
            ? c
            : new ConversationResume
            {
                Id = c.Id,
                Type = c.Type,
                Nom = "Alertes",
                DernierMessage = c.DernierMessage,
                DernierMessageLe = c.DernierMessageLe,
                NonLus = c.NonLus,
                AutreUtilisateurId = c.AutreUtilisateurId
            };

    private async Task AuOuvertureAsync()
    {
        _minuteurPresence.Start();
        await ActualiserListesAsync();

        if (_conversationCouranteId is not int ouverte)
        {
            var parDefaut = ConversationsFixes.FirstOrDefault();
            if (parDefaut != null) FixeSelectionnee = parDefaut;      // ouvre « Équipe »
            return;
        }

        await ChargerNouveauxMessagesAsync();
        await Task.Run(() => ChatService.MarquerLu(ouverte));
        await ActualiserListesAsync();
    }

    private async Task OuvrirDepuisParametreAsync(object? parametre)
    {
        switch (parametre)
        {
            case ConversationResume c:
                await OuvrirConversationAsync(c.Id, c.Type == TypeConversation.Systeme ? "Alertes" : c.Nom,
                    c.Type == TypeConversation.Systeme);
                break;
            case ContactChat contact:
                await OuvrirDirectAsync(contact);
                break;
        }
    }

    private async Task OuvrirDirectAsync(ContactChat contact)
    {
        try
        {
            _contactCourantId = contact.Id;
            int id = await Task.Run(() => ChatService.ObtenirOuCreerDirect(contact.Id));
            if (_contactCourantId != contact.Id) return;       // une autre personne a été choisie entre-temps
            await OuvrirConversationAsync(id, contact.Nom, false);
        }
        catch (Exception ex)
        {
            SignalerErreur("ouvrir la conversation", ex);
        }
    }

    private async Task OuvrirConversationAsync(int conversationId, string titre, bool lectureSeule)
    {
        try
        {
            _conversationCouranteId = conversationId;
            TitreConversation = titre;
            PeutEcrire = !lectureSeule;
            AucuneConversation = false;
            PeutChargerPlus = false;
            MessagesCourants.Clear();

            var messages = await Task.Run(() => ChatService.ObtenirMessages(conversationId, null, TaillePage));
            if (_conversationCouranteId != conversationId) return;   // entre-temps, une autre conversation s'est ouverte

            foreach (var m in messages) MessagesCourants.Add(m);
            PeutChargerPlus = messages.Count >= TaillePage;

            await Task.Run(() => ChatService.MarquerLu(conversationId));
            await ActualiserListesAsync();
        }
        catch (Exception ex)
        {
            SignalerErreur("ouvrir la conversation", ex);
        }
    }

    // Ajoute à la fin les messages plus récents que le dernier affiché
    private async Task ChargerNouveauxMessagesAsync()
    {
        if (_conversationCouranteId is not int id) return;

        var recents = await Task.Run(() => ChatService.ObtenirMessages(id, null, TaillePage));
        if (_conversationCouranteId != id) return;

        // Calculé après l'attente : deux chargements qui se croisent ne créent jamais de doublon
        long dernier = MessagesCourants.Count > 0 ? MessagesCourants[^1].Id : 0;
        foreach (var m in recents.Where(m => m.Id > dernier))
            MessagesCourants.Add(m);
    }

    // « Messages plus anciens » : insérés en haut du fil
    private async Task ChargerPlusAnciensAsync()
    {
        try
        {
            if (_conversationCouranteId is not int id || MessagesCourants.Count == 0) return;

            long avant = MessagesCourants[0].Id;
            var anciens = await Task.Run(() => ChatService.ObtenirMessages(id, avant, TaillePage));
            if (_conversationCouranteId != id) return;

            for (int i = anciens.Count - 1; i >= 0; i--)
                MessagesCourants.Insert(0, anciens[i]);

            PeutChargerPlus = anciens.Count >= TaillePage;
        }
        catch (Exception ex)
        {
            SignalerErreur("charger les messages", ex);
        }
    }

    // ---------- Envoi ----------

    private async Task EnvoyerAsync()
    {
        string texte = (TexteSaisi ?? "").Trim();
        if (texte.Length == 0 || _conversationCouranteId is not int id) return;

        TexteSaisi = "";      // le champ se vide tout de suite : l'interface reste fluide
        try
        {
            await Task.Run(() => ChatService.Envoyer(id, texte));
            await ChargerNouveauxMessagesAsync();
        }
        catch (Exception ex)
        {
            TexteSaisi = texte;     // rien n'est perdu : le texte revient dans le champ
            SignalerErreur("envoyer le message", ex);
        }
    }

    // ---------- Temps réel ----------

    // Appelé sur un thread de fond par ChatListener : on revient sur le thread de l'interface
    private void OnMessageRecu(int conversationId, long messageId)
    {
        Application.Current?.Dispatcher.InvokeAsync(() => TraiterMessageRecuAsync(conversationId));
    }

    private async Task TraiterMessageRecuAsync(int conversationId)
    {
        try
        {
            int? moi = Session.UtilisateurCourant?.Id;
            if (moi == null) return;

            bool conversationOuverte = EstOuvert && _conversationCouranteId == conversationId;

            var dernier = (await Task.Run(() => ChatService.ObtenirMessages(conversationId, null, 1))).LastOrDefault();

            if (conversationOuverte)
            {
                await ChargerNouveauxMessagesAsync();
                await Task.Run(() => ChatService.MarquerLu(conversationId));
            }

            await ActualiserListesAsync();     // compteurs de non lus et badge de la bulle

            // Pas de toast pour mes propres messages ni pour la conversation que je suis en train de lire
            if (!conversationOuverte && dernier != null && dernier.ExpediteurId != moi)
                Notifier(dernier);
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Messagerie : message reçu", ex);
        }
    }

    private void Notifier(Message message)
    {
        string qui = message.ExpediteurId == null ? "Alerte" : NomDe(message.ExpediteurId);
        string extrait = message.Contenu.ReplaceLineEndings(" ");
        if (extrait.Length > 80) extrait = extrait[..77] + "...";

        if (ToastService.EstPret) ToastService.Info($"{qui} : {extrait}");
        if (SonActif) SystemSounds.Asterisk.Play();
    }

    // ---------- Cartes spéciales ----------

    // Boutons d'une alerte : ActionRapideService est livré avec S2-28
    private static void ExecuterAction(ActionRapide action)
    {
        try
        {
            ActionRapideService.Executer(action.Code, action.Charge);
        }
        catch (NotImplementedException)
        {
            MessageService.Info("Cette action sera disponible bientôt.");
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Action rapide " + action.Code, ex);
            MessageService.Erreur("L'action a échoué : " + ex.Message);
        }
    }

    // Carte Ticket : on ouvre l'écran Commandes sur la commande (reference_id = numéro de ticket)
    private void OuvrirTicket(string ticket)
    {
        EstOuvert = false;
        NavigationService.Naviguer("Commandes");

        if (NavigationService.VueCourante?.DataContext is CommandesViewModel vm)
        {
            vm.Texte = ticket;
            vm.Selection = vm.Commandes.FirstOrDefault(c => c.NumeroTicket == ticket);
        }
    }

    // ---------- Outils ----------

    // Une erreur de saisie ou de droit s'explique à l'utilisateur ; une panne s'écrit dans le journal
    private static void SignalerErreur(string action, Exception ex)
    {
        if (ex is ArgumentException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageService.Info(ex.Message);
            return;
        }

        Journal.Ecrire("Messagerie : " + action, ex);
        MessageService.Erreur($"Messagerie : impossible de {action}. Vérifie la connexion.");
    }

    private static bool LirePreferences()
    {
        try
        {
            if (File.Exists(FichierPrefs))
                return JsonSerializer.Deserialize<PreferencesChat>(File.ReadAllText(FichierPrefs))?.SonActif ?? true;
        }
        catch (Exception) { /* préférence illisible : le son reste activé */ }
        return true;
    }

    private static void EcrirePreferences(bool sonActif)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FichierPrefs)!);
            File.WriteAllText(FichierPrefs, JsonSerializer.Serialize(new PreferencesChat { SonActif = sonActif }));
        }
        catch (Exception) { /* ne pas gêner l'utilisateur pour une préférence */ }
    }
}