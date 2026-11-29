namespace Cintre.App.Models;

// Utilisateur de la liste, avec le nom de son pressing (affiché en mode « Tous »)
public class UtilisateurAffiche : Utilisateur
{
	public string? PressingNom { get; set; }
}