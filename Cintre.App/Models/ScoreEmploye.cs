namespace Cintre.App.Models;

public class ScoreEmploye
{
    public double Presence { get; set; }       // sur 30
    public double Ponctualite { get; set; }    // sur 20
    public double Productivite { get; set; }   // sur 30
    public double Qualite { get; set; }        // sur 10
    public int PointsManuels { get; set; }     // -10 à +10
    public double Total { get; set; }          // sur 100
}
public class PrimeProposee
{
    public int PrimeId { get; set; }
    public int UtilisateurId { get; set; }
    public DateTime Periode { get; set; }
    public int Score { get; set; }
    public decimal Montant { get; set; }
}