namespace Cintre.App.Models;

public class EntreeAudit
{
    public long Id { get; set; }
    public int? PressingId { get; set; }
    public int? UtilisateurId { get; set; }
    public string? UtilisateurNom { get; set; }
    public string? Role { get; set; }
    public string Action { get; set; } = "";
    public string? Entite { get; set; }
    public string? EntiteId { get; set; }
    public string? Details { get; set; }
    public string? Machine { get; set; }
    public DateTime CreeLe { get; set; }
}
public class FiltreAudit
{
    public DateTime? Du { get; set; }
    public DateTime? Au { get; set; }
    public int? UtilisateurId { get; set; }
    public string? Action { get; set; }
    public string? Texte { get; set; }
}