using System.IO;
using System.Diagnostics;

namespace Cintre.App.Helpers;

public static class OutilsPostgres
{
    // Cherche pg_dump.exe, pg_restore.exe, psql.exe... dans C:\Program Files\PostgreSQL\<version>\bin
    // (version la plus récente d'abord). Retourne null si introuvable.
    public static string? TrouverExecutable(string nom)
    {
        string fichier = nom.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? nom : nom + ".exe";
        string racine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
        if (!Directory.Exists(racine)) return null;

        var dossiers = Directory.GetDirectories(racine)
            .OrderByDescending(d => int.TryParse(Path.GetFileName(d), out int v) ? v : 0);

        foreach (var dossier in dossiers)
        {
            string chemin = Path.Combine(dossier, "bin", fichier);
            if (File.Exists(chemin)) return chemin;
        }
        return null;
    }

    // Lance le programme sans fenêtre. Le mot de passe passe par PGPASSWORD (jamais dans les arguments).
    public static async Task<(int code, string sortie, string erreur)> ExecuterAsync(
        string exe, string arguments, string? motDePasse, CancellationToken ct)
    {
        var info = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (!string.IsNullOrEmpty(motDePasse))
            info.Environment["PGPASSWORD"] = motDePasse;

        using var processus = new Process { StartInfo = info };
        processus.Start();

        // On lit les deux flux en parallèle, sinon un flux plein peut bloquer le programme
        var sortieTache = processus.StandardOutput.ReadToEndAsync(ct);
        var erreurTache = processus.StandardError.ReadToEndAsync(ct);

        try
        {
            await processus.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { processus.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }

        return (processus.ExitCode, await sortieTache, await erreurTache);
    }
}