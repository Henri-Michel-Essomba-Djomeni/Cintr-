namespace Cintre.App.Models;

public class RappelCommande
{
    public int CommandeId { get; set; }
    public string Ticket { get; set; } = "";
    public string ClientNom { get; set; } = "";
    public string? ClientTelephone { get; set; }
    public DateTime PretDepuis { get; set; }
    public int JoursAttente { get; set; }
    public decimal Reste { get; set; }
}