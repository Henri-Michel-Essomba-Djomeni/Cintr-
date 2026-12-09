using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Essomba (S2-09)
// La carte du cluster vit dans un fichier local, hors de la base : quand l'hôte tombe,
// la base est injoignable et la carte doit rester lisible. Ne jamais effacer ce fichier.
public static class ClusterConfig
{
    private static readonly object _verrou = new();

    private static readonly JsonSerializerOptions OptionsJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase    // version, epoch, principale, jeton, machines (annexe B)
    };

    public static string Chemin => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Cintre", "cluster.json");

    // Copie gardée en mémoire tant que le fichier ne change pas (une lecture de disque par connexion serait trop lourde)
    private static ClusterEtat? _cache;
    private static DateTime _cacheEcritLeUtc;

    // Lit la carte ; la crée à partir de appsettings.json si elle n'existe pas
    public static ClusterEtat Charger()
    {
        lock (_verrou)
        {
            string chemin = Chemin;

            if (!File.Exists(chemin))
            {
                var neuve = CreerDepuisConfiguration();
                EcrireFichier(neuve);
                return Copie(neuve);
            }

            var ecritLe = File.GetLastWriteTimeUtc(chemin);
            if (_cache != null && ecritLe == _cacheEcritLeUtc)
                return Copie(_cache);

            try
            {
                var etat = JsonSerializer.Deserialize<ClusterEtat>(File.ReadAllText(chemin), OptionsJson);
                if (etat == null || string.IsNullOrWhiteSpace(etat.Principale))
                    throw new JsonException("Carte vide ou sans machine principale.");

                _cache = etat;
                _cacheEcritLeUtc = ecritLe;
                return Copie(etat);
            }
            catch (IOException) when (_cache != null)
            {
                return Copie(_cache);    // fichier en cours de remplacement par une autre machine : on garde la copie
            }
            catch (JsonException ex)
            {
                // Fichier abîmé : on le garde de côté (jamais effacé) et on repart de appsettings.json
                string gardee = chemin + ".abime-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(chemin, gardee, true);
                Journal.Ecrire("cluster.json illisible, copie gardée dans " + gardee, ex);

                var neuve = CreerDepuisConfiguration();
                EcrireFichier(neuve);
                return Copie(neuve);
            }
        }
    }

    // Écriture sûre : fichier temporaire, puis remplacement (jamais de fichier à moitié écrit)
    public static void Enregistrer(ClusterEtat e)
    {
        lock (_verrou)
            EcrireFichier(e);
    }

    // Ne remplace la principale que si l'epoch reçu est plus grand : une information ancienne ne gagne jamais
    public static void DefinirPrincipale(string adresse, int epoch)
    {
        if (string.IsNullOrWhiteSpace(adresse))
            throw new ArgumentException("L'adresse de la machine principale est vide.");

        lock (_verrou)
        {
            var etat = Charger();
            if (epoch <= etat.Epoch) return;

            etat.Epoch = epoch;
            etat.Principale = adresse.Trim();
            EcrireFichier(etat);
        }
    }

    // Pour une installation à un seul serveur : si on change l'adresse dans l'écran « Connexion à la base »,
    // la carte suit. Une vraie carte (2 machines ou plus) n'est jamais touchée.
    public static void SynchroniserAvecConfig(string host)
    {
        if (string.IsNullOrWhiteSpace(host)) return;

        lock (_verrou)
        {
            var etat = Charger();
            if (etat.Machines.Count > 1) return;
            if (string.Equals(etat.Principale, host.Trim(), StringComparison.OrdinalIgnoreCase)) return;

            etat.Principale = host.Trim();
            etat.Machines = new List<ClusterMachine> { MachineDepuis(host.Trim()) };
            EcrireFichier(etat);
        }
    }

    // ---------- Outils internes ----------

    private static void EcrireFichier(ClusterEtat e)
    {
        string chemin = Chemin;
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);

        string temporaire = chemin + ".tmp";
        File.WriteAllText(temporaire, JsonSerializer.Serialize(e, OptionsJson));

        if (File.Exists(chemin)) File.Replace(temporaire, chemin, null);
        else File.Move(temporaire, chemin);

        _cache = Copie(e);
        _cacheEcritLeUtc = File.GetLastWriteTimeUtc(chemin);
    }

    // Première carte : une seule machine (celle de appsettings.json), epoch 1, jeton aléatoire de 32 caractères
    private static ClusterEtat CreerDepuisConfiguration()
    {
        string hote = ConfigService.Obtenir().Host;
        return new ClusterEtat
        {
            Version = 1,
            Epoch = 1,
            Principale = hote,
            Jeton = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(),
            Machines = new List<ClusterMachine> { MachineDepuis(hote) }
        };
    }

    private static ClusterMachine MachineDepuis(string hote)
    {
        bool local = hote is "localhost" or "127.0.0.1" or "::1";
        return new ClusterMachine
        {
            Nom = local ? Environment.MachineName : hote,
            Adresse = hote,
            Eligible = true,
            Priorite = 1
        };
    }

    // On rend toujours une copie : celui qui la modifie ne doit pas abîmer la copie gardée en mémoire
    private static ClusterEtat Copie(ClusterEtat e) => new()
    {
        Version = e.Version,
        Epoch = e.Epoch,
        Principale = e.Principale,
        Jeton = e.Jeton,
        Machines = e.Machines.Select(m => new ClusterMachine
        {
            Nom = m.Nom,
            Adresse = m.Adresse,
            Eligible = m.Eligible,
            Priorite = m.Priorite
        }).ToList()
    };
}