using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Forme du fichier appsettings.json : { "Database": { ... }, "Email": { ... } }
internal sealed class RacineConfig
{
    public ConfigBase Database { get; set; } = new();
}

// Lit et écrit appsettings.json, placé à côté de l'exécutable (jamais commité, voir .gitignore)
public static class ConfigService
{
    private static readonly string _chemin = Path.Combine(AppContext.BaseDirectory, "appsettings.json");

    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonDocumentOptions _optionsLecture = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    // ---------- Section Database ----------

    public static ConfigBase Obtenir()
    {
        // Pas de fichier : on retourne les valeurs par défaut (base locale)
        if (!File.Exists(_chemin))
            return new ConfigBase();

        try
        {
            var racine = JsonSerializer.Deserialize<RacineConfig>(File.ReadAllText(_chemin), _options);
            return racine?.Database ?? new ConfigBase();
        }
        catch (JsonException)
        {
            // Fichier abîmé : mieux vaut repartir sur les valeurs par défaut que planter au démarrage
            return new ConfigBase();
        }
    }

    // Remplace seulement la section Database : les autres sections (Email...) sont conservées
    public static void Enregistrer(ConfigBase c)
    {
        var racine = LireRacine();
        racine["Database"] = JsonSerializer.SerializeToNode(c, _options);
        File.WriteAllText(_chemin, racine.ToJsonString(_options));
        // Une installation à un seul serveur garde sa carte du cluster à jour
        try { ClusterConfig.SynchroniserAvecConfig(c.Host); }
        catch (Exception) { /* la carte ne doit jamais empêcher d'enregistrer la configuration */ }
    }

    // ---------- Section Email ----------

    public static ConfigEmail ObtenirEmail()
    {
        var c = new ConfigEmail();
        try
        {
            if (LireRacine()["Email"] is not JsonObject s) return c;

            var serveur = Texte(s, "Serveur");
            c.Serveur = serveur != "" ? serveur : Texte(s, "Host");   // « Host » : ancien nom, encore lu
            c.Utilisateur = Texte(s, "Utilisateur");
            c.MotDePasse = Texte(s, "MotDePasse");
            c.Expediteur = Texte(s, "Expediteur");
            if (c.Expediteur == "") c.Expediteur = c.Utilisateur;

            var nom = Texte(s, "NomExpediteur");
            if (nom != "") c.NomExpediteur = nom;

            if (int.TryParse(Texte(s, "Port"), out var port)) c.Port = port;
            if (bool.TryParse(Texte(s, "ActiverSsl"), out var ssl)) c.ActiverSsl = ssl;
        }
        catch (Exception)
        {
            // fichier illisible : configuration vide, l'envoi sera simplement « non configuré »
        }
        return c;
    }

    public static void EnregistrerEmail(ConfigEmail c)
    {
        var racine = LireRacine();
        racine["Email"] = new JsonObject
        {
            ["Serveur"] = c.Serveur.Trim(),
            ["Port"] = c.Port,
            ["Utilisateur"] = c.Utilisateur.Trim(),
            ["MotDePasse"] = c.MotDePasse,
            ["Expediteur"] = c.Expediteur.Trim(),
            ["NomExpediteur"] = c.NomExpediteur.Trim(),
            ["ActiverSsl"] = c.ActiverSsl
        };
        File.WriteAllText(_chemin, racine.ToJsonString(_options));
    }

    // ---------- Outils ----------

    // Lit tout le fichier comme un arbre JSON ; un fichier absent ou abîmé donne un arbre vide
    private static JsonObject LireRacine()
    {
        try
        {
            if (!File.Exists(_chemin)) return new JsonObject();
            return JsonNode.Parse(File.ReadAllText(_chemin), documentOptions: _optionsLecture) as JsonObject
                   ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    private static string Texte(JsonObject s, string nom) => s[nom]?.ToString() ?? "";
}