using System.IO;
using System.Text;
using System.Text.Json;

namespace Cintre.LicenceStudio;

public static class GenerateurLicence
{
    public static readonly string[] Plans = { "ESSAI_7J", "ESSAI_30J", "ANNUELLE", "PERMANENTE" };
    public static readonly string[] OptionsPossibles = { "RENOMMER_APP", "MARQUE_BLANCHE" };

    // Retourne le contenu du fichier .cintre-licence (annexe B) : { "payload": "<json>", "signature": "<base64>" }
    public static string Creer(string groupe, string plan, DateTime expireLe, int maxPressings, int maxMachines,
        string[] options, string installationId)
    {
        if (string.IsNullOrWhiteSpace(groupe))
            throw new ArgumentException("Le nom du groupe est obligatoire.");
        if (!Plans.Contains(plan))
            throw new ArgumentException("Plan inconnu : " + plan);
        installationId = (installationId ?? "").Trim();
        if (installationId.Length == 0)
            throw new ArgumentException("L'identifiant d'installation est obligatoire.");
        if (maxPressings < 1 || maxMachines < 1)
            throw new ArgumentException("Pressings max et Machines max doivent être au moins 1.");
        foreach (var o in options)
            if (!OptionsPossibles.Contains(o)) throw new ArgumentException("Option inconnue : " + o);

        DateTime emis = DateTime.UtcNow.Date;

        // Les noms de propriétés sont ceux de l'annexe B (camelCase)
        var charge = new
        {
            licenceId = ProchainNumero(emis.Year),
            groupe = groupe.Trim(),
            installationId,
            plan,
            emisLe = emis.ToString("yyyy-MM-dd"),
            expireLe = expireLe.Date.ToString("yyyy-MM-dd"),
            maxPressings,
            maxMachines,
            options
        };

        // Le payload est une CHAÎNE : la signature porte sur ses octets UTF-8 exacts
        string payload = JsonSerializer.Serialize(charge);
        string signature = CleurService.Signer(Encoding.UTF8.GetBytes(payload));

        return JsonSerializer.Serialize(new { payload, signature }, new JsonSerializerOptions { WriteIndented = true });
    }

    // L-2026-0001, L-2026-0002... (compteur par année, gardé à côté de la clé)
    private static string ProchainNumero(int annee)
    {
        Directory.CreateDirectory(CleurService.DossierDonnees);
        string chemin = Path.Combine(CleurService.DossierDonnees, $"compteur-{annee}.txt");
        int n = File.Exists(chemin) && int.TryParse(File.ReadAllText(chemin).Trim(), out var v) ? v : 0;
        n++;
        File.WriteAllText(chemin, n.ToString());
        return $"L-{annee}-{n:0000}";
    }
}