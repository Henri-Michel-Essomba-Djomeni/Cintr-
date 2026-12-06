namespace Cintre.App.Models;

// Une ligne de la liste des employés (écran Employés) : le compte + son matricule s'il existe déjà
public class EmployeLigne
{
    public int Id { get; set; }
    public string Nom { get; set; } = "";
    public string Role { get; set; } = "";          // Admin, Caissier, Operateur
    public int? PressingId { get; set; }
    public string? PressingNom { get; set; }
    public string? PressingTelephone { get; set; }
    public string? Matricule { get; set; }          // vide tant que le profil n'est pas créé
    public bool APhoto { get; set; }
    public bool Actif { get; set; } = true;

    public string RoleLibelle => Role switch
    {
        "Admin" => "Administrateur",
        "Operateur" => "Opérateur",
        _ => Role
    };
}
