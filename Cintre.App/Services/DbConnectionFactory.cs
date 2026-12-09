using System.IO;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using Dapper;
using Cintre.App.Models;
using Npgsql;

namespace Cintre.App.Services;

public static class DbConnectionFactory
{
    static DbConnectionFactory()
    {
        // Relie automatiquement date_prevue (SQL) à DatePrevue (C#), pour toute l'application
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    // ---------- Mémoire de la recherche de l'hôte (S2-09) ----------
    private static readonly object _verrou = new();
    private static string? _hoteActif;            // dernier hôte sur lequel une connexion a réussi
    private static string _signatureCarte = "";   // epoch + principale de cluster.json : s'ils changent, on repart de la carte
    private static string? _hoteVerifie;          // dernier hôte dont on a vérifié qu'il accepte l'écriture
    private static DateTime _hoteVerifieLeUtc;
    private static readonly TimeSpan DureeVerification = TimeSpan.FromSeconds(30);

    // dedie = connexion réservée à un usage long (LISTEN) : hors du pool, avec surveillance du lien réseau
    private static string ConstruireChaine(ConfigBase c, string? hote = null, int? delaiSecondes = null, bool dedie = false)
    {
        var b = new NpgsqlConnectionStringBuilder
        {
            Host = hote ?? c.Host,
            Port = c.Port,
            Database = c.Base,
            Username = c.Utilisateur,
            Password = c.MotDePasse,
            // 5 secondes max pour joindre le serveur : une mauvaise adresse ne doit pas bloquer l'écran
            Timeout = delaiSecondes ?? 5,
            CommandTimeout = 30
        };

        if (dedie)
        {
            b.Pooling = false;
            b.TcpKeepAlive = true;
            b.TcpKeepAliveTime = 30;
            b.TcpKeepAliveInterval = 10;
        }

        return b.ConnectionString;
    }

    // Retourne une connexion déjà ouverte, à utiliser avec « using var cx = ... »
    // Elle suit la carte du cluster : hôte courant d'abord, puis les autres machines (S2-09).
    // Chaque connexion dit à PostgreSQL pour quel pressing elle travaille (voir ContexteBase)
    public static NpgsqlConnection Creer()
    {
        var cx = OuvrirSurLeCluster();
        ContexteBase.Appliquer(cx);
        return cx;
    }

    // Pour les opérations qui écrivent dans tous les pressings (création d'un pressing).
    // Avant la connexion, personne n'est identifié (récupération de mot de passe, licence) : c'est permis.
    // Une fois connecté, seul un SuperAdmin peut s'en servir.
    public static NpgsqlConnection CreerSuperAdmin()
    {
        if (Session.UtilisateurCourant != null && !Session.EstSuperAdmin)
            throw new UnauthorizedAccessException("Opération réservée au SuperAdmin.");

        var cx = OuvrirSurLeCluster();
        ContexteBase.AppliquerSuperAdmin(cx);
        return cx;
    }

    // Usage interne seulement (messages système) : le code qui l'appelle filtre lui-même par destinataire
    internal static NpgsqlConnection CreerSysteme()
    {
        var cx = OuvrirSurLeCluster();
        ContexteBase.AppliquerSuperAdmin(cx);
        return cx;
    }

    // Connexion dédiée à l'écoute LISTEN (S2-07) : hors du pool, jamais rendue
    internal static NpgsqlConnection CreerEcoute() => OuvrirSurLeCluster(dedie: true);

    // Connexion directe à la base locale de cette machine, sans suivre la carte du cluster (agent HA, S2-10)
    internal static NpgsqlConnection CreerLocale()
    {
        var c = ConfigService.Obtenir();
        var b = new NpgsqlConnectionStringBuilder
        {
            Host = "localhost",
            Port = c.Port,
            Database = c.Base,
            Username = c.Utilisateur,
            Password = c.MotDePasse,
            Timeout = 1,    // la réponse ne doit jamais pendre si PostgreSQL est arrêté
            CommandTimeout = 5
        };

        var cx = new NpgsqlConnection(b.ConnectionString);
        cx.Open();
        return cx;
    }

    // Vrai si la machine est une copie en lecture seule (PostgreSQL en « recovery »)
    public static bool EstEnLectureSeule(NpgsqlConnection cx)
        => cx.ExecuteScalar<bool>("SELECT pg_is_in_recovery()");

    // À appeler après un changement d'hôte (bascule) pour que la prochaine connexion relise la carte
    public static void ReinitialiserHote()
    {
        lock (_verrou)
        {
            _hoteActif = null;
            _hoteVerifie = null;
        }
    }

    // Teste une configuration sans l'enregistrer (bouton « Tester la connexion »)
    public static (bool ok, string message) Tester(ConfigBase c)
    {
        try
        {
            using var cx = new NpgsqlConnection(ConstruireChaine(c));
            cx.Open();
            cx.ExecuteScalar<int>("SELECT 1");
            return (true, "Connexion réussie.");
        }
        catch (PostgresException ex) when (ex.SqlState == "28P01" || ex.SqlState == "28000")
        {
            return (false, "Identifiant ou mot de passe incorrect.");
        }
        catch (PostgresException ex) when (ex.SqlState == "3D000")
        {
            return (false, $"La base « {c.Base} » n'existe pas sur ce serveur.");
        }
        catch (Exception ex) when (ex is TimeoutException || ex.InnerException is TimeoutException)
        {
            return (false, "Le serveur ne répond pas. Vérifie l'adresse, Tailscale et le pare-feu.");
        }
        catch (Exception ex) when (ex is SocketException || ex.InnerException is SocketException)
        {
            return (false, "Serveur introuvable. Vérifie l'adresse et que PostgreSQL est démarré.");
        }
        catch (Exception ex)
        {
            return (false, "Connexion impossible : " + ex.Message);
        }
    }

    // Comme Tester, mais en suivant la carte du cluster : utile au démarrage quand l'hôte habituel est tombé.
    // Sans autre machine dans la carte, inutile de réessayer la même adresse.
    public static (bool ok, string message) TesterCluster()
    {
        try
        {
            if (ClusterConfig.Charger().Machines.Count <= 1)
                return (false, "Aucune autre machine dans la carte du cluster.");

            using var cx = OuvrirSurLeCluster();
            cx.ExecuteScalar<int>("SELECT 1");
            return (true, "Connexion réussie.");
        }
        catch (Exception ex)
        {
            return (false, "Connexion impossible : " + ex.Message);
        }
    }

    // ---------- Recherche de l'hôte ----------

    private static NpgsqlConnection OuvrirSurLeCluster(bool dedie = false)
    {
        var config = ConfigService.Obtenir();

        ClusterEtat etat;
        try
        {
            etat = ClusterConfig.Charger();
        }
        catch (Exception ex)
        {
            // Carte illisible : on se rabat sur appsettings.json, comme avant la semaine 2
            Journal.Ecrire("Lecture de cluster.json", ex);
            etat = new ClusterEtat { Principale = config.Host };
        }

        List<string> candidats;
        lock (_verrou)
        {
            // Si la carte a changé (nouvel hôte, nouvel epoch), elle reprend la main sur la mémoire
            string signature = $"{etat.Epoch}|{etat.Principale}";
            if (signature != _signatureCarte)
            {
                _signatureCarte = signature;
                _hoteActif = null;
            }

            candidats = ListerCandidats(etat, config);
        }

        Exception? premiereErreur = null;
        for (int i = 0; i < candidats.Count; i++)
        {
            // Le premier essai garde le délai normal ; les suivants sont plus courts pour que la bascule reste rapide
            var (cx, erreur) = Essayer(config, candidats[i], i == 0 ? 5 : 3, dedie);
            if (cx != null)
            {
                lock (_verrou) _hoteActif = candidats[i];
                return cx;
            }
            premiereErreur ??= erreur;
        }

        // Rien de joignable : on rend l'erreur du premier essai, comme avant avec un seul serveur
        if (premiereErreur != null)
            ExceptionDispatchInfo.Capture(premiereErreur).Throw();

        throw new InvalidOperationException("Aucune machine du cluster n'est disponible en écriture.");
    }

    // Ordre : dernier hôte qui a marché, hôte de la carte, puis les machines par priorité
    private static List<string> ListerCandidats(ClusterEtat etat, ConfigBase config)
    {
        var liste = new List<string>();

        void Ajouter(string? adresse)
        {
            if (string.IsNullOrWhiteSpace(adresse)) return;
            adresse = adresse.Trim();
            if (!liste.Contains(adresse, StringComparer.OrdinalIgnoreCase))
                liste.Add(adresse);
        }

        Ajouter(_hoteActif);
        Ajouter(etat.Principale);
        foreach (var machine in etat.Machines.OrderBy(m => m.Priorite))
            Ajouter(machine.Adresse);
        Ajouter(config.Host);

        return liste;
    }

    // Retourne la connexion ouverte, ou (null, erreur) si la machine est injoignable,
    // ou (null, null) si elle est en lecture seule : on n'écrit jamais sur une copie
    private static (NpgsqlConnection? cx, Exception? erreur) Essayer(
        ConfigBase config, string adresse, int delaiSecondes, bool dedie)
    {
        NpgsqlConnection? cx = null;
        try
        {
            cx = new NpgsqlConnection(ConstruireChaine(config, adresse, delaiSecondes, dedie));
            cx.Open();

            if (DoitVerifierLectureSeule(adresse))
            {
                if (EstEnLectureSeule(cx))
                {
                    cx.Dispose();
                    return (null, null);
                }

                lock (_verrou)
                {
                    _hoteVerifie = adresse;
                    _hoteVerifieLeUtc = DateTime.UtcNow;
                }
            }

            return (cx, null);
        }
        catch (PostgresException ex) when (ex.SqlState == "57P03")    // le serveur démarre : indisponible pour l'instant
        {
            cx?.Dispose();
            return (null, ex);
        }
        catch (PostgresException)
        {
            cx?.Dispose();
            throw;    // mot de passe faux, base absente... : changer de machine n'y changera rien
        }
        catch (Exception ex) when (ex is NpgsqlException or SocketException or TimeoutException or IOException)
        {
            cx?.Dispose();
            return (null, ex);
        }
    }

    // On ne repose pas la question à chaque connexion : une fois toutes les 30 secondes par machine suffit
    private static bool DoitVerifierLectureSeule(string adresse)
    {
        lock (_verrou)
        {
            return !(string.Equals(_hoteVerifie, adresse, StringComparison.OrdinalIgnoreCase)
                     && DateTime.UtcNow - _hoteVerifieLeUtc < DureeVerification);
        }
    }
}