using System.IO;

namespace Cintre.App.Services;

// Écrit les erreurs inattendues dans %AppData%\Cintre\erreur.log (pour les retrouver après un plantage)
public static class Journal
{
    public static string Chemin => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cintre", "erreur.log");

    public static void Ecrire(string contexte, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Chemin)!);
            File.AppendAllText(Chemin, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {contexte}\n{ex}\n\n");
        }
        catch { /* ne jamais planter à cause du journal */ }
    }
}
