namespace Cintre.App.Models;

public class ResumePointage
{
    public TimeSpan Duree { get; set; }
    public TimeSpan Retard { get; set; }
    public TimeSpan HeuresSup { get; set; }
}
public class ResumePointageMois
{
    public int JoursPresents { get; set; }
    public int Retards { get; set; }
    public double TotalHeures { get; set; }
    public double TotalHeuresSup { get; set; }
}