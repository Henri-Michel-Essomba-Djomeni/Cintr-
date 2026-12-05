namespace Cintre.App.Models;

public class Message
{
    public long Id { get; set; }
    public int ConversationId { get; set; }
    public int? ExpediteurId { get; set; }   // vide = message du système
    public string Contenu { get; set; } = "";
    public TypeMessage Type { get; set; }
    public string? ReferenceType { get; set; }
    public string? ReferenceId { get; set; }
    public string? Actions { get; set; }     // JSON
    public DateTime CreeLe { get; set; }
}