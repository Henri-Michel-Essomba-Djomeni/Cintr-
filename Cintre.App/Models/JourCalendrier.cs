namespace Cintre.App.Models;

// Une case du calendrier mensuel d'un employé
public class JourCalendrier
{
    public string Numero { get; set; } = "";     // vide pour les cases avant le 1er du mois
    public string Etat { get; set; } = "Vide";    // Vide, Present, Retard, Absent, Neutre
    public string Infobulle { get; set; } = "";
}
