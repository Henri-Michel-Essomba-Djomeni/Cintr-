namespace Cintre.App.Models;

// Règles de calcul du pointage (réglables par le SuperAdmin, enregistrées dans les paramètres du pressing)
public class ReglagesPointage
{
    public TimeSpan HeureDebut { get; set; } = new(8, 0, 0);   // heure d'arrivée attendue
    public int ToleranceMinutes { get; set; } = 10;             // retard toléré après l'heure de début
    public double HeuresParJour { get; set; } = 8;              // au-delà : heures supplémentaires
}
