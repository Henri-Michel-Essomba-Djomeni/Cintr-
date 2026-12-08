namespace Cintre.App.Models;

public class Conversation
{
    public int Id { get; set; }
    public int? PressingId { get; set; }
    public TypeConversation Type { get; set; }
    public string? Nom { get; set; }
    public DateTime CreeLe { get; set; }
}
public class ConversationResume
{
    public int Id { get; set; }
    public TypeConversation Type { get; set; }
    public string Nom { get; set; } = "";
    public string? DernierMessage { get; set; }
    public DateTime? DernierMessageLe { get; set; }
    public int NonLus { get; set; }
    public int? AutreUtilisateurId { get; set; }   // conversation Direct : l'autre personne
}