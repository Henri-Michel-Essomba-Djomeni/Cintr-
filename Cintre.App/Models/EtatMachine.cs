namespace Cintre.App.Models;

public class EtatMachine
{
    public string Machine { get; set; } = "";
    public string Role { get; set; } = "";
    public bool EstPrincipale { get; set; }
    public bool PgVivant { get; set; }
    public bool VoitHote { get; set; }
    public string? Lsn { get; set; }
    public long? RetardOctets { get; set; }
    public int Epoch { get; set; }
    public bool Maintenance { get; set; }
}