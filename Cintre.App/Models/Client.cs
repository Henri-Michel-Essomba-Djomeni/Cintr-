namespace Cintre.App.Models;

public class Client
{
    public int Id { get; set; }
    public string Nom { get; set; } = "";
    public string Telephone { get; set; } = "";
    public string? Email { get; set; }
    public string? Adresse { get; set; }
    public int PointsFidelite { get; set; }
    public DateTime CreeLe { get; set; }

    // Pressing du client (rempli par la base). Jamais écrit par l'application.
    public int PressingId { get; set; }

    // Nom du pressing, rempli par les requêtes avec jointure (utile en mode Tous)
    public string? PressingNom { get; set; }
}
