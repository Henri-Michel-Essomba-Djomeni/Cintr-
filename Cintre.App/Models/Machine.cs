namespace Cintre.App.Models;

public class Machine
{
    public int Id { get; set; }
    public string Nom { get; set; } = "";
    public string Adresse { get; set; } = "";
    public int? PressingId { get; set; }
    public string RoleActuel { get; set; } = "Client";   // Principale, Secours, Client
    public bool EligibleHote { get; set; }
    public int Priorite { get; set; } = 100;
    public DateTime? DerniereVue { get; set; }
    public string? Lsn { get; set; }
    public long? RetardOctets { get; set; }
    public DateTime? DernierBackup { get; set; }
    public string? VersionApp { get; set; }
    public DateTime? MaintenanceJusqua { get; set; }
    public bool EnLigne { get; set; }   // rempli par le repository (vue il y a moins de 20 s)
}