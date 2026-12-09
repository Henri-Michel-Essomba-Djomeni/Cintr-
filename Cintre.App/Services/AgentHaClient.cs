using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Cintre.App.Models;

namespace Cintre.App.Services;

public static class AgentHaClient
{
    private const string EnteteJeton = "X-Cintre-Jeton";
    private const int PortAgent = 5444;

    private static readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly JsonSerializerOptions OptionsJson = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    // Demande l'état d'une machine, délai maximal de 2 secondes
    public static async Task<EtatMachine?> ObtenirEtatAsync(string adresse)
    {
        try
        {
            using var requete = new HttpRequestMessage(HttpMethod.Get, ConstruireUrl(adresse, "etat"));
            if (!AjouterJeton(requete)) return null;

            using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var reponse = await _http.SendAsync(requete, delai.Token);
            if (!reponse.IsSuccessStatusCode) return null;

            string json = await reponse.Content.ReadAsStringAsync(delai.Token);
            return JsonSerializer.Deserialize<EtatMachine>(json, OptionsJson);
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA client : état injoignable", ex);
            return null;
        }
    }

    // Annonce à une machine quelle adresse est la nouvelle principale, et pour quel epoch
    public static async Task<bool> NotifierNouveauPrincipalAsync(string adresse, string nouvellePrincipale, int epoch)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(nouvellePrincipale)) return false;

            string corps = JsonSerializer.Serialize(new { adresse = nouvellePrincipale.Trim(), epoch }, OptionsJson);
            using var requete = new HttpRequestMessage(HttpMethod.Post, ConstruireUrl(adresse, "nouveau-principal"))
            {
                Content = new StringContent(corps, Encoding.UTF8, "application/json")
            };
            if (!AjouterJeton(requete)) return false;

            using var reponse = await _http.SendAsync(requete);
            return reponse.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA client : annonce du nouveau principal", ex);
            return false;
        }
    }

    // Envoie une sauvegarde chiffrée en flux, sans la charger entièrement en mémoire
    public static async Task<bool> EnvoyerSauvegardeAsync(string adresse, string cheminFichier)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(cheminFichier)) return false;

            string nom = Path.GetFileName(cheminFichier.Trim());
            if (nom.Length == 0) return false;

            string url = ConstruireUrl(adresse, "sauvegarde", "nom=" + Uri.EscapeDataString(nom));
            await using var flux = new FileStream(
                cheminFichier, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            using var contenu = new StreamContent(flux, 81920);
            using var requete = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenu };
            if (!AjouterJeton(requete)) return false;

            using var reponse = await _http.SendAsync(requete, HttpCompletionOption.ResponseHeadersRead);
            return reponse.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA client : envoi de sauvegarde", ex);
            return false;
        }
    }

    // ---------- Outils ----------

    private static bool AjouterJeton(HttpRequestMessage requete)
    {
        try
        {
            string jeton = ClusterConfig.Charger().Jeton ?? "";
            requete.Headers.TryAddWithoutValidation(EnteteJeton, jeton);
            return true;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA client : lecture du jeton", ex);
            return false;
        }
    }

    private static string ConstruireUrl(string adresse, string chemin, string? requete = null)
    {
        if (string.IsNullOrWhiteSpace(adresse))
            throw new ArgumentException("Adresse de machine vide.", nameof(adresse));

        string a = adresse.Trim();
        if (!a.Contains("://", StringComparison.Ordinal)) a = "http://" + a;

        if (!Uri.TryCreate(a, UriKind.Absolute, out var uri))
            throw new ArgumentException("Adresse de machine invalide.", nameof(adresse));

        var construction = new UriBuilder(uri);
        if (uri.IsDefaultPort) construction.Port = PortAgent;
        construction.Path = chemin.TrimStart('/');
        construction.Query = requete ?? "";
        return construction.Uri.ToString();
    }
}