using Cintre.App.Models;

namespace Cintre.App.Services;

public static class ChatService
{
    public static List<ConversationResume> ObtenirConversations() => throw new NotImplementedException();
    public static List<Message> ObtenirMessages(int conversationId, long? avantId, int limite = 50) => throw new NotImplementedException();
    public static long Envoyer(int conversationId, string texte) => throw new NotImplementedException();
    public static int ObtenirOuCreerDirect(int utilisateurId) => throw new NotImplementedException();
    public static void EnvoyerSysteme(IEnumerable<int> destinataires, string contenu, TypeMessage type,
        string? refType = null, string? refId = null, IEnumerable<ActionRapide>? actions = null) => throw new NotImplementedException();
    public static void MarquerLu(int conversationId) => throw new NotImplementedException();
    public static int CompterNonLus() => throw new NotImplementedException();
}