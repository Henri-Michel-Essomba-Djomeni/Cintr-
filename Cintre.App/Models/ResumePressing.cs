namespace Cintre.App.Models;

// Une ligne du comparatif : les chiffres d'un pressing (SuperAdmin en mode Tous)
public class ResumePressing
{
    public int PressingId { get; set; }
    public string Code { get; set; } = "";
    public string Nom { get; set; } = "";
    public int NbDepots { get; set; }
    public int NbRetraits { get; set; }
    public decimal Recette { get; set; }
    public int NbEnRetard { get; set; }
    public decimal TotalImpayes { get; set; }
}
