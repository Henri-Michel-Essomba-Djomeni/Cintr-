using System.IO;
using System.Text.Json;

namespace Cintre.App.Services;

// Propriétaire : Raïssa (S2-44)
// Meilleur score du mini-jeu « Cintré Runner », gardé dans %AppData%\Cintre\jeu.json
public static class JeuService
{
    private class Donnees
    {
        public int MeilleurScore { get; set; }
    }

    private static string Dossier => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cintre");

    private static string Chemin => Path.Combine(Dossier, "jeu.json");

    // Ouvre l'onglet Jeu (bandeau de connexion et raccourci Ctrl+Maj+J)
    public static void Ouvrir()
    {
        var application = System.Windows.Application.Current;
        if (application == null) return;
        application.Dispatcher.Invoke(() => NavigationService.Naviguer("Jeu"));
    }

    public static int ObtenirMeilleurScore()
    {
        try
        {
            if (!File.Exists(Chemin)) return 0;
            var donnees = JsonSerializer.Deserialize<Donnees>(File.ReadAllText(Chemin));
            return Math.Max(0, donnees?.MeilleurScore ?? 0);
        }
        catch (Exception)
        {
            return 0;   // fichier absent ou abîmé : on repart de zéro, sans gêner l'application
        }
    }

    // N'écrit que si le score bat le meilleur
    public static void EnregistrerScore(int score)
    {
        try
        {
            if (score <= ObtenirMeilleurScore()) return;
            Directory.CreateDirectory(Dossier);
            File.WriteAllText(Chemin, JsonSerializer.Serialize(new Donnees { MeilleurScore = score }));
        }
        catch (Exception)
        {
            // Disque protégé ou plein : le jeu continue, le score ne sera simplement pas gardé
        }
    }
}
