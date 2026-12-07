using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Essomba (S2-02). Règles : section 8.1 du cahier des charges.
// Toutes les dates se comparent à l'heure du serveur de base, jamais à l'horloge du PC.
public static class LicenceService
{
    private const int DureeEssaiJours = 7;
    public const int JoursGrace = 3;

    // Limites affichées pendant l'essai gratuit (aucune licence) : à ajuster si le groupe décide autre chose
    private const int EssaiMaxPressings = 3;
    private const int EssaiMaxMachines = 3;

    private static readonly string[] PlansValides = { "ESSAI_7J", "ESSAI_30J", "ANNUELLE", "PERMANENTE" };
    private static readonly JsonSerializerOptions OptionsJson = new() { PropertyNameCaseInsensitive = true };

    // Contenu signé d'une licence (le « payload » de l'annexe B)
    private sealed class PayloadLicence
    {
        public string? LicenceId { get; set; }
        public string? Groupe { get; set; }
        public string? InstallationId { get; set; }
        public string? Plan { get; set; }
        public string? EmisLe { get; set; }
        public string? ExpireLe { get; set; }
        public int MaxPressings { get; set; }
        public int MaxMachines { get; set; }
        public string[]? Options { get; set; }
    }

    // Résultat du dernier calcul, gardé 30 secondes pour ne pas interroger la base à chaque appel
    private sealed record Instantane(EtatLicence Etat, LicenceInfo Info, int Jours, DateTime CalculeLeUtc);

    private static readonly object _verrou = new();
    private static readonly TimeSpan DureeCache = TimeSpan.FromSeconds(30);
    private static Instantane? _cache;

    // Déclenché après l'installation d'une licence : le bandeau se met à jour tout seul
    public static event Action? LicenceChangee;

    // ---------- API publique ----------

    public static EtatLicence ObtenirEtat() => Calculer().Etat;

    public static LicenceInfo ObtenirInfo() => Calculer().Info;

    // Jours avant l'expiration (négatif pendant la période de grâce)
    public static int JoursRestants() => Calculer().Jours;

    // Identifiant à copier dans LicenceStudio pour fabriquer la licence de cette installation
    public static string ObtenirInstallationId() => LicenceRepository.ObtenirContexte().InstallationId ?? "";

    // Une option (RENOMMER_APP, MARQUE_BLANCHE) ne compte que si la licence est utilisable
    public static bool OptionActive(string option)
    {
        var i = Calculer();
        return i.Etat is EtatLicence.Valide or EtatLicence.Grace
               && i.Info.Options.Contains(option, StringComparer.OrdinalIgnoreCase);
    }

    // ECDSA P-256 / SHA-256, signature au format DER (celui que produit LicenceStudio, S2-03).
    // On vérifie les octets UTF-8 exacts du payload : ne jamais le re-sérialiser avant.
    public static bool Verifier(string payloadJson, string signatureBase64)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(CleLicence.ClePubliqueBase64)) return false;

            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(CleLicence.ClePubliqueBase64), out _);
            return ecdsa.VerifyData(
                Encoding.UTF8.GetBytes(payloadJson),
                Convert.FromBase64String(signatureBase64),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);
        }
        catch
        {
            return false;   // clé absente, Base64 faux, signature mal formée : la licence est refusée
        }
    }

    // contenuFichier = le texte du fichier .cintre-licence : { "payload": "...", "signature": "..." }
    public static (bool ok, string message) Installer(string contenuFichier)
    {
        const string Refus = "Cette licence n'est pas valide pour cette installation.";
        try
        {
            if (string.IsNullOrWhiteSpace(contenuFichier))
                return (false, "Le fichier de licence est vide.");

            string payload, signature;
            try
            {
                using var doc = JsonDocument.Parse(contenuFichier.Trim().TrimStart('\uFEFF'));
                payload = doc.RootElement.GetProperty("payload").GetString() ?? "";
                signature = doc.RootElement.GetProperty("signature").GetString() ?? "";
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return (false, "Ce fichier n'est pas une licence Cintré.");
            }

            // 1. La signature prouve que la licence vient de nous et n'a pas été modifiée
            if (!Verifier(payload, signature)) return (false, Refus);

            var info = LireInfo(payload);
            if (info == null) return (false, Refus);

            // 2. La licence doit être celle de CETTE installation
            var ctx = LicenceRepository.ObtenirContexte();
            if (!string.Equals(info.InstallationId, ctx.InstallationId, StringComparison.OrdinalIgnoreCase))
                return (false, Refus);

            // 3. Une licence déjà expirée est refusée
            if (info.ExpireLe.Date < ctx.MaintenantUtc.Date)
                return (false, "Cette licence est déjà expirée.");

            int id = LicenceRepository.Installer(payload, signature, info.Plan, info.ExpireLe,
                Session.UtilisateurCourant?.Id);
            Invalider();
            LicenceChangee?.Invoke();

            try
            {
                AuditService.Journaliser(ActionsAudit.LicenceInstallee, "licence", id.ToString(),
                    new { plan = info.Plan, expireLe = info.ExpireLe.ToString("yyyy-MM-dd") });
            }
            catch { /* un échec d'audit ne doit jamais bloquer l'activation */ }

            return (true, $"Licence installée : plan {info.Plan}, valable jusqu'au {info.ExpireLe:dd/MM/yyyy}.");
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Installer une licence", ex);
            return (false, "Impossible d'installer la licence. Vérifie la connexion à la base.");
        }
    }

    // À appeler après un changement de licence pour forcer un nouveau calcul
    public static void Invalider()
    {
        lock (_verrou) _cache = null;
    }

    // ---------- Calcul de l'état ----------

    private static Instantane Calculer()
    {
        lock (_verrou)
        {
            if (_cache != null && DateTime.UtcNow - _cache.CalculeLeUtc < DureeCache)
                return _cache;

            _cache = Evaluer();
            return _cache;
        }
    }

    private static Instantane Evaluer()
    {
        var ctx = LicenceRepository.ObtenirContexte();
        var active = LicenceRepository.ObtenirActive();

        // Pas de licence : essai gratuit de 7 jours à partir du premier lancement
        if (active == null)
        {
            int restantsEssai = Math.Max(0, DureeEssaiJours - ctx.JoursDepuisPremierLancement);
            var etatEssai = restantsEssai > 0 ? EtatLicence.EssaiEnCours : EtatLicence.Expiree;
            return Nouveau(etatEssai, InfoEssai(ctx, restantsEssai), restantsEssai);
        }

        var (contenu, signature) = active.Value;
        var info = LireInfo(contenu);

        // Licence modifiée, d'une autre installation ou illisible
        if (info == null
            || !Verifier(contenu, signature)
            || !string.Equals(info.InstallationId, ctx.InstallationId, StringComparison.OrdinalIgnoreCase))
            return Nouveau(EtatLicence.Invalide, info ?? InfoEssai(ctx, 0), 0);

        // La date d'expiration est incluse : valable jusqu'à la fin de ce jour
        int jours = (info.ExpireLe.Date - ctx.MaintenantUtc.Date).Days;
        var etat = jours >= 0 ? EtatLicence.Valide
                 : jours >= -JoursGrace ? EtatLicence.Grace
                 : EtatLicence.Expiree;

        return Nouveau(etat, info, jours);
    }

    private static Instantane Nouveau(EtatLicence etat, LicenceInfo info, int jours)
        => new(etat, info, jours, DateTime.UtcNow);

    private static LicenceInfo InfoEssai(LicenceRepository.ContexteLicence ctx, int joursRestants)
    {
        var expire = DateTime.SpecifyKind(ctx.MaintenantUtc.Date.AddDays(joursRestants), DateTimeKind.Unspecified);
        return new LicenceInfo
        {
            LicenceId = "",
            Groupe = "",
            InstallationId = ctx.InstallationId ?? "",
            Plan = "ESSAI_7J",
            EmisLe = expire.AddDays(-DureeEssaiJours),
            ExpireLe = expire,
            MaxPressings = EssaiMaxPressings,
            MaxMachines = EssaiMaxMachines,
            Options = Array.Empty<string>()
        };
    }

    // Lit le payload signé ; null si le JSON est illisible ou incomplet
    private static LicenceInfo? LireInfo(string payloadJson)
    {
        try
        {
            var p = JsonSerializer.Deserialize<PayloadLicence>(payloadJson, OptionsJson);
            if (p == null
                || string.IsNullOrWhiteSpace(p.InstallationId)
                || p.Plan == null || !PlansValides.Contains(p.Plan)
                || !TryDate(p.ExpireLe, out var expire))
                return null;

            TryDate(p.EmisLe, out var emis);

            return new LicenceInfo
            {
                LicenceId = p.LicenceId ?? "",
                Groupe = p.Groupe ?? "",
                InstallationId = p.InstallationId,
                Plan = p.Plan,
                EmisLe = emis,
                ExpireLe = expire,
                MaxPressings = p.MaxPressings,
                MaxMachines = p.MaxMachines,
                Options = p.Options ?? Array.Empty<string>()
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Date sans heure, en « Unspecified » : c'est ce que Npgsql accepte pour une colonne TIMESTAMP
    private static bool TryDate(string? texte, out DateTime date)
    {
        date = default;
        if (!DateTime.TryParse(texte, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d))
            return false;

        date = DateTime.SpecifyKind(d.Date, DateTimeKind.Unspecified);
        return true;
    }
}