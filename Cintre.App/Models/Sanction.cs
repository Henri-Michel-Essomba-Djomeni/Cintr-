namespace Cintre.App.Models;

// Propriétaire : Belvian (S2-36)
public class Sanction
{
    public int Id { get; set; }
    public int PressingId { get; set; }
    public int UtilisateurId { get; set; }
    public string Motif { get; set; } = "MotDePasseOublie3Fois";
    public decimal Montant { get; set; }
    public string Statut { get; set; } = "Proposee";
    public DateTime CreeeLe { get; set; }
    public int? DecideePar { get; set; }
    public DateTime? DecideeLe { get; set; }
    public string? Commentaire { get; set; }

    // Rempli par les requêtes qui joignent utilisateur, pour l'affichage dans les listes
    public string NomUtilisateur { get; set; } = "";

    public string StatutAffiche => Statut switch
    {
        "Validee" => "Validée",
        "Annulee" => "Annulée",
        _ => "À décider"
    };
}