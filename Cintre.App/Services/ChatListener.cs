using Cintre.App.Data;
using Npgsql;

namespace Cintre.App.Services;

// Propriétaire : Essomba (S2-07)
// Temps réel : PostgreSQL envoie une notification (NOTIFY cintre_message) dès qu'un message est écrit.
// Secours : toutes les 5 secondes on regarde aussi s'il y a du nouveau, au cas où l'écoute serait tombée.
// MessageRecu est déclenché sur un thread de fond : l'interface doit passer par son Dispatcher.
public static class ChatListener
{
    public static event Action<int, long>? MessageRecu;   // (conversationId, messageId)

    private const int TailleMemoire = 500;      // identifiants déjà signalés qu'on garde en mémoire
    private const int Recouvrement = 100;       // le secours remonte un peu : un message peut être validé en retard

    private static readonly object _verrou = new();
    private static readonly object _verrouSecours = new();
    private static readonly HashSet<long> _signales = new();
    private static readonly Queue<long> _ordre = new();

    private static CancellationTokenSource? _arret;
    private static Timer? _secours;
    private static long _dernierId = -1;        // -1 = pas encore initialisé
    private static bool _echecSignale;

    public static void Demarrer()
    {
        lock (_verrou)
        {
            if (_arret != null) return;         // déjà en route

            _signales.Clear();
            _ordre.Clear();
            _dernierId = -1;
            _echecSignale = false;

            _arret = new CancellationTokenSource();
            var jeton = _arret.Token;

            _ = Task.Run(() => BoucleEcouteAsync(jeton));
            _secours = new Timer(_ => Secours(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        }
    }

    public static void Arreter()
    {
        lock (_verrou)
        {
            _arret?.Cancel();
            _arret = null;
            _secours?.Dispose();
            _secours = null;
        }
    }

    // Connexion dédiée (hors pool) ; reconnexion automatique avec une attente de 1, 2, 4... jusqu'à 15 secondes
    private static async Task BoucleEcouteAsync(CancellationToken jeton)
    {
        int attente = 1;

        while (!jeton.IsCancellationRequested)
        {
            NpgsqlConnection? cx = null;
            try
            {
                cx = DbConnectionFactory.CreerEcoute();
                cx.Notification += (_, e) => SurNotification(e.Payload);

                await using (var commande = new NpgsqlCommand("LISTEN cintre_message", cx))
                    await commande.ExecuteNonQueryAsync(jeton);

                attente = 1;
                _echecSignale = false;

                // Sans WaitAsync, Npgsql ne lit jamais les notifications
                while (!jeton.IsCancellationRequested)
                    await cx.WaitAsync(jeton);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                SignalerEchec(ex);
            }
            finally
            {
                if (cx != null) await cx.DisposeAsync();
            }

            try { await Task.Delay(TimeSpan.FromSeconds(attente), jeton); }
            catch (OperationCanceledException) { break; }

            attente = Math.Min(attente * 2, 15);
        }
    }

    // Contenu de la notification : « idConversation:idMessage »
    private static void SurNotification(string? contenu)
    {
        try
        {
            var parties = (contenu ?? "").Split(':');
            if (parties.Length != 2
                || !int.TryParse(parties[0], out int conversationId)
                || !long.TryParse(parties[1], out long messageId))
                return;

            // La notification part pour tous les pressings : on ne signale que mes conversations
            int? moi = Session.UtilisateurCourant?.Id;
            if (moi == null || !ChatRepository.EstMembre(conversationId, moi.Value)) return;

            Signaler(conversationId, messageId);
        }
        catch (Exception ex)
        {
            SignalerEchec(ex);
        }
    }

    // Secours : les messages plus récents que le dernier vu
    private static void Secours()
    {
        if (!Monitor.TryEnter(_verrouSecours)) return;     // le passage précédent n'est pas fini
        try
        {
            int? moi = Session.UtilisateurCourant?.Id;
            if (moi == null) return;

            if (_dernierId < 0)
            {
                _dernierId = ChatRepository.DernierIdMessage();   // on part de maintenant, sans rejouer l'historique
                return;
            }

            foreach (var signal in ChatRepository.ObtenirNouveaux(moi.Value, _dernierId - Recouvrement))
                Signaler(signal.ConversationId, signal.Id);
        }
        catch (Exception ex)
        {
            SignalerEchec(ex);
        }
        finally
        {
            Monitor.Exit(_verrouSecours);
        }
    }

    // La notification et le secours peuvent voir le même message : on ne le signale qu'une fois
    private static void Signaler(int conversationId, long messageId)
    {
        lock (_verrou)
        {
            if (!_signales.Add(messageId)) return;

            _ordre.Enqueue(messageId);
            while (_ordre.Count > TailleMemoire)
                _signales.Remove(_ordre.Dequeue());

            if (messageId > _dernierId) _dernierId = messageId;
        }

        try
        {
            MessageRecu?.Invoke(conversationId, messageId);
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Abonné de MessageRecu", ex);
        }
    }

    // Une panne est écrite une fois dans le journal, pas toutes les 5 secondes
    private static void SignalerEchec(Exception ex)
    {
        if (_echecSignale) return;
        _echecSignale = true;
        Journal.Ecrire("Messagerie : écoute interrompue (reconnexion automatique)", ex);
    }
}