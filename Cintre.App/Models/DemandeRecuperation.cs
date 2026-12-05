namespace Cintre.App.Models;

public class DemandeRecuperation
{
    public int Id { get; set; }
    public int? PressingId { get; set; }
    public int UtilisateurId { get; set; }
    public DateTime DemandeeLe { get; set; }
    public string Statut { get; set; } = "Ouverte";
    public string? CodeHash { get; set; }
    public DateTime? CodeGenereLe { get; set; }
    public DateTime? CodeExpireLe { get; set; }
    public int? GenerePar { get; set; }
    public bool IdentiteVerifiee { get; set; }
    public int Essais { get; set; }
    public DateTime? UtiliseeLe { get; set; }
    public string? UtilisateurNom { get; set; }        // pour l'affichage
    public string? UtilisateurTelephone { get; set; }  // pour l'affichage
}