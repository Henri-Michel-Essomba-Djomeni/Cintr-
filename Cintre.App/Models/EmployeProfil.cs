namespace Cintre.App.Models;

public class EmployeProfil
{
    public int UtilisateurId { get; set; }
    public string Matricule { get; set; } = "";
    public string JetonBadge { get; set; } = "";
    public byte[]? Photo { get; set; }
    public string? Poste { get; set; }
    public DateTime? DateEmbauche { get; set; }
    public DateTime? BadgeGenereLe { get; set; }
}