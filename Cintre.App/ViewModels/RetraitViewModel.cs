using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Une ligne à afficher : un texte à gauche, une valeur à droite
public class LigneAffichage
{
    public string Texte { get; set; } = "";
    public string Valeur { get; set; } = "";
}

// Propriétaire : Valdez
public class RetraitViewModel : ViewModelBase
{
    // Mémorise qu'un téléphone s'est déjà connecté dans la session tant que le serveur tourne
    private static bool _telephoneDejaConnecte;

    private string _ticketSaisi = "";
    private string _montantSaisi = "";
    private string _messageErreur = "";
    private string _messageSucces = "";
    private Commande? _commande;
    private Client? _client;
    private ModePaiement _mode = ModePaiement.Especes;

    // Vrai pendant une recherche ou un retrait : les scans reçus alors sont ignorés (T35)
    private bool _occupe;

    // Évite les doubles abonnements si Loaded se déclenche plusieurs fois (T51)
    private bool _abonneScanMobile;

    // Vrai quand un téléphone s'est connecté au serveur de scan (T51)
    private bool _telephoneEstConnecte;

    // Déclenché quand le linge a été remis : la vue joue l'animation de succès
    public event Action? RetraitReussi;

    // Demande à la vue de remettre le curseur dans le champ ticket, prêt pour le scan suivant (T35)
    public event Action? FocusTicketDemande;

    public ObservableCollection<LigneAffichage> Lignes { get; } = new();
    public ObservableCollection<LigneAffichage> Paiements { get; } = new();

    public RelayCommand RechercherCommand { get; }
    public RelayCommand EncaisserCommand { get; }
    public RelayCommand RemettreCommand { get; }
    public RelayCommand JumelerCommand { get; }
    public RelayCommand EnvoyerWhatsAppCommand { get; }

    public RetraitViewModel()
    {
        RechercherCommand = new RelayCommand(_ => Rechercher());
        EncaisserCommand = new RelayCommand(_ => Encaisser(), _ => PeutPayer);
        RemettreCommand = new RelayCommand(_ => Remettre(), _ => PeutRemettre);
        JumelerCommand = new RelayCommand(_ => OuvrirJumelage());
        EnvoyerWhatsAppCommand = new RelayCommand(_ => EnvoyerRecuWhatsApp(), _ => PeutEnvoyerWhatsApp);
    }

    // ===== Scan mobile (T51) =====

    /// Point vert à côté du bouton « Utiliser mon téléphone » quand un téléphone est connecté.
    public bool TelephoneEstConnecte
    {
        get => _telephoneEstConnecte;
        private set => SetProperty(ref _telephoneEstConnecte, value);
    }

    /// Appelé par la vue au Loaded : s'abonne aux événements du serveur de scan mobile.
    public void SAbonnerAuScanMobile()
    {
        // Conserve le voyant vert si on revient sur l'écran alors que le serveur tourne déjà
        TelephoneEstConnecte = ScanServeurService.EstDemarre && _telephoneDejaConnecte;

        if (_abonneScanMobile) return;
        _abonneScanMobile = true;
        ScanServeurService.TicketRecu += OnTicketRecu;
        ScanServeurService.TelephoneConnecte += OnTelephoneConnecte;
    }

    /// Appelé par la vue au Unloaded : coupe les abonnements pour ignorer les scans hors de cet écran.
    public void SeDesabonnerDuScanMobile()
    {
        if (!_abonneScanMobile) return;
        _abonneScanMobile = false;
        ScanServeurService.TicketRecu -= OnTicketRecu;
        ScanServeurService.TelephoneConnecte -= OnTelephoneConnecte;
    }

    /// Réception d'un ticket scanné depuis le téléphone (déjà exécuté sur le thread d'interface).
    private void OnTicketRecu(string ticket)
    {
        if (_occupe) return;

        MarquerTelephoneConnecte();
        TicketSaisi = ticket;
        ToastService.Info($"Ticket reçu du téléphone : {ticket}");
        Rechercher();
    }

    /// Signale qu'un téléphone a ouvert la page de scan.
    private void OnTelephoneConnecte() => MarquerTelephoneConnecte();

    private void MarquerTelephoneConnecte()
    {
        _telephoneDejaConnecte = true;
        TelephoneEstConnecte = true;
    }

    /// Démarre le serveur si besoin, puis ouvre la fenêtre modale de jumelage.
    private void OuvrirJumelage()
    {
        try
        {
            if (!ScanServeurService.EstDemarre && !ScanServeurService.Demarrer())
                return; // Le service a déjà affiché un toast explicatif

            var fenetre = new Views.JumelageWindow();

            var proprietaire = Application.Current?.MainWindow;
            if (proprietaire is { IsLoaded: true, IsVisible: true })
                fenetre.Owner = proprietaire;
            else
                fenetre.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            fenetre.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Impossible d'ouvrir le jumelage téléphone : " + ex.Message);
        }
    }

    // ===== Saisies =====

    public string TicketSaisi
    {
        get => _ticketSaisi;
        set => SetProperty(ref _ticketSaisi, value);
    }

    public string MontantSaisi
    {
        get => _montantSaisi;
        set => SetProperty(ref _montantSaisi, value);
    }

    // Les trois boutons radio du mode de paiement
    public bool ModeEspeces
    {
        get => _mode == ModePaiement.Especes;
        set { if (value) ChoisirMode(ModePaiement.Especes); }
    }

    public bool ModeMobileMoney
    {
        get => _mode == ModePaiement.MobileMoney;
        set { if (value) ChoisirMode(ModePaiement.MobileMoney); }
    }

    public bool ModeCarte
    {
        get => _mode == ModePaiement.Carte;
        set { if (value) ChoisirMode(ModePaiement.Carte); }
    }

    private void ChoisirMode(ModePaiement mode)
    {
        _mode = mode;
        OnPropertyChanged(nameof(ModeEspeces));
        OnPropertyChanged(nameof(ModeMobileMoney));
        OnPropertyChanged(nameof(ModeCarte));
    }

    // ===== Messages =====

    public string MessageErreur
    {
        get => _messageErreur;
        set
        {
            if (SetProperty(ref _messageErreur, value))
                OnPropertyChanged(nameof(AErreur));
        }
    }

    public bool AErreur => !string.IsNullOrEmpty(_messageErreur);

    public string MessageSucces
    {
        get => _messageSucces;
        set
        {
            if (SetProperty(ref _messageSucces, value))
                OnPropertyChanged(nameof(ASucces));
        }
    }

    public bool ASucces => !string.IsNullOrEmpty(_messageSucces);

    // ===== Affichage du résultat =====

    public bool AResultat => _commande != null;
    public bool SansResultat => _commande == null;

    public string ClientNom => _commande?.ClientNom ?? "";
    public string NumeroTicket => _commande?.NumeroTicket ?? "";
    public string TotalTexte => Fcfa(_commande?.MontantTotal ?? 0);
    public string PayeTexte => Fcfa(_commande?.MontantPaye ?? 0);
    public string ResteTexte => Fcfa(_commande?.Reste ?? 0);

    public string StatutTexte => _commande?.Statut switch
    {
        StatutCommande.Recu => "Reçu",
        StatutCommande.EnTraitement => "En traitement",
        StatutCommande.Pret => "Prêt",
        StatutCommande.Retire => "Retiré",
        StatutCommande.Annule => "Annulé",
        _ => ""
    };

    public Brush CouleurStatut => Couleur(_commande?.Statut switch
    {
        StatutCommande.Recu => "StatutRecuBrush",
        StatutCommande.EnTraitement => "StatutTraitementBrush",
        StatutCommande.Pret => "StatutPretBrush",
        StatutCommande.Retire => "StatutRetireBrush",
        StatutCommande.Annule => "StatutAnnuleBrush",
        _ => "TexteDiscretBrush"
    });

    // Rouge tant qu'il reste de l'argent à encaisser, vert quand c'est soldé
    public Brush CouleurReste => Couleur((_commande?.Reste ?? 0) > 0 ? "DangerBrush" : "SuccesBrush");

    public bool PeutPayer =>
        _commande != null && _commande.Statut != StatutCommande.Annule && _commande.Reste > 0;

    public bool PeutRemettre =>
        _commande != null && _commande.Statut == StatutCommande.Pret && _commande.Reste <= 0;

    // Le reçu WhatsApp n'est proposé qu'après un retrait effectif et si le client a un téléphone (T56)
    public bool PeutEnvoyerWhatsApp =>
        _commande != null
        && _commande.Statut == StatutCommande.Retire
        && _client != null
        && !string.IsNullOrWhiteSpace(_client.Telephone);

    // Explique à l'utilisateur pourquoi le bouton "Remettre le linge" est (in)actif
    public string AideRetrait
    {
        get
        {
            if (_commande == null) return "";
            if (_commande.Statut == StatutCommande.Annule) return "Cette commande est annulée.";
            if (_commande.Statut == StatutCommande.Retire)
                return $"Déjà retiré le {_commande.DateRetrait:dd/MM/yyyy 'à' HH:mm}.";
            if (_commande.Statut != StatutCommande.Pret) return "Linge pas encore prêt.";
            if (_commande.Reste > 0) return $"Il reste {_commande.Reste:N0} FCFA à payer.";
            return "Tout est payé : le linge peut être remis.";
        }
    }

    // ===== Actions =====

    // Une recherche à la fois : un scan reçu pendant le traitement est ignoré (T35)
    private void Rechercher()
    {
        if (_occupe) return;
        _occupe = true;
        try { RechercherInterne(); }
        finally
        {
            _occupe = false;
            FocusTicketDemande?.Invoke();
        }
    }

    private void RechercherInterne()
    {
        MessageErreur = "";
        MessageSucces = "";

        var ticket = (TicketSaisi ?? "").Trim().ToUpperInvariant();
        if (ticket.Length == 0)
        {
            Effacer();
            MessageErreur = "Saisis un numéro de ticket.";
            return;
        }

        try
        {
            var c = CommandeRepository.ObtenirParTicket(ticket);
            if (c == null)
            {
                Effacer();
                // Le champ est vidé : le scan suivant repart d'une page blanche
                TicketSaisi = "";
                MessageErreur = $"Aucune commande trouvée pour le ticket {ticket}.";
                return;
            }

            // Si le ticket n'a pas rempli le nom du client ni les articles, on complète
            // avec ObtenirParId, sans jamais écraser une information déjà présente
            if (string.IsNullOrWhiteSpace(c.ClientNom) || c.Lignes.Count == 0)
            {
                var complete = CommandeRepository.ObtenirParId(c.Id);
                if (complete != null)
                {
                    if (string.IsNullOrWhiteSpace(c.ClientNom))
                        c.ClientNom = complete.ClientNom;
                    if (c.Lignes.Count == 0)
                        c.Lignes = complete.Lignes;
                }
            }

            Charger(c);
        }
        catch (Exception ex)
        {
            // Un problème de base ou de ticket ne doit jamais faire planter l'écran
            Effacer();
            MessageErreur = "Recherche impossible : " + ex.Message;
        }
    }

    private void Encaisser()
    {
        MessageErreur = "";
        MessageSucces = "";

        if (_commande == null) return;

        var utilisateur = Session.UtilisateurCourant;
        if (utilisateur == null)
        {
            MessageErreur = "Aucun utilisateur connecté.";
            return;
        }

        if (!LireMontant(out decimal montant))
        {
            MessageErreur = "Saisis un montant valide.";
            return;
        }

        var (ok, message) = PaiementService.Valider(_commande, montant);
        if (!ok)
        {
            MessageErreur = message;
            return;
        }

        try
        {
            var p = new Paiement
            {
                CommandeId = _commande.Id,
                Montant = montant,
                Mode = _mode,
                UtilisateurId = utilisateur.Id
            };
            p.Id = PaiementRepository.Enregistrer(p);
            p.DatePaiement = DateTime.Now;

            // On recharge la commande pour avoir le vrai montant payé et le vrai reste
            var maj = CommandeRepository.ObtenirParId(_commande.Id);
            if (maj == null)
            {
                _commande.MontantPaye += montant;
                maj = _commande;
            }
            Charger(maj);

            if (MessageService.Confirmer($"Paiement de {montant:N0} FCFA enregistré.\nImprimer le reçu ?"))
                RecuService.Imprimer(p, maj);
        }
        catch (Exception ex)
        {
            MessageErreur = "Paiement impossible : " + ex.Message;
        }
    }

    // Un retrait à la fois : impossible d'en déclencher deux en même temps (T35)
    private void Remettre()
    {
        if (_occupe) return;
        _occupe = true;
        try { RemettreInterne(); }
        finally
        {
            _occupe = false;
            FocusTicketDemande?.Invoke();
        }
    }

    private void RemettreInterne()
    {
        MessageErreur = "";
        MessageSucces = "";

        if (_commande == null) return;

        var utilisateur = Session.UtilisateurCourant;
        if (utilisateur == null)
        {
            MessageErreur = "Aucun utilisateur connecté.";
            return;
        }

        // Toutes les règles (statut Prêt, solde à zéro, points) sont dans RetraitService
        var (ok, message) = RetraitService.Retirer(_commande.NumeroTicket, utilisateur.Id);
        if (!ok)
        {
            MessageErreur = message;
            return;
        }

        var commandeNotif = _commande;
        bool rechargee = false;
        try
        {
            var maj = CommandeRepository.ObtenirParTicket(_commande.NumeroTicket);
            if (maj != null)
            {
                Charger(maj);
                commandeNotif = maj;
                rechargee = true;
            }
        }
        catch (Exception ex)
        {
            MessageErreur = "Le retrait est fait, mais l'affichage n'a pas pu être actualisé : " + ex.Message;
        }

        if (!rechargee)
        {
            // Même si le rechargement échoue, le retrait vient d'aboutir en base :
            // on met à jour l'état local pour afficher le bouton WhatsApp et dater la notification.
            _commande.Statut = StatutCommande.Retire;
            _commande.DateRetrait ??= DateTime.Now;
            RafraichirResultat();
        }

        MessageSucces = message;
        // Le champ est vidé : le prochain ticket peut être scanné tout de suite
        TicketSaisi = "";
        RetraitReussi?.Invoke();

        // Envoi automatique en tâche de fond pour ne jamais figer ni bloquer un retrait (T56)
        var clientNotif = _client ?? ChargerClientSilencieux(commandeNotif.ClientId);
        if (clientNotif != null)
            _ = EnvoyerEmailRetraitAsync(commandeNotif, clientNotif);
    }

    // ===== Notifications au retrait (T56) =====

    private void EnvoyerRecuWhatsApp()
    {
        if (_commande == null) return;

        var client = _client ?? ChargerClientSilencieux(_commande.ClientId);
        if (client == null)
        {
            MessageService.Erreur("Impossible de retrouver les coordonnées du client.");
            return;
        }

        byte[]? imagePng = null;
        try
        {
            imagePng = TicketService.GenererImagePng(_commande, client);
        }
        catch
        {
            // Un souci d'image ne doit pas empêcher d'ouvrir la conversation avec le texte
        }

        NotificationService.PreparerWhatsApp(EvenementNotification.Retrait, _commande, client, imagePng);
    }

    // L'envoi SMTP est lancé sans await bloquant : même sans Internet, le retrait reste validé
    // et seul un toast signale l'échec éventuel.
    private async Task EnvoyerEmailRetraitAsync(Commande commande, Client client)
    {
        const string msgEchec = "Retrait effectué, mais l'email de remerciement n'a pas pu être envoyé.";
        try
        {
            if (string.IsNullOrWhiteSpace(client.Email) || !EmailService.EstConfigure())
                return;

            // Vérifie en base qu'aucun email de retrait n'a déjà été envoyé pour cette commande
            bool dejaEnvoye = await Task.Run(() =>
                NotificationService.ADejaEteEnvoyee(commande.Id, EvenementNotification.Retrait, CanalNotification.Email));
            if (dejaEnvoye)
                return;

            var (pdf, png) = await Task.Run(() => GenererPiecesJointesSilencieux(commande, client));

            bool ok = await NotificationService.EnvoyerEmailAsync(
                EvenementNotification.Retrait, commande, client, pdf, png);

            if (ok)
                ToastService.Succes($"Email de remerciement envoyé à {client.Email.Trim()}.");
            else
                ToastService.Erreur(msgEchec);
        }
        catch
        {
            // Jamais d'exception non observée en tâche de fond
            ToastService.Erreur(msgEchec);
        }
    }

    private static (byte[]? pdf, byte[]? png) GenererPiecesJointesSilencieux(Commande commande, Client client)
    {
        try
        {
            return (TicketService.GenererPdf(commande, client), null);
        }
        catch
        {
            // Si le PDF échoue (ex. PdfSharp), on tente au moins l'image PNG du ticket
            try { return (null, TicketService.GenererImagePng(commande, client)); }
            catch { return (null, null); }
        }
    }

    // La fiche client sert aux notifications : un échec de lecture ne doit jamais bloquer l'écran Retrait
    private static Client? ChargerClientSilencieux(int clientId)
    {
        try { return ClientRepository.ObtenirParId(clientId); }
        catch { return null; }
    }

    // ===== Outils =====

    private void Charger(Commande c)
    {
        _commande = c;
        _client = ChargerClientSilencieux(c.ClientId);

        Lignes.Clear();
        foreach (var l in c.Lignes)
        {
            Lignes.Add(new LigneAffichage
            {
                Texte = $"{l.Quantite} × {l.TypeVetementNom} ({l.ServiceNom})",
                Valeur = Fcfa(l.SousTotal)
            });
        }

        Paiements.Clear();
        foreach (var p in PaiementRepository.ObtenirParCommande(c.Id))
        {
            Paiements.Add(new LigneAffichage
            {
                Texte = $"{p.DatePaiement:dd/MM/yyyy HH:mm} · {RecuService.LibelleMode(p.Mode)}",
                Valeur = Fcfa(p.Montant)
            });
        }

        // Le champ montant est prérempli avec le reste à payer
        MontantSaisi = c.Reste > 0 ? c.Reste.ToString("0") : "";
        RafraichirResultat();
    }

    private void Effacer()
    {
        _commande = null;
        _client = null;
        Lignes.Clear();
        Paiements.Clear();
        MontantSaisi = "";
        RafraichirResultat();
    }

    private void RafraichirResultat()
    {
        foreach (var nom in new[]
        {
            nameof(AResultat), nameof(SansResultat), nameof(ClientNom), nameof(NumeroTicket),
            nameof(TotalTexte), nameof(PayeTexte), nameof(ResteTexte), nameof(StatutTexte),
            nameof(CouleurStatut), nameof(CouleurReste), nameof(PeutPayer), nameof(PeutRemettre),
            nameof(PeutEnvoyerWhatsApp), nameof(AideRetrait)
        })
        {
            OnPropertyChanged(nom);
        }
    }

    // Accepte "2500", "2 500" ou "2500,0" ; les espaces (même insécables) sont ignorés
    private bool LireMontant(out decimal montant)
    {
        var texte = (MontantSaisi ?? "")
            .Replace(" ", "").Replace("\u00A0", "").Replace("\u202F", "");

        return decimal.TryParse(texte, NumberStyles.Number, CultureInfo.CurrentCulture, out montant)
            || decimal.TryParse(texte, NumberStyles.Number, CultureInfo.InvariantCulture, out montant);
    }

    private static string Fcfa(decimal montant) => montant.ToString("N0") + " FCFA";

    private static Brush Couleur(string cle)
        => Application.Current?.TryFindResource(cle) as Brush ?? Brushes.Gray;
}
