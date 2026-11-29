namespace Cintre.App.Models;

// Configuration d'envoi d'email (section "Email" de appsettings.json)
public class ConfigEmail
{
    public string Serveur { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Utilisateur { get; set; } = "";
    public string MotDePasse { get; set; } = "";
    public string Expediteur { get; set; } = "";
    public string NomExpediteur { get; set; } = "Cintré";
    public bool ActiverSsl { get; set; } = true;
}