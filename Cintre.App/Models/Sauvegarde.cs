namespace Cintre.App.Models;

public class Sauvegarde
{
    public int Id { get; set; }
    public string Fichier { get; set; } = "";
    public long? TailleOctets { get; set; }
    public string Type { get; set; } = "Manuelle";   // Auto, Manuelle
    public DateTime CreeLe { get; set; }
    public int? CreePar { get; set; }
    public string? Machine { get; set; }
    public string? CopiesVers { get; set; }
    public string Statut { get; set; } = "Ok";       // Ok, Echec
    public string? Detail { get; set; }
}