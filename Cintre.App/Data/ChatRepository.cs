using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Essomba (S2-07)
// La sécurité par ligne (RLS) isole les pressings ; conversation_membre isole les personnes.
public static class ChatRepository
{
    public const string NomCanalEquipe = "Équipe";

    public sealed class CibleUtilisateur
    {
        public int? PressingId { get; set; }
        public bool Actif { get; set; }
    }

    // (conversation, message) : sert au secours par interrogation
    public sealed class Signal
    {
        public int ConversationId { get; set; }
        public long Id { get; set; }
    }

    // ---------- Lecture ----------

    // Mes conversations, la plus récente d'abord, avec le dernier message et le nombre de non lus.
    // Mes propres messages ne comptent jamais comme « non lus ».
    public static List<ConversationResume> ObtenirConversations(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<ConversationResume>(@"
            SELECT c.id,
                   c.type,
                   CASE c.type
                     WHEN 'Direct'  THEN COALESCE(autre.nom, 'Conversation')
                     WHEN 'Systeme' THEN COALESCE(c.nom, 'Notifications')
                     ELSE COALESCE(c.nom, 'Canal')
                   END AS nom,
                   autre.id AS autre_utilisateur_id,
                   LEFT(dm.contenu, 140) AS dernier_message,
                   dm.cree_le AS dernier_message_le,
                   (SELECT COUNT(*) FROM message m
                     WHERE m.conversation_id = c.id
                       AND m.id > cm.dernier_lu_id
                       AND m.expediteur_id IS DISTINCT FROM @u) AS non_lus
            FROM conversation c
            JOIN conversation_membre cm ON cm.conversation_id = c.id AND cm.utilisateur_id = @u
            LEFT JOIN LATERAL (SELECT contenu, cree_le FROM message
                               WHERE conversation_id = c.id ORDER BY id DESC LIMIT 1) dm ON TRUE
            LEFT JOIN LATERAL (SELECT u2.id, u2.nom FROM conversation_membre m2
                               JOIN utilisateur u2 ON u2.id = m2.utilisateur_id
                               WHERE m2.conversation_id = c.id AND m2.utilisateur_id <> @u
                               LIMIT 1) autre ON c.type = 'Direct'
            ORDER BY COALESCE(dm.cree_le, c.cree_le) DESC, c.id",
            new { u = utilisateurId }).ToList();
    }

    // Du plus ancien au plus récent ; avantId = « les messages plus anciens que celui-là »
    public static List<Message> ObtenirMessages(int utilisateurId, int conversationId, long? avantId, int limite)
    {
        using var cx = DbConnectionFactory.Creer();
        var lignes = cx.Query<Message>(@"
            SELECT m.id, m.conversation_id, m.expediteur_id, m.contenu, m.type,
                   m.reference_type, m.reference_id, m.actions, m.cree_le
            FROM message m
            WHERE m.conversation_id = @c
              AND EXISTS (SELECT 1 FROM conversation_membre cm
                          WHERE cm.conversation_id = @c AND cm.utilisateur_id = @u)
              AND (@avant::bigint IS NULL OR m.id < @avant::bigint)
            ORDER BY m.id DESC
            LIMIT @limite",
            new { c = conversationId, u = utilisateurId, avant = avantId, limite }).ToList();

        lignes.Reverse();
        return lignes;
    }

    public static int CompterNonLus(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(@"
            SELECT COUNT(*) FROM message m
            JOIN conversation_membre cm ON cm.conversation_id = m.conversation_id AND cm.utilisateur_id = @u
            WHERE m.id > cm.dernier_lu_id AND m.expediteur_id IS DISTINCT FROM @u",
            new { u = utilisateurId });
    }

    public static bool EstMembre(int conversationId, int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<bool>(@"
            SELECT EXISTS (SELECT 1 FROM conversation_membre
                           WHERE conversation_id = @c AND utilisateur_id = @u)",
            new { c = conversationId, u = utilisateurId });
    }

    public static CibleUtilisateur? ObtenirCible(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<CibleUtilisateur>(
            "SELECT pressing_id, actif FROM utilisateur WHERE id = @id", new { id = utilisateurId });
    }

    // ---------- Écriture ----------

    // Retourne null si je ne suis pas membre de la conversation (ou si elle est réservée au système)
    public static long? Envoyer(int conversationId, int expediteurId, string contenu)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<long?>(@"
            INSERT INTO message (conversation_id, expediteur_id, contenu)
            SELECT @c, @u, @t
            WHERE EXISTS (SELECT 1 FROM conversation_membre cm
                          WHERE cm.conversation_id = @c AND cm.utilisateur_id = @u)
              AND EXISTS (SELECT 1 FROM conversation c WHERE c.id = @c AND c.type <> 'Systeme')
            RETURNING id",
            new { c = conversationId, u = expediteurId, t = contenu });
    }

    public static void MarquerLu(int conversationId, int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute(@"
            UPDATE conversation_membre cm
            SET dernier_lu_id = GREATEST(cm.dernier_lu_id,
                    COALESCE((SELECT MAX(m.id) FROM message m WHERE m.conversation_id = cm.conversation_id), 0))
            WHERE cm.conversation_id = @c AND cm.utilisateur_id = @u",
            new { c = conversationId, u = utilisateurId });
    }

    // Conversation privée entre a et b dans ce pressing : retrouvée si elle existe, créée sinon.
    // Le verrou évite deux conversations si les deux personnes s'écrivent en même temps.
    public static int ObtenirOuCreerDirect(int pressingId, int a, int b)
    {
        int petit = Math.Min(a, b), grand = Math.Max(a, b);

        using var cx = DbConnectionFactory.Creer();
        using var tx = cx.BeginTransaction();

        cx.Execute("SELECT pg_advisory_xact_lock(hashtext(@cle))",
            new { cle = $"direct:{petit}:{grand}" }, tx);

        int? existante = cx.QueryFirstOrDefault<int?>(@"
            SELECT c.id FROM conversation c
            WHERE c.type = 'Direct' AND c.pressing_id = @p
              AND EXISTS (SELECT 1 FROM conversation_membre WHERE conversation_id = c.id AND utilisateur_id = @a)
              AND EXISTS (SELECT 1 FROM conversation_membre WHERE conversation_id = c.id AND utilisateur_id = @b)
            ORDER BY c.id LIMIT 1",
            new { p = pressingId, a, b }, tx);

        if (existante != null)
        {
            tx.Commit();
            return existante.Value;
        }

        int id = cx.ExecuteScalar<int>(
            "INSERT INTO conversation (pressing_id, type) VALUES (@p, 'Direct') RETURNING id",
            new { p = pressingId }, tx);
        cx.Execute(
            "INSERT INTO conversation_membre (conversation_id, utilisateur_id) VALUES (@id, @a), (@id, @b)",
            new { id, a, b }, tx);

        tx.Commit();
        return id;
    }

    // Canal « Équipe » du pressing : créé à la première utilisation, puis chaque personne s'y rattache.
    // Une personne qui arrive plus tard ne reçoit pas tout l'historique en « non lus ».
    public static void AssurerCanalEquipe(int pressingId, int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();

        bool dejaMembre = cx.ExecuteScalar<bool>(@"
            SELECT EXISTS (SELECT 1 FROM conversation c
                           JOIN conversation_membre cm ON cm.conversation_id = c.id
                           WHERE c.type = 'Canal' AND c.nom = @nom AND c.pressing_id = @p
                             AND cm.utilisateur_id = @u)",
            new { nom = NomCanalEquipe, p = pressingId, u = utilisateurId });
        if (dejaMembre) return;

        using var tx = cx.BeginTransaction();
        cx.Execute("SELECT pg_advisory_xact_lock(hashtext(@cle))", new { cle = "equipe:" + pressingId }, tx);

        int? canal = cx.QueryFirstOrDefault<int?>(@"
            SELECT id FROM conversation
            WHERE type = 'Canal' AND nom = @nom AND pressing_id = @p
            ORDER BY id LIMIT 1",
            new { nom = NomCanalEquipe, p = pressingId }, tx);

        canal ??= cx.ExecuteScalar<int>(
            "INSERT INTO conversation (pressing_id, type, nom) VALUES (@p, 'Canal', @nom) RETURNING id",
            new { p = pressingId, nom = NomCanalEquipe }, tx);

        cx.Execute(@"
            INSERT INTO conversation_membre (conversation_id, utilisateur_id, dernier_lu_id)
            SELECT @c, @u, COALESCE((SELECT MAX(id) FROM message WHERE conversation_id = @c), 0)
            ON CONFLICT DO NOTHING",
            new { c = canal.Value, u = utilisateurId }, tx);

        tx.Commit();
    }

    // Message de l'application dans la conversation « Notifications » du destinataire (créée au besoin).
    // Connexion « système » : peut être appelé sans utilisateur connecté ou vers un autre pressing.
    public static void EnvoyerSysteme(int utilisateurId, string contenu, TypeMessage type,
        string? refType, string? refId, string? actionsJson)
    {
        using var cx = DbConnectionFactory.CreerSysteme();
        using var tx = cx.BeginTransaction();

        var cible = cx.QueryFirstOrDefault<CibleUtilisateur>(
            "SELECT pressing_id, actif FROM utilisateur WHERE id = @id", new { id = utilisateurId }, tx);
        if (cible == null || !cible.Actif) return;     // personne à prévenir

        cx.Execute("SELECT pg_advisory_xact_lock(hashtext(@cle))", new { cle = "systeme:" + utilisateurId }, tx);

        int? conversation = cx.QueryFirstOrDefault<int?>(@"
            SELECT c.id FROM conversation c
            JOIN conversation_membre cm ON cm.conversation_id = c.id
            WHERE c.type = 'Systeme' AND cm.utilisateur_id = @u
            ORDER BY c.id LIMIT 1",
            new { u = utilisateurId }, tx);

        if (conversation == null)
        {
            conversation = cx.ExecuteScalar<int>(
                "INSERT INTO conversation (pressing_id, type, nom) VALUES (@p, 'Systeme', 'Notifications') RETURNING id",
                new { p = cible.PressingId }, tx);
            cx.Execute(
                "INSERT INTO conversation_membre (conversation_id, utilisateur_id) VALUES (@c, @u)",
                new { c = conversation.Value, u = utilisateurId }, tx);
        }

        cx.Execute(@"
            INSERT INTO message (conversation_id, expediteur_id, contenu, type, reference_type, reference_id, actions)
            VALUES (@c, NULL, @contenu, @type, @refType, @refId, @actions)",
            new
            {
                c = conversation.Value,
                contenu,
                type = type.ToString(),
                refType,
                refId,
                actions = actionsJson
            }, tx);

        tx.Commit();
    }

    // ---------- Présence ----------

    public static void BattrePresence(int utilisateurId, string machine)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute(@"
            INSERT INTO presence (utilisateur_id, machine, vu_le) VALUES (@u, @m, NOW())
            ON CONFLICT (utilisateur_id) DO UPDATE SET machine = EXCLUDED.machine, vu_le = NOW()",
            new { u = utilisateurId, m = machine });
    }

    // En ligne = vu depuis moins de 45 secondes ; limité au pressing courant (tous en mode « Tous »)
    public static HashSet<int> ObtenirEnLigne(int? pressingId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<int>(@"
            SELECT p.utilisateur_id FROM presence p
            JOIN utilisateur u ON u.id = p.utilisateur_id
            WHERE p.vu_le > NOW() - INTERVAL '45 seconds'
              AND (@p::int IS NULL OR u.pressing_id = @p::int)",
            new { p = pressingId }).ToHashSet();
    }

    // ---------- Pour ChatListener (secours par interrogation) ----------

    public static long DernierIdMessage()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<long>("SELECT COALESCE(MAX(id), 0) FROM message");
    }

    public static List<Signal> ObtenirNouveaux(int utilisateurId, long depuisId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<Signal>(@"
            SELECT m.conversation_id, m.id FROM message m
            JOIN conversation_membre cm ON cm.conversation_id = m.conversation_id AND cm.utilisateur_id = @u
            WHERE m.id > @depuis
            ORDER BY m.id
            LIMIT 200",
            new { u = utilisateurId, depuis = depuisId }).ToList();
    }
}