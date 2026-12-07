namespace Cintre.App.Models;

// Une ligne de la table pointage : une arrivée et, une fois parti, un départ
public class PointageLigne
{
    public long Id { get; set; }
    public int UtilisateurId { get; set; }
    public DateTime Arrivee { get; set; }
    public DateTime? Depart { get; set; }
    public string Mode { get; set; } = "Manuel";   // Badge ou Manuel
}
