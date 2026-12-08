using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Dapper;
using Npgsql;

namespace Cintre.App.Services;

// Agent réseau local (port 5444) : les machines se parlent même quand la base est tombée (S2-10)
public static class AgentHaService
{
    private const string EnteteJeton = "X-Cintre-Jeton";

    private const string PrefixeGlobal = "http://+:5444/";
    private const string PrefixeLocal = "http://localhost:5444/";

    private static readonly object _verrou = new();
    private static readonly JsonSerializerOptions OptionsJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private static HttpListener? _ecoute;

    public static void Demarrer()
    {
        try
        {
            if (!MachineEligible()) return;

            lock (_verrou)
            {
                if (_ecoute != null) return;

                var ecoute = OuvrirEcoute();
                if (ecoute == null) return;

                _ecoute = ecoute;
                _ = Task.Run(() => BoucleAsync(ecoute));
            }
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA : démarrage impossible", ex);
        }
    }

    public static void Arreter()
    {
        HttpListener? ecoute;
        lock (_verrou)
        {
            ecoute = _ecoute;
            _ecoute = null;
        }

        try
        {
            ecoute?.Stop();
            ecoute?.Close();
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA : arrêt impossible", ex);
        }
    }

    // ---------- Réception des requêtes ----------

    private static async Task BoucleAsync(HttpListener ecoute)
    {
        while (ecoute.IsListening)
        {
            HttpListenerContext contexte;
            try
            {
                contexte = await ecoute.GetContextAsync();
            }
            catch (Exception) when (!ecoute.IsListening)
            {
                break;
            }
            catch (Exception ex)
            {
                Journal.Ecrire("Agent HA : lecture d'une requête", ex);
                if (!ecoute.IsListening) break;
                continue;
            }

            _ = Task.Run(() => TraiterRequeteAsync(contexte));
        }
    }

    private static async Task TraiterRequeteAsync(HttpListenerContext contexte)
    {
        try
        {
            var requete = contexte.Request;

            if (!JetonValide(requete))
            {
                await RepondreJsonAsync(contexte.Response, 401, new { ok = false });
                return;
            }

            string chemin = requete.Url?.AbsolutePath ?? "";
            string methode = requete.HttpMethod.ToUpperInvariant();

            if (methode == "GET" && chemin.Equals("/etat", StringComparison.OrdinalIgnoreCase))
            {
                await RepondreJsonAsync(contexte.Response, 200, ConstruireEtat());
                return;
            }

            if (methode == "POST" && chemin.Equals("/promouvoir", StringComparison.OrdinalIgnoreCase))
            {
                await PromouvoirAsync(contexte);
                return;
            }

            if (methode == "POST" && chemin.Equals("/nouveau-principal", StringComparison.OrdinalIgnoreCase))
            {
                await NouveauPrincipalAsync(contexte);
                return;
            }

            if (methode == "POST" && chemin.Equals("/sauvegarde", StringComparison.OrdinalIgnoreCase))
            {
                await RecevoirSauvegardeAsync(contexte);
                return;
            }

            await RepondreJsonAsync(contexte.Response, 404, new { ok = false });
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA : requête en erreur", ex);
            try { await RepondreJsonAsync(contexte.Response, 500, new { ok = false }); }
            catch { /* la réponse n'est plus exploitable */ }
        }
        finally
        {
            try { contexte.Request.InputStream.Dispose(); } catch { /* rien */ }
        }
    }

    // Jeton partagé de cluster.json, comparé en temps constant
    private static bool JetonValide(HttpListenerRequest requete)
    {
        try
        {
            string? fourni = requete.Headers[EnteteJeton];
            if (string.IsNullOrEmpty(fourni)) return false;

            string attendu = ClusterConfig.Charger().Jeton ?? "";
            byte[] octetsFournis = Encoding.UTF8.GetBytes(fourni);
            byte[] octetsAttendus = Encoding.UTF8.GetBytes(attendu);
            return CryptographicOperations.FixedTimeEquals(octetsFournis, octetsAttendus);
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA : lecture du jeton", ex);
            return false;
        }
    }

    // ---------- GET /etat ----------

    private static EtatMachine ConstruireEtat()
    {
        var cluster = ChargerClusterSecurise();
        var etat = new EtatMachine
        {
            Machine = Environment.MachineName,
            Role = "Inconnu",
            EstPrincipale = false,
            PgVivant = false,
            VoitHote = false,
            Lsn = null,
            RetardOctets = null,
            Epoch = cluster.Epoch,
            Maintenance = false
        };

        bool connexionOuverte = false;
        try
        {
            using var cx = DbConnectionFactory.CreerLocale();
            connexionOuverte = true;
            etat.PgVivant = true;

            bool enRecuperation = cx.ExecuteScalar<bool>("SELECT pg_is_in_recovery()");
            etat.EstPrincipale = !enRecuperation;
            etat.Role = enRecuperation ? "Secours" : "Principale";

            if (enRecuperation)
            {
                etat.Lsn = cx.ExecuteScalar<string?>("SELECT pg_last_wal_replay_lsn()::text");
                etat.RetardOctets = cx.ExecuteScalar<long?>(
                    "SELECT pg_wal_lsn_diff(pg_last_wal_received_lsn(), pg_last_wal_replay_lsn())::bigint");
            }
            else
            {
                etat.Lsn = cx.ExecuteScalar<string?>("SELECT pg_current_wal_lsn()::text");
                etat.RetardOctets = cx.ExecuteScalar<long?>(
                    "SELECT COALESCE(MAX(pg_wal_lsn_diff(pg_current_wal_lsn(), replay_lsn)), 0)::bigint FROM pg_stat_replication");
            }
        }
        catch (Exception ex)
        {
            // Base locale arrêtée ou requête impossible : on répond quand même, sans jamais planter
            if (!connexionOuverte)
            {
                etat.PgVivant = false;
                etat.EstPrincipale = false;
                etat.Role = "Inconnu";
            }
            Journal.Ecrire("Agent HA : état de la base locale", ex);
        }

        etat.VoitHote = VerifierHote(cluster, etat.EstPrincipale, etat.PgVivant);
        return etat;
    }

    // Le machine voit-elle l'hôte courant de la carte du cluster ?
    private static bool VerifierHote(ClusterEtat cluster, bool estPrincipale, bool pgVivant)
    {
        if (estPrincipale && pgVivant) return true;

        string hote = cluster.Principale?.Trim() ?? "";
        if (hote.Length == 0) return pgVivant;

        try
        {
            var c = ConfigService.Obtenir();
            var chaine = new NpgsqlConnectionStringBuilder
            {
                Host = hote,
                Port = c.Port,
                Database = c.Base,
                Username = c.Utilisateur,
                Password = c.MotDePasse,
                Timeout = 1,
                CommandTimeout = 1
            }.ConnectionString;

            using var cx = new NpgsqlConnection(chaine);
            cx.Open();
            using var cmd = cx.CreateCommand();
            cmd.CommandText = "SELECT 1";
            cmd.CommandTimeout = 1;
            cmd.ExecuteScalar();
            return true;
        }
        catch
        {
            return false;   // un hôte injoignable n'est pas une erreur ici
        }
    }

    // ---------- POST /promouvoir ----------

    private static async Task PromouvoirAsync(HttpListenerContext contexte)
    {
        var cluster = ChargerClusterSecurise();

        if (!AppelantAutorise(contexte.Request, cluster))
        {
            await RepondreJsonAsync(contexte.Response, 403, new { ok = false });
            return;
        }

        try
        {
            bool ok;
            using (var cx = DbConnectionFactory.CreerLocale())
                ok = cx.ExecuteScalar<bool>("SELECT pg_promote(true, 60)");

            await RepondreJsonAsync(contexte.Response, 200, new { ok, epoch = cluster.Epoch });
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA : promotion impossible", ex);
            await RepondreJsonAsync(contexte.Response, 500, new { ok = false, epoch = cluster.Epoch });
        }
    }

    // La promotion ne s'accepte que de la machine elle-même ou d'une machine connue dans cluster.json
    private static bool AppelantAutorise(HttpListenerRequest requete, ClusterEtat cluster)
    {
        var ip = requete.RemoteEndPoint?.Address;
        if (ip == null) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();

        if (IPAddress.IsLoopback(ip)) return true;

        string appelant = ip.ToString();
        var adressesLocales = AdressesLocales();
        if (adressesLocales.Contains(appelant)) return true;

        if (!string.IsNullOrWhiteSpace(cluster.Principale)
            && string.Equals(cluster.Principale.Trim(), appelant, StringComparison.OrdinalIgnoreCase))
            return true;

        return cluster.Machines.Any(m =>
            !string.IsNullOrWhiteSpace(m.Adresse)
            && string.Equals(m.Adresse.Trim(), appelant, StringComparison.OrdinalIgnoreCase));
    }

    private static HashSet<string> AdressesLocales()
    {
        var adresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "localhost",
            "127.0.0.1",
            "::1",
            Environment.MachineName
        };

        try
        {
            foreach (var adresse in ReseauHelper.ObtenirAdressesIp())
                adresses.Add(adresse);
        }
        catch
        {
            // machine sans réseau : la boucle locale suffit
        }

        return adresses;
    }

    // ---------- POST /nouveau-principal ----------

    private static async Task NouveauPrincipalAsync(HttpListenerContext contexte)
    {
        NouveauPrincipalDemande? demande;
        try
        {
            demande = await JsonSerializer.DeserializeAsync<NouveauPrincipalDemande>(
                contexte.Request.InputStream, OptionsJson);
        }
        catch (JsonException ex)
        {
            Journal.Ecrire("Agent HA : corps /nouveau-principal illisible", ex);
            await RepondreJsonAsync(contexte.Response, 400, new { ok = false });
            return;
        }

        if (demande == null || string.IsNullOrWhiteSpace(demande.Adresse))
        {
            await RepondreJsonAsync(contexte.Response, 400, new { ok = false });
            return;
        }

        try
        {
            ClusterConfig.DefinirPrincipale(demande.Adresse.Trim(), demande.Epoch);
            DbConnectionFactory.ReinitialiserHote();
            await RepondreJsonAsync(contexte.Response, 200, new { ok = true });
        }
        catch (ArgumentException ex)
        {
            Journal.Ecrire("Agent HA : nouveau principal refusé", ex);
            await RepondreJsonAsync(contexte.Response, 400, new { ok = false });
        }
    }

    private sealed class NouveauPrincipalDemande
    {
        public string Adresse { get; set; } = "";
        public int Epoch { get; set; }
    }

    // ---------- POST /sauvegarde?nom=... ----------

    private static async Task RecevoirSauvegardeAsync(HttpListenerContext contexte)
    {
        string? nomBrut = contexte.Request.QueryString["nom"];
        if (!EssayerNomSauvegarde(nomBrut, out string nom))
        {
            await RepondreJsonAsync(contexte.Response, 400, new { ok = false });
            return;
        }

        string dossier = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Cintre", "Sauvegardes");
        Directory.CreateDirectory(dossier);

        string cheminDestination = Path.Combine(dossier, nom);
        long taille = 0;
        try
        {
            // Flux vers le disque en flux : jamais le fichier entier en mémoire
            await using (var sortie = new FileStream(
                cheminDestination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await contexte.Request.InputStream.CopyToAsync(sortie, 81920);
                taille = sortie.Length;
            }
        }
        catch
        {
            try { if (File.Exists(cheminDestination)) File.Delete(cheminDestination); }
            catch { /* nettoyage best effort du fichier incomplet */ }
            throw;
        }

        await RepondreJsonAsync(contexte.Response, 200, new { ok = true, taille });
    }

    private static bool EssayerNomSauvegarde(string? nomBrut, out string nom)
    {
        nom = "";
        if (string.IsNullOrWhiteSpace(nomBrut)) return false;

        string candidat;
        try { candidat = Path.GetFileName(nomBrut.Trim()); }
        catch { return false; }

        if (candidat.Length <= ".sauv".Length) return false;
        if (!candidat.EndsWith(".sauv", StringComparison.OrdinalIgnoreCase)) return false;

        foreach (char c in candidat)
        {
            bool valide = c is >= 'a' and <= 'z'
                       or >= 'A' and <= 'Z'
                       or >= '0' and <= '9'
                       or '.' or '_' or '-';
            if (!valide) return false;
        }

        nom = candidat;
        return true;
    }

    // ---------- Éligibilité de la machine ----------

    // Une installation à un seul serveur ne démarre rien ; sinon, la machine doit figurer dans cluster.json comme éligible
    private static bool MachineEligible()
    {
        ClusterEtat cluster;
        try { cluster = ClusterConfig.Charger(); }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA : lecture de cluster.json", ex);
            return false;
        }

        if (cluster.Machines.Count <= 1) return false;

        string nomMachine = Environment.MachineName;
        var adressesLocales = AdressesLocales();

        return cluster.Machines.Any(m =>
            m.Eligible &&
            (string.Equals(m.Nom, nomMachine, StringComparison.OrdinalIgnoreCase)
             || string.Equals(m.Adresse, nomMachine, StringComparison.OrdinalIgnoreCase)
             || (!string.IsNullOrWhiteSpace(m.Adresse) && adressesLocales.Contains(m.Adresse.Trim()))));
    }

    private static ClusterEtat ChargerClusterSecurise()
    {
        try { return ClusterConfig.Charger(); }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA : lecture de cluster.json", ex);
            return new ClusterEtat();
        }
    }

    // ---------- Ouverture de l'écoute ----------

    private static HttpListener? OuvrirEcoute()
    {
        var ecoute = new HttpListener();
        try
        {
            ecoute.Prefixes.Add(PrefixeGlobal);
            ecoute.Start();
            return ecoute;
        }
        catch (HttpListenerException ex) when (AccesRefuse(ex))
        {
            Journal.Ecrire(
                "Avertissement Agent HA : accès refusé sur http://+:5444/, repli sur http://localhost:5444/", ex);
            ecoute.Close();

            var locale = new HttpListener();
            try
            {
                locale.Prefixes.Add(PrefixeLocal);
                locale.Start();
                return locale;
            }
            catch (Exception exLocale)
            {
                Journal.Ecrire("Agent HA : repli http://localhost:5444/ impossible", exLocale);
                locale.Close();
                return null;
            }
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Agent HA : écoute http://+:5444/ impossible", ex);
            ecoute.Close();
            return null;
        }
    }

    private static bool AccesRefuse(HttpListenerException ex)
        => ex.ErrorCode == 5
           || ex.NativeErrorCode == 5
           || ex.Message.Contains("Access is denied", StringComparison.OrdinalIgnoreCase)
           || ex.Message.Contains("Accès refusé", StringComparison.OrdinalIgnoreCase)
           || ex.Message.Contains("Accès refus", StringComparison.OrdinalIgnoreCase);

    // ---------- Réponses ----------

    private static async Task RepondreJsonAsync(HttpListenerResponse reponse, int statut, object contenu)
    {
        byte[] octets = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(contenu, OptionsJson));
        reponse.StatusCode = statut;
        reponse.ContentType = "application/json; charset=utf-8";
        reponse.ContentEncoding = Encoding.UTF8;
        reponse.ContentLength64 = octets.Length;
        try
        {
            await reponse.OutputStream.WriteAsync(octets, 0, octets.Length);
        }
        finally
        {
            reponse.Close();
        }
    }
}