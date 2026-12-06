using System.Windows.Media;

namespace Cintre.App.Models;

// Tout ce que le badge affiche. Le QR ne contient que CINTRE:B:<jeton> (voir BadgeService).
public class BadgeDonnees
{
    public int UtilisateurId { get; set; }
    public string Nom { get; set; } = "";
    public string RoleLibelle { get; set; } = "";
    public string Matricule { get; set; } = "";
    public string PressingNom { get; set; } = "";
    public string Telephone { get; set; } = "";
    public ImageSource? Photo { get; set; }
    public ImageSource? Logo { get; set; }      // vide : on dessine le cintre
    public ImageSource? Qr { get; set; }
}
