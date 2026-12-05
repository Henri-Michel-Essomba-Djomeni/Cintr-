using Cintre.App.Models;

namespace Cintre.App.Services;

public static class ChatListener
{
    public static event Action<int, long>? MessageRecu;   // (conversationId, messageId)

    public static void Demarrer() => throw new NotImplementedException();
    public static void Arreter() => throw new NotImplementedException();
}