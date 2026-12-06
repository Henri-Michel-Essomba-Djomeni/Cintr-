using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using Cintre.App.Helpers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cintre.App.Services;

/// Serveur HTTPS embarqué qui sert la page de scan QR aux téléphones mobiles.
/// Le téléphone filme le QR d'un ticket et le serveur déclenche TicketRecu
/// sur le thread d'interface pour que l'écran de caisse puisse réagir.
public static class ScanServeurService
{
    // Format attendu d'un numéro de ticket (ex : AB-20261130-0001)
    private static readonly Regex FormatTicket =
        new(@"^[A-Z0-9]{2,6}-[0-9]{8}-[0-9]{4}$", RegexOptions.Compiled);

    // Format d'un badge employé : préfixe + jeton de 32 caractères hexadécimaux
    private static readonly Regex FormatBadge =
        new(@"^CINTRE:B:[0-9A-Fa-f]{32}$", RegexOptions.Compiled);
    private static string? _dernierBadge;
    private static DateTime _dernierBadgeDate;

    // Anti-doublon : ticket + horodatage du dernier envoi accepté
    private static string? _dernierTicket;
    private static DateTime _dernierTicketDate;
    private static readonly TimeSpan DelaiDoublon = TimeSpan.FromSeconds(2);

    private static WebApplication? _app;

    /// Indique si le serveur est actuellement démarré.
    public static bool EstDemarre { get; private set; }

    /// Port HTTPS sur lequel le serveur écoute.
    public static int Port { get; } = 5443;

    /// Jeton de sécurité : empêche un appareil non jumelé d'envoyer des tickets.
    /// Régénéré à chaque démarrage de l'application.
    public static string Jeton { get; private set; } = GenererJeton();

    /// Déclenché sur le thread d'interface quand un ticket valide est reçu.
    public static event Action<string>? TicketRecu;

    /// Déclenché sur le thread d'interface quand un badge employé (CINTRE:B:<jeton>) est reçu.
    public static event Action<string>? BadgeRecu;

    /// Déclenché sur le thread d'interface quand un téléphone ouvre la page de scan.
    public static event Action? TelephoneConnecte;

    /// Démarre le serveur Kestrel. Retourne faux si le port est occupé.
    /// Ne lève jamais d'exception : un échec est signalé par un toast.
    public static bool Demarrer()
    {
        if (EstDemarre) return true;

        try
        {
            // Jeton frais à chaque démarrage
            Jeton = GenererJeton();

            var builder = WebApplication.CreateSlimBuilder();

            // Pas de logs console : c'est une application de bureau
            builder.Logging.ClearProviders();

            // À la fermeture, ne pas attendre les connexions ouvertes (un téléphone en garde une) : 2 s au maximum
            builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(2));

            // HTTPS avec le certificat auto-signé, sur toutes les interfaces réseau
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.ListenAnyIP(Port, listenOptions =>
                {
                    listenOptions.UseHttps(CertificatLocal.Obtenir());
                });
            });

            _app = builder.Build();
            EnregistrerRoutes(_app);

            // Démarrage asynchrone : le serveur tourne en arrière-plan
            _ = _app.StartAsync();

            EstDemarre = true;

            // Arrêt propre quand l'application WPF se ferme
            if (Application.Current != null)
                Application.Current.Exit += (_, _) => Arreter();

            return true;
        }
        catch (IOException)
        {
            // Port déjà occupé par un autre processus
            ToastService.Erreur($"Port {Port} déjà occupé — le scan mobile n'a pas pu démarrer.");
            return false;
        }
        catch (Exception ex)
        {
            ToastService.Erreur($"Scan mobile : {ex.Message}");
            return false;
        }
    }

    /// Arrête le serveur proprement.
    public static void Arreter()
    {
        if (!EstDemarre) return;

        try
        {
            // Arrêt court, hors du thread d'interface (sinon la fermeture peut rester bloquée et le terminal ne rend pas la main)
            var app = _app;
            if (app != null)
            {
                using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                Task.Run(async () =>
                {
                    await app.StopAsync(delai.Token);
                    await app.DisposeAsync();
                }).Wait(TimeSpan.FromSeconds(3));
            }
        }
        catch
        {
            // On fait au mieux à la fermeture
        }
        finally
        {
            _app = null;
            EstDemarre = false;
        }
    }

    /// URL à afficher en QR code pour que le téléphone se connecte.
    /// Retourne null si aucune adresse réseau n'est disponible.
    public static string? ObtenirUrlJumelage()
    {
        var adresses = ReseauHelper.ObtenirAdressesIp();
        if (adresses.Count == 0) return null;
        return $"https://{adresses[0]}:{Port}/scan?t={Jeton}";
    }

    // ---------- Routes ----------

    private static void EnregistrerRoutes(WebApplication app)
    {
        // Page de scan : servie depuis la ressource embarquée
        app.MapGet("/scan", (HttpContext ctx) =>
        {
            if (!JetonQueryValide(ctx))
                return Results.StatusCode(401);

            // Toujours la dernière version de la page (jamais de copie gardée par le navigateur)
            ctx.Response.Headers.CacheControl = "no-store";

            var flux = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("web.scan.html");

            if (flux == null)
                return Results.StatusCode(500);

            return Results.Stream(flux, "text/html; charset=utf-8");
        });

        // Bibliothèque jsQR embarquée
        app.MapGet("/jsqr.js", () =>
        {
            var flux = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("web.jsqr.js");

            if (flux == null)
                return Results.StatusCode(500);

            return Results.Stream(flux, "application/javascript; charset=utf-8");
        });

        // Le téléphone signale qu'il est connecté
        app.MapPost("/api/etat", async (HttpContext ctx) =>
        {
            var corps = await LireCorps(ctx);
            if (corps is not { } c1 || !JetonCorpsValide(c1))
                return Results.StatusCode(401);

            // Notifier l'interface WPF sur le thread principal
            Application.Current?.Dispatcher.BeginInvoke(() =>
                TelephoneConnecte?.Invoke());

            return Results.Ok();
        });

        // Réception d'un ticket scanné
        app.MapPost("/api/ticket", async (HttpContext ctx) =>
        {
            var corps = await LireCorps(ctx);
            if (corps is not { } c2 || !JetonCorpsValide(c2))
                return Results.StatusCode(401);

            if (!c2.TryGetProperty("ticket", out var ticketElement))
                return Results.BadRequest("ticket manquant");

            var ticket = ticketElement.GetString();
            if (string.IsNullOrWhiteSpace(ticket))
                return Results.BadRequest("ticket vide");

            // Nettoyage : espaces superflus et majuscules
            ticket = ticket.Trim().ToUpperInvariant();

            if (!FormatTicket.IsMatch(ticket))
                return Results.BadRequest("format de ticket invalide");

            // Anti-doublon : ignorer si même ticket reçu dans les 2 dernières secondes
            if (ticket == _dernierTicket &&
                DateTime.UtcNow - _dernierTicketDate < DelaiDoublon)
            {
                return Results.Ok();
            }

            _dernierTicket = ticket;
            _dernierTicketDate = DateTime.UtcNow;

            // Notifier l'interface WPF sur le thread principal
            Application.Current?.Dispatcher.BeginInvoke(() =>
                TicketRecu?.Invoke(ticket));

            return Results.Ok();
        });

        // Réception d'un badge employé scanné (corps : { "jeton": "...", "badge": "CINTRE:B:..." })
        app.MapPost("/api/badge", async (HttpContext ctx) =>
        {
            var corps = await LireCorps(ctx);
            if (corps is not { } c3 || !JetonCorpsValide(c3))
                return Results.StatusCode(401);

            if (!c3.TryGetProperty("badge", out var badgeElement))
                return Results.BadRequest("badge manquant");

            var badge = badgeElement.GetString()?.Trim();
            if (badge == null || !FormatBadge.IsMatch(badge))
                return Results.BadRequest("format de badge invalide");

            // Anti-doublon : même badge reçu dans les 2 dernières secondes
            if (badge == _dernierBadge && DateTime.UtcNow - _dernierBadgeDate < DelaiDoublon)
                return Results.Ok();

            _dernierBadge = badge;
            _dernierBadgeDate = DateTime.UtcNow;

            Application.Current?.Dispatcher.BeginInvoke(() =>
                BadgeRecu?.Invoke(badge));

            return Results.Ok();
        });
    }

    // ---------- Utilitaires ----------

    /// Vérifie le jeton passé en query string (?t=...).
    private static bool JetonQueryValide(HttpContext ctx)
    {
        var t = ctx.Request.Query["t"].ToString();
        return ComparerJeton(t);
    }

    /// Vérifie le jeton dans le corps JSON ({ "jeton": "..." }).
    private static bool JetonCorpsValide(JsonElement corps)
    {
        if (!corps.TryGetProperty("jeton", out var jetonElement))
            return false;

        var j = jetonElement.GetString();
        return j != null && ComparerJeton(j);
    }

    /// Comparaison en temps constant pour éviter les attaques par mesure de temps.
    private static bool ComparerJeton(string candidate)
    {
        var attendu = Encoding.UTF8.GetBytes(Jeton);
        var recu = Encoding.UTF8.GetBytes(candidate);
        return CryptographicOperations.FixedTimeEquals(attendu, recu);
    }

    /// Lit et désérialise le corps JSON de la requête.
    private static async Task<JsonElement?> LireCorps(HttpContext ctx)
    {
        try
        {
            using var doc = await JsonDocument.ParseAsync(ctx.Request.Body);
            return doc.RootElement.Clone();
        }
        catch
        {
            return null;
        }
    }

    /// Génère un jeton hexadécimal aléatoire de 16 octets (32 caractères).
    private static string GenererJeton()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    }
}
