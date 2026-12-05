namespace Cintre.App.Models;

public class CommandePalette
{
    public string Libelle { get; set; } = "";
    public string[] MotsCles { get; set; } = Array.Empty<string>();
    public string Icone { get; set; } = "";
    public Action Action { get; set; } = () => { };
    public Func<bool>? Visible { get; set; }
}