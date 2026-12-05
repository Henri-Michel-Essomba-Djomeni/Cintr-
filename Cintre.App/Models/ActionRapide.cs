namespace Cintre.App.Models;

public class ActionRapide
{
    public string Libelle { get; set; } = "";
    public string Code { get; set; } = "";   // BASCULE_CONFIRMER, BASCULE_REFUSER, RECUPERATION_OUVRIR
    public string Charge { get; set; } = "";
}