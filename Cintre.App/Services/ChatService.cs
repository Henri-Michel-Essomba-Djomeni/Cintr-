using System.Text.Json;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Essomba (S2-07)
public static class ChatService
{
    private const int LongueurMax = 2000;     // limite de la base (CHECK sur message.contenu)

    private static readonly object _verrou = new();
    private static readonly HashSet<string> _equipeRattachee = new();   // « utilisateur:pressing » déjà rattachés

    private static int UtilisateurId
        => Session.UtilisateurCourant?.Id ?? throw new InvalidOperationException("Aucun utilisateur connecté.");

    // Mes conversations avec le dernier message et le nombre de non lus
    public static List<ConversationResume> ObtenirConversations()
    {
        int moi = UtilisateurId;
        AssurerCanalEquipe(moi);
        return ChatRepository.ObtenirConversations(moi);
    }

    // Du plus ancien au plus récent ; avantId = « plus anciens que ce message » (pagination vers le haut)
    public static List<Message> ObtenirMessages(int conversationId, long? avantId, int limite = 50)
    {
        limite = Math.Clamp(limite, 1, 200);
        return ChatRepository.ObtenirMessages(UtilisateurId, conversationId, avantId, limite);
    }

    public static long Envoyer(int conversationId, string texte)
    {
        texte = (texte ?? "").Trim();
        if (texte.Length == 0)
            throw new ArgumentException("Le message est vide.");
        if (texte.Length > LongueurMax)
            throw new ArgumentException($"Le message dépasse {LongueurMax} caractères.");

        long? id = ChatRepository.Envoyer(conversationId, UtilisateurId, texte);
        if (id == null)
            throw new UnauthorizedAccessException("Tu ne peux pas écrire dans cette conversation.");
        return id.Value;
    }

    // Conversation privée avec une personne du même pressing
    public static int ObtenirOuCreerDirect(int utilisateurId)
    {
        int moi = UtilisateurId;
        if (utilisateurId == moi)
            throw new ArgumentException("Tu ne peux pas t'écrire à toi-même.");

        int pressing = Session.PressingCourantId
            ?? throw new InvalidOperationException("Choisis d'abord un pressing pour discuter.");

        var cible = ChatRepository.ObtenirCible(utilisateurId);
        if (cible == null || !cible.Actif || cible.PressingId != pressing)
            throw new InvalidOperationException("Cette personne n'est pas dans le même pressing.");

        return ChatRepository.ObtenirOuCreerDirect(pressing, moi, utilisateurId);
    }

    // Message de l'application (expéditeur vide) dans la conversation « Notifications » de chaque destinataire.
    // Un échec pour un destinataire est écrit dans le journal et ne bloque ni les autres, ni l'appelant.
    public static void EnvoyerSysteme(IEnumerable<int> destinataires, string contenu, TypeMessage type,
        string? refType = null, string? refId = null, IEnumerable<ActionRapide>? actions = null)
    {
        if (string.IsNullOrWhiteSpace(contenu)) return;

        contenu = contenu.Trim();
        if (contenu.Length > LongueurMax)
            contenu = contenu[..(LongueurMax - 3)] + "...";

        var liste = actions?.ToList();
        string? actionsJson = liste is { Count: > 0 } ? JsonSerializer.Serialize(liste) : null;

        foreach (int id in destinataires.Distinct())
        {
            try
            {
                ChatRepository.EnvoyerSysteme(id, contenu, type, refType, refId, actionsJson);
            }
            catch (Exception ex)
            {
                Journal.Ecrire($"Message système pour l'utilisateur {id}", ex);
            }
        }
    }

    public static void MarquerLu(int conversationId)
        => ChatRepository.MarquerLu(conversationId, UtilisateurId);

    // Pour le badge de la bulle
    public static int CompterNonLus()
    {
        int moi = UtilisateurId;
        AssurerCanalEquipe(moi);
        return ChatRepository.CompterNonLus(moi);
    }

    // Canal « Équipe » : créé et rejoint à la première utilisation (une seule vérification par session)
    private static void AssurerCanalEquipe(int utilisateurId)
    {
        int? pressing = Session.PressingCourantId;
        if (pressing == null) return;           // SuperAdmin en mode « Tous » : pas de canal d'équipe

        string cle = $"{utilisateurId}:{pressing}";
        lock (_verrou)
        {
            if (_equipeRattachee.Contains(cle)) return;
        }

        ChatRepository.AssurerCanalEquipe(pressing.Value, utilisateurId);

        lock (_verrou)
        {
            _equipeRattachee.Add(cle);
        }
    }
}