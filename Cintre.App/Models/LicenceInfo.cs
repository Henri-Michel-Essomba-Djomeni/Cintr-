namespace Cintre.App.Models;

public class LicenceInfo
{
    public string LicenceId { get; set; } = "";
    public string Groupe { get; set; } = "";
    public string InstallationId { get; set; } = "";
    public string Plan { get; set; } = "";
    public DateTime EmisLe { get; set; }
    public DateTime ExpireLe { get; set; }
    public int MaxPressings { get; set; }
    public int MaxMachines { get; set; }
    public string[] Options { get; set; } = Array.Empty<string>();
}