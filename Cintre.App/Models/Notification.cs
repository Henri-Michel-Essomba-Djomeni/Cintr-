namespace Cintre.App.Models;

// Les trois moments où l'on prévient le client
public enum EvenementNotification { Depot, Pret, Retrait }

// Les deux canaux d'envoi
public enum CanalNotification { WhatsApp, Email }

// Envoye = email parti ; Ouvert = conversation WhatsApp ouverte (le caissier envoie lui-même) ; Echec = échec
public enum StatutNotification { Envoye, Echec, Ouvert }

// Une ligne du journal des envois
public class Notification
{
    public int Id { get; set; }
    public int PressingId { get; set; }
    public int CommandeId { get; set; }
    public EvenementNotification Evenement { get; set; }
    public CanalNotification Canal { get; set; }
    public StatutNotification Statut { get; set; }
    public string? Detail { get; set; }
    public DateTime DateEnvoi { get; set; }
    public int? UtilisateurId { get; set; }
}
