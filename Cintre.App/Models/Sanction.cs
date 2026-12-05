namespace Cintre.App.Models;

public class Sanction
{
    public int Id { get; set; }
    public int PressingId { get; set; }
    public int UtilisateurId { get; set; }
    public string Motif { get; set; } = "";
    public decimal Montant { get; set; }
    public string Statut { get; set; } = "Proposee";
    public DateTime CreeLe { get; set; }
    public int? DecidePar { get; set; }
    public DateTime? DecideLe { get; set; }
    public string? Commentaire { get; set; }
}