namespace Cintre.App.Models;

public class EtatReplication
{
    public bool EnRecuperation { get; set; }
    public long? RetardOctets { get; set; }
    public int NombreSecours { get; set; }
    public string Detail { get; set; } = "";
}