namespace Cintre.App.Models;

public class ClusterEtat
{
    public int Version { get; set; } = 1;
    public int Epoch { get; set; }
    public string Principale { get; set; } = "";
    public string Jeton { get; set; } = "";
    public List<ClusterMachine> Machines { get; set; } = new();
}
public class ClusterMachine
{
    public string Nom { get; set; } = "";
    public string Adresse { get; set; } = "";
    public bool Eligible { get; set; }
    public int Priorite { get; set; } = 100;
}