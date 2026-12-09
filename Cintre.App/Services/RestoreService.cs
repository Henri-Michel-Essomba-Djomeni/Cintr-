using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cintre.App.Helpers;
using Npgsql;

namespace Cintre.App.Services;

// Restauration d'une sauvegarde chiffrée (S2-16)
public static class RestoreService
{
    private const int DelaiMaxMinutes = 15;

    // Teste le déchiffrement et l'en-tête PostgreSQL, sans rien modifier dans la base
    public static (bool ok, string message) VerifierFichier(string fichier, string phrase)
    {
        if (!File.Exists(fichier))
            return (false, "Le fichier de sauvegarde est introuvable.");

        string temporaire = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dump");
        try
        {
            if (!BackupService.DechiffrerFichier(fichier, temporaire, phrase))
                return (false, "Phrase secrète incorrecte, ou fichier de sauvegarde invalide.");

            // Un dump pg_dump -Fc commence toujours par « PGDMP »
            byte[] entete = new byte[5];
            using (var flux = File.OpenRead(temporaire))
            {
                if (flux.Read(entete, 0, entete.Length) < entete.Length || Encoding.ASCII.GetString(entete) != "PGDMP")
                    return (false, "Ce fichier ne contient pas une sauvegarde PostgreSQL valide.");
            }
            return (true, "Sauvegarde valide.");
        }
        catch (IOException ex)
        {
            return (false, "Lecture impossible : " + ex.Message);
        }
        finally
        {
            try { File.Delete(temporaire); } catch (IOException) { }
        }
    }

    // 4 étapes annoncées dans « progres » : Vérification, Sauvegarde de sécurité, Restauration, Terminé.
    // Aucune exception attendue ne sort d'ici : on retourne (false, message).
    public static async Task<(bool ok, string message)> RestaurerAsync(
        string fichier, string phrase, bool devenirHote, IProgress<string> progres)
    {
        string temporaire = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dump");
        try
        {
            // 1. Vérification : rien n'est touché si le fichier ou la phrase est mauvais
            progres.Report("Vérification");
            var (valide, messageVerif) = VerifierFichier(fichier, phrase);
            if (!valide) return (false, messageVerif);

            string? pgRestore = OutilsPostgres.TrouverExecutable("pg_restore");
            if (pgRestore == null)
                return (false, "pg_restore est introuvable. Installe PostgreSQL (outils en ligne de commande) sur cette machine.");

            // 2. Sauvegarde de sécurité de l'état actuel : si elle échoue, on n'efface rien
            progres.Report("Sauvegarde de sécurité");
            var securite = await BackupService.CreerSauvegardeAsync(false);
            if (securite.Statut != "Ok")
                return (false, "La sauvegarde de sécurité a échoué, la restauration est annulée : " + securite.Detail);

            // 3. Restauration
            progres.Report("Restauration");
            if (!BackupService.DechiffrerFichier(fichier, temporaire, phrase))
                return (false, "Le déchiffrement a échoué.");

            var config = ConfigService.Obtenir();
            var (utilisateur, motDePasse) = BackupService.ObtenirCompteSauvegarde();

            // Ferme les connexions de cette application, puis celles des autres machines :
            // sinon un DROP TABLE attendrait indéfiniment la fin de leurs requêtes
            NpgsqlConnection.ClearAllPools();
            await CouperAutresConnexionsAsync(config.Host, config.Port, config.Base, utilisateur, motDePasse);

            // --single-transaction + --exit-on-error : tout ou rien, la base actuelle reste intacte en cas d'erreur
            // Pas de --no-owner : les tables appartiennent à l'utilisateur de l'application, il doit le rester
            string arguments = $"-h \"{config.Host}\" -p {config.Port} -U \"{utilisateur}\" -d \"{config.Base}\" " +
                               $"--clean --if-exists --single-transaction --exit-on-error -w \"{temporaire}\"";

            using var delai = new CancellationTokenSource(TimeSpan.FromMinutes(DelaiMaxMinutes));
            var (code, _, erreur) = await OutilsPostgres.ExecuterAsync(pgRestore, arguments, motDePasse, delai.Token);
            if (code != 0)
                return (false, "La restauration a échoué, la base actuelle est inchangée : " + Tronquer(erreur.Trim(), 400));

            NpgsqlConnection.ClearAllPools();

            // 4. Terminé
            string message = "Restauration terminée.";
            if (devenirHote)
            {
                DevenirHote();
                message += " Cette machine est maintenant l'hôte.";
            }

            try { AuditService.Journaliser("Restauration", "sauvegarde", Path.GetFileName(fichier), new { devenirHote }); }
            catch (Exception) { /* un échec d'audit ne bloque jamais la restauration */ }

            progres.Report("Terminé");
            return (true, message);
        }
        catch (OperationCanceledException)
        {
            return (false, $"La restauration a dépassé {DelaiMaxMinutes} minutes et a été arrêtée. La base actuelle est inchangée.");
        }
        catch (Exception ex)
        {
            return (false, "Restauration impossible : " + ex.Message);
        }
        finally
        {
            // Le dump non chiffré ne doit jamais rester sur le disque
            try { File.Delete(temporaire); } catch (IOException) { }
        }
    }

    // Termine les sessions des autres connexions à la base. Un échec n'est pas bloquant.
    private static async Task CouperAutresConnexionsAsync(string hote, int port, string baseNom, string utilisateur, string motDePasse)
    {
        try
        {
            var chaine = new NpgsqlConnectionStringBuilder
            {
                Host = hote, Port = port, Database = baseNom,
                Username = utilisateur, Password = motDePasse, Timeout = 5, Pooling = false
            };
            await using var cx = new NpgsqlConnection(chaine.ConnectionString);
            await cx.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                "SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity " +
                "WHERE datname = current_database() AND pid <> pg_backend_pid()", cx);
            await cmd.ExecuteScalarAsync();
        }
        catch (Exception)
        {
            // droits insuffisants : pg_restore attendra, au pire il s'arrêtera au délai maximal
        }
    }

    // Cette machine devient l'hôte : cluster.json reçoit son adresse et epoch + 1.
    // TODO : quand ClusterMap (S2-09) sera fusionné, remplacer cette lecture/écriture directe par ses méthodes.
    public static void DevenirHote()
    {
        var adresses = ReseauHelper.ObtenirAdressesIp().Select(a => a.ToString()).ToList();
        string? monAdresse = adresses.FirstOrDefault(a => a.StartsWith("100.")) ?? adresses.FirstOrDefault();   // 100.x = Tailscale
        if (monAdresse == null)
            throw new InvalidOperationException("Adresse réseau de cette machine introuvable (Tailscale est-il connecté ?).");

        string chemin = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Cintre", "cluster.json");

        JsonObject carte = new();
        if (File.Exists(chemin))
        {
            try { carte = JsonNode.Parse(File.ReadAllText(chemin)) as JsonObject ?? new JsonObject(); }
            catch (JsonException) { carte = new JsonObject(); }
        }

        int epoch = ((int?)carte["epoch"] ?? 0) + 1;
        if (carte["version"] is null) carte["version"] = 1;
        if (carte["jeton"] is null) carte["jeton"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        carte["epoch"] = epoch;
        carte["principale"] = monAdresse;

        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllText(chemin, carte.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        // Prévient les autres machines, sans bloquer : l'agent réseau (S2-10) n'est peut-être pas encore écrit
        var autres = (carte["machines"] as JsonArray)?
            .Select(m => m?["adresse"]?.ToString())
            .Where(a => !string.IsNullOrEmpty(a) && a != monAdresse)
            .Cast<string>().ToList() ?? new List<string>();

        _ = Task.Run(async () =>
        {
            foreach (var adresse in autres)
            {
                try { await AgentHaClient.NotifierNouveauPrincipalAsync(adresse, monAdresse, epoch); }
                catch (Exception) { /* machine éteinte ou agent absent : on passe à la suivante */ }
            }
        });
    }

    private static string Tronquer(string texte, int max) => texte.Length <= max ? texte : texte[..max];
}