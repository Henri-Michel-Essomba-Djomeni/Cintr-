using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

public static class SetupService
{
    private const string KdfAttendu = "PBKDF2-SHA256";
    private const string HotePostgres = "localhost";
    private const string UtilisateurPostgres = "postgres";
    private const int TailleSel = 16;
    private const int TailleNonce = 12;
    private const int TailleTag = 16;
    private const int TailleCle = 32;

    // Dossier de la clé USB : les installateurs hors ligne sont à côté du fichier .cintre-setup.
    public static string? DossierCleUsb { get; set; }

    private static readonly JsonSerializerOptions OptionsJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly JsonSerializerOptions OptionsLecture = new()
    {
        PropertyNameCaseInsensitive = true
    };

    // Fichier .cintre-setup version 1 : AES-256-GCM + PBKDF2-SHA256, puis signature ECDSA P-256 / SHA-256 (DER).
    public static SetupConfig? LireFichierSetup(string chemin, string phrase)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(chemin) || string.IsNullOrEmpty(phrase)) return null;
            if (!File.Exists(chemin)) return null;

            byte[] fichier = File.ReadAllBytes(chemin);
            using var document = JsonDocument.Parse(fichier);
            var racine = document.RootElement;
            if (racine.ValueKind != JsonValueKind.Object) return null;

            int version = racine.GetProperty("version").GetInt32();
            string kdf = ChaineObligatoire(racine, "kdf");
            int iterations = racine.GetProperty("iterations").GetInt32();
            string saltBase64 = ChaineObligatoire(racine, "salt");
            string nonceBase64 = ChaineObligatoire(racine, "nonce");
            string tagBase64 = ChaineObligatoire(racine, "tag");
            string ciphertextBase64 = ChaineObligatoire(racine, "ciphertext");
            string signatureBase64 = ChaineObligatoire(racine, "signature");

            if (version != 1 || kdf != KdfAttendu || iterations <= 0) return null;

            byte[] salt = Convert.FromBase64String(saltBase64);
            byte[] nonce = Convert.FromBase64String(nonceBase64);
            byte[] tag = Convert.FromBase64String(tagBase64);
            byte[] chiffre = Convert.FromBase64String(ciphertextBase64);
            byte[] signature = Convert.FromBase64String(signatureBase64);

            if (salt.Length != TailleSel || nonce.Length != TailleNonce || tag.Length != TailleTag) return null;

            byte[] octetsASigner = ConstruireOctetsASigner(
                version, kdf, iterations, saltBase64, nonceBase64, tagBase64, ciphertextBase64);
            if (!SignatureValide(octetsASigner, signature)) return null;

            byte[] clair = new byte[chiffre.Length];
            byte[] cle = new byte[TailleCle];
            byte[] phraseUtf8 = Encoding.UTF8.GetBytes(phrase);
            try
            {
                byte[] cleDerivee = Rfc2898DeriveBytes.Pbkdf2(
                    phraseUtf8, salt, iterations, HashAlgorithmName.SHA256, TailleCle);
                Buffer.BlockCopy(cleDerivee, 0, cle, 0, TailleCle);
                CryptographicOperations.ZeroMemory(cleDerivee);

                using var aes = new AesGcm(cle, TailleTag);
                aes.Decrypt(nonce, chiffre, tag, clair);

                var config = JsonSerializer.Deserialize<SetupConfig>(clair, OptionsLecture);
                if (config == null || config.Version != 1) return null;
                if (config.Serveur == null || config.SuperAdmin == null || config.Pressings == null) return null;
                if (config.Pressings.Any(p => p == null || p.Admin == null)) return null;
                return config;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(clair);
                CryptographicOperations.ZeroMemory(cle);
                CryptographicOperations.ZeroMemory(phraseUtf8);
            }
        }
        catch
        {
            return null;   // fichier modifié, phrase fausse, signature fausse ou contenu illisible
        }
    }

    public static List<Prerequis> DetecterPrerequis()
    {
        bool postgres = PostgresInstalle();
        bool tailscale = TailscaleInstalle();
        bool port = Port5432Ouvert();

        return new List<Prerequis>
        {
            new()
            {
                Nom = "PostgreSQL",
                Present = postgres,
                Detail = postgres ? "psql trouvé." : "PostgreSQL n'est pas installé."
            },
            new()
            {
                Nom = "Tailscale",
                Present = tailscale,
                Detail = tailscale ? "tailscale.exe trouvé." : "Tailscale n'est pas installé."
            },
            new()
            {
                Nom = "Port 5432",
                Present = port,
                Detail = port ? "Connexion TCP locale ouverte." : "Aucune connexion TCP locale sur le port 5432."
            }
        };
    }

    public static Task InstallerPostgresAsync(IProgress<string> progres)
        => InstallerPostgresAsync(progres, "", 5432);

    // Vérifier les options avec <installateur> --help sur la VM.
    public static async Task InstallerPostgresAsync(
        IProgress<string> progres, string motDePasseAdmin, int portPostgres)
    {
        ArgumentNullException.ThrowIfNull(progres);

        if (portPostgres <= 0 || portPostgres > 65535)
            throw new InvalidOperationException("Port PostgreSQL invalide.");

        if (PostgresInstalle())
        {
            progres.Report("PostgreSQL déjà installé.");
            return;
        }

        string installateur = TrouverInstallateurPostgres();
        string arguments =
            "--mode unattended " +
            "--unattendedmodeui none " +
            "--superpassword " + CiterArgumentWindows(motDePasseAdmin ?? "") + " " +
            "--serverport " + portPostgres + " " +
            "--servicename postgresql-x64-16";

        progres.Report("Installation silencieuse de PostgreSQL...");
        var resultat = await OutilsPostgres.ExecuterAsync(
            installateur, arguments, null, CancellationToken.None);
        if (resultat.code != 0)
            throw new InvalidOperationException($"Installation PostgreSQL impossible (code {resultat.code}).");

        progres.Report("PostgreSQL installé.");
    }

    // Installation silencieuse de Tailscale depuis la clé USB (fichier tailscale*.msi ou tailscale*.exe).
    public static async Task InstallerTailscaleAsync(IProgress<string> progres)
    {
        ArgumentNullException.ThrowIfNull(progres);

        if (TailscaleInstalle())
        {
            progres.Report("Tailscale déjà installé.");
            return;
        }

        string installateur = TrouverInstallateurTailscale();
        string dossierSysteme = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string msiexec = Path.Combine(dossierSysteme, "msiexec.exe");
        if (!File.Exists(msiexec)) msiexec = "msiexec";

        progres.Report("Installation silencieuse de Tailscale...");
        (int code, string sortie, string erreur) resultat;
        if (installateur.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
        {
            resultat = await OutilsPostgres.ExecuterAsync(
                msiexec, $"/i {CiterArgumentWindows(installateur)} /quiet /norestart", null, CancellationToken.None);
        }
        else
        {
            resultat = await OutilsPostgres.ExecuterAsync(installateur, "/quiet", null, CancellationToken.None);
        }

        if (resultat.code != 0)
            throw new InvalidOperationException($"Installation Tailscale impossible (code {resultat.code}).");

        progres.Report("Tailscale installé.");
    }

    public static Task CreerBaseAsync(SetupConfig c)
        => CreerBaseAsync(c, "");

    public static async Task CreerBaseAsync(SetupConfig c, string motDePasseAdminPostgres)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Serveur == null) throw new InvalidOperationException("Serveur PostgreSQL manquant.");

        string utilisateur = (c.Serveur.Utilisateur ?? "").Trim();
        string baseNom = (c.Serveur.Base ?? "").Trim();
        string motDePasseUtilisateur = c.Serveur.MotDePasse ?? "";
        string motDePasseAdmin = motDePasseAdminPostgres ?? "";
        int port = c.Serveur.Port;

        if (utilisateur.Length == 0) throw new InvalidOperationException("Nom d'utilisateur PostgreSQL obligatoire.");
        if (baseNom.Length == 0) throw new InvalidOperationException("Nom de base PostgreSQL obligatoire.");
        if (port <= 0 || port > 65535) throw new InvalidOperationException("Port PostgreSQL invalide.");

        string psql = OutilsPostgres.TrouverExecutable("psql")
                      ?? throw new InvalidOperationException("psql introuvable. PostgreSQL n'est pas installé.");

        bool utilisateurExiste = await PsqlScalaireAsync(
            psql, port, "postgres",
            "SELECT 1 FROM pg_roles WHERE rolname = " + Litteral(utilisateur),
            "vérification de l'utilisateur", motDePasseAdmin) == "1";

        if (!utilisateurExiste)
        {
            await ExecuterPsqlAsync(
                psql, port, "postgres",
                $"CREATE USER {Ident(utilisateur)} WITH PASSWORD {Litteral(motDePasseUtilisateur)}",
                "création de l'utilisateur", motDePasseAdmin);
        }

        bool baseExiste = await PsqlScalaireAsync(
            psql, port, "postgres",
            "SELECT 1 FROM pg_database WHERE datname = " + Litteral(baseNom),
            "vérification de la base", motDePasseAdmin) == "1";

        if (!baseExiste)
        {
            await ExecuterPsqlAsync(
                psql, port, "postgres",
                $"CREATE DATABASE {Ident(baseNom)} OWNER {Ident(utilisateur)}",
                "création de la base", motDePasseAdmin);
        }

        await ExecuterPsqlAsync(
            psql, port, "postgres",
            $"GRANT ALL PRIVILEGES ON DATABASE {Ident(baseNom)} TO {Ident(utilisateur)}",
            "droits sur la base", motDePasseAdmin);
        await ExecuterPsqlAsync(
            psql, port, baseNom,
            $"GRANT ALL PRIVILEGES ON SCHEMA public TO {Ident(utilisateur)}",
            "droits sur le schéma public", motDePasseAdmin);
    }

    public static void OuvrirPareFeu()
    {
        var erreurs = new List<string>();

        (int code, string sortie, string erreur) NetshCapture(string arguments)
        {
            return Task.Run(() =>
                OutilsPostgres.ExecuterAsync("netsh", arguments, null, CancellationToken.None))
                .GetAwaiter().GetResult();
        }

        bool ReglePareFeuExiste(string nom)
        {
            try { return NetshCapture("advfirewall firewall show rule name=" + nom).code == 0; }
            catch { return false; }
        }

        bool UrlAclReservationExiste()
        {
            try
            {
                var resultat = NetshCapture("http show urlacl url=http://+:5444/");
                string contenu = resultat.sortie + resultat.erreur;
                return resultat.code == 0 && contenu.Contains("http://+:5444/", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        void AjouterReglePareFeu(string nom, int port, string contexte)
        {
            if (ReglePareFeuExiste(nom)) return;

            var resultat = NetshCapture(
                $"advfirewall firewall add rule name={nom} dir=in action=allow protocol=TCP localport={port}");
            if (resultat.code != 0 && !ReglePareFeuExiste(nom))
                erreurs.Add($"{contexte} (code {resultat.code})");
        }

        AjouterReglePareFeu("CintrePostgreSQL5432", 5432, "règle entrante TCP 5432");
        AjouterReglePareFeu("CintrePostgreSQL5444", 5444, "règle entrante TCP 5444");

        if (!UrlAclReservationExiste())
        {
            var resultat = NetshCapture("http add urlacl url=http://+:5444/ sddl=D:(A;;GX;;;WD)");
            if (resultat.code != 0 && !UrlAclReservationExiste())
                erreurs.Add($"réservation d'URL HttpListener 5444 (code {resultat.code})");
        }

        if (erreurs.Count > 0)
            throw new InvalidOperationException("Pare-feu : " + string.Join(" ; ", erreurs) + ".");
    }

    public static void CreerPressingsEtAdmins(SetupConfig c)
    {
        ArgumentNullException.ThrowIfNull(c);

        var pressingsSetup = c.Pressings ?? new List<SetupPressing>();
        var loginsAdministrateurs = pressingsSetup
            .Where(p => p?.Admin != null)
            .Select(p => (p!.Admin.Login ?? "").Trim())
            .Where(login => login.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var ancienUtilisateur = Session.UtilisateurCourant;
        try
        {
            // PressingService.CreerAvecAdmin exige un SuperAdmin ; l'assistant tourne avant la connexion.
            Session.UtilisateurCourant = new Utilisateur
            {
                Nom = "Assistant d'installation",
                Login = "installation",
                Role = RoleUtilisateur.SuperAdmin
            };

            foreach (var pressingSetup in pressingsSetup)
            {
                if (pressingSetup == null) continue;

                string code = (pressingSetup.Code ?? "").Trim().ToUpperInvariant();
                var admin = pressingSetup.Admin ?? new SetupAdmin();
                string loginAdmin = (admin.Login ?? "").Trim();

                var pressingExistant = code.Length == 0 ? null : PressingRepository.ObtenirParCode(code);
                if (pressingExistant != null)
                {
                    // Une étape réessayée après une création partielle ne recrée ni le pressing ni l'administrateur.
                    var adminExistant = loginAdmin.Length == 0 ? null : UtilisateurRepository.ObtenirParLogin(loginAdmin);
                    bool adminDejaCree = adminExistant?.Role == RoleUtilisateur.Admin
                                         && adminExistant.PressingId == pressingExistant.Id;
                    if (!adminDejaCree)
                        throw new InvalidOperationException(
                            $"Le pressing {code} existe déjà ; son administrateur n'a pas pu être vérifié.");
                }
                else
                {
                    var pressing = new Pressing
                    {
                        Code = code,
                        Nom = (pressingSetup.Nom ?? "").Trim(),
                        Adresse = (pressingSetup.Adresse ?? "").Trim(),
                        Telephone = (pressingSetup.Telephone ?? "").Trim()
                    };

                    PressingService.CreerAvecAdmin(
                        pressing,
                        null,
                        (admin.Nom ?? "").Trim(),
                        loginAdmin,
                        admin.MotDePasseTemporaire ?? "");
                }

                RenseignerTelephone(loginAdmin, admin.Telephone);
            }

            var superAdmin = c.SuperAdmin ?? new SetupSuperAdmin();
            string loginSuperAdmin = (superAdmin.Login ?? "").Trim();
            bool superAdminApplique = AppliquerSuperAdmin(superAdmin);
            if (superAdminApplique)
            {
                RenseignerTelephone(loginSuperAdmin, superAdmin.Telephone);

                bool disableSuperadmin = !LoginEgal(loginSuperAdmin, "superadmin");
                bool disableAdmin = !loginsAdministrateurs.Contains("admin") && !LoginEgal(loginSuperAdmin, "admin");

                if (disableSuperadmin || disableAdmin)
                {
                    using var cx = DbConnectionFactory.CreerSuperAdmin();
                    if (disableSuperadmin)
                        cx.Execute("UPDATE utilisateur SET actif = FALSE WHERE login = 'superadmin';");
                    if (disableAdmin)
                        cx.Execute("UPDATE utilisateur SET actif = FALSE WHERE login = 'admin';");
                }
            }
        }
        finally
        {
            Session.UtilisateurCourant = ancienUtilisateur;
        }
    }

    private static bool AppliquerSuperAdmin(SetupSuperAdmin superAdmin)
    {
        string login = (superAdmin.Login ?? "").Trim();
        string nom = (superAdmin.Nom ?? "").Trim();
        string email = (superAdmin.Email ?? "").Trim();
        string telephone = (superAdmin.Telephone ?? "").Trim();
        string motDePasseTemporaire = superAdmin.MotDePasseTemporaire ?? "";
        string hash = AuthService.Hacher(motDePasseTemporaire);

        using var cx = DbConnectionFactory.CreerSuperAdmin();
        bool existe = cx.ExecuteScalar<bool>(
            "SELECT EXISTS (SELECT 1 FROM utilisateur WHERE login = @login);", new { login });

        if (existe)
        {
            cx.Execute(
                @"UPDATE utilisateur
                  SET nom = @nom, mot_de_passe_hash = @hash, role = 'SuperAdmin', actif = TRUE,
                      pressing_id = NULL, email = @email, telephone = @telephone, doit_changer_mdp = TRUE
                  WHERE login = @login;",
                new { login, nom, hash, email, telephone });
        }
        else
        {
            cx.Execute(
                @"INSERT INTO utilisateur
                      (nom, login, mot_de_passe_hash, role, actif, pressing_id, email, telephone, doit_changer_mdp)
                  VALUES
                      (@nom, @login, @hash, 'SuperAdmin', TRUE, NULL, @email, @telephone, TRUE);",
                new { login, nom, hash, email, telephone });
        }

        return cx.ExecuteScalar<bool>(
            @"SELECT EXISTS (
                  SELECT 1 FROM utilisateur
                  WHERE login = @login AND role = 'SuperAdmin' AND actif);",
            new { login });
    }

    private static void RenseignerTelephone(string login, string? telephone)
    {
        if (string.IsNullOrWhiteSpace(login)) return;

        using var cx = DbConnectionFactory.CreerSuperAdmin();
        cx.Execute(
            "UPDATE utilisateur SET telephone = @telephone WHERE login = @login;",
            new { login = login.Trim(), telephone = (telephone ?? "").Trim() });
    }

    private static bool LoginEgal(string? login, string attendu)
        => string.Equals((login ?? "").Trim(), attendu, StringComparison.OrdinalIgnoreCase);

    private static bool SignatureValide(byte[] donnees, byte[] signature)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(CleLicence.ClePubliqueBase64)) return false;

            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(CleLicence.ClePubliqueBase64), out _);
            return ecdsa.VerifyData(
                donnees, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch
        {
            return false;
        }
    }

    private static byte[] ConstruireOctetsASigner(
        int version, string kdf, int iterations,
        string salt, string nonce, string tag, string ciphertext)
    {
        var sansSignature = new
        {
            version,
            kdf,
            iterations,
            salt,
            nonce,
            tag,
            ciphertext
        };
        return JsonSerializer.SerializeToUtf8Bytes(sansSignature, OptionsJson);
    }

    private static string ChaineObligatoire(JsonElement racine, string nom)
    {
        if (!racine.TryGetProperty(nom, out var valeur)) throw new InvalidDataException();
        return valeur.GetString() ?? throw new InvalidDataException();
    }

    private static async Task<string> PsqlScalaireAsync(
        string psql, int port, string baseDonnees, string sql, string contexte, string motDePasseAdmin)
    {
        string arguments = ArgumentsPsql(port, baseDonnees) + " -tA -c " + CiterArgumentWindows(sql);
        var resultat = await OutilsPostgres.ExecuterAsync(psql, arguments, motDePasseAdmin, CancellationToken.None);
        if (resultat.code != 0)
            throw new InvalidOperationException($"PostgreSQL : {contexte} impossible (code {resultat.code}).");
        return resultat.sortie.Trim();
    }

    private static async Task ExecuterPsqlAsync(
        string psql, int port, string baseDonnees, string sql, string contexte, string motDePasseAdmin)
    {
        string arguments = ArgumentsPsql(port, baseDonnees) + " -c " + CiterArgumentWindows(sql);
        var resultat = await OutilsPostgres.ExecuterAsync(psql, arguments, motDePasseAdmin, CancellationToken.None);
        if (resultat.code != 0)
            throw new InvalidOperationException($"PostgreSQL : {contexte} impossible (code {resultat.code}).");
    }

    private static string ArgumentsPsql(int port, string baseDonnees)
        => $"-h {HotePostgres} -p {port} -U {UtilisateurPostgres} -d {CiterArgumentWindows(baseDonnees)} -w";

    private static string Ident(string valeur)
        => "\"" + (valeur ?? "").Replace("\"", "\"\"") + "\"";

    private static string Litteral(string valeur)
        => "'" + (valeur ?? "").Replace("'", "''") + "'";

    // Citation d'un argument pour ProcessStartInfo sous Windows ; les secrets ne sont jamais journalisés.
    private static string CiterArgumentWindows(string argument)
    {
        var resultat = new StringBuilder();
        resultat.Append('"');
        int antislashs = 0;

        foreach (char car in argument)
        {
            if (car == '\\')
            {
                antislashs++;
                continue;
            }
            if (car == '"')
            {
                resultat.Append('\\', antislashs * 2 + 1);
                resultat.Append('"');
                antislashs = 0;
                continue;
            }
            if (antislashs > 0)
            {
                resultat.Append('\\', antislashs);
                antislashs = 0;
            }
            resultat.Append(car);
        }

        resultat.Append('\\', antislashs * 2);
        resultat.Append('"');
        return resultat.ToString();
    }

    private static string TrouverInstallateurPostgres()
    {
        string dossier = DossierCleUsbObligatoire();

        var candidats = Directory.EnumerateFiles(dossier, "*.exe", SearchOption.TopDirectoryOnly)
            .Where(f => Path.GetFileName(f).StartsWith("postgresql", StringComparison.OrdinalIgnoreCase)
                        || Path.GetFileName(f).StartsWith("postgres", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .ToList();

        return candidats.FirstOrDefault()
               ?? throw new InvalidOperationException(
                   "Installateur PostgreSQL introuvable sur la clé USB (fichier postgresql-16*-windows-x64.exe attendu).");
    }

    private static string TrouverInstallateurTailscale()
    {
        string dossier = DossierCleUsbObligatoire();

        var msi = Directory.EnumerateFiles(dossier, "tailscale*.msi", SearchOption.TopDirectoryOnly)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        if (msi != null) return msi;

        var exe = Directory.EnumerateFiles(dossier, "tailscale*.exe", SearchOption.TopDirectoryOnly)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        if (exe != null) return exe;

        throw new InvalidOperationException(
            "Installateur Tailscale introuvable sur la clé USB (fichier tailscale*.msi attendu).");
    }

    private static string DossierCleUsbObligatoire()
    {
        string dossier = string.IsNullOrWhiteSpace(DossierCleUsb)
            ? throw new InvalidOperationException("Dossier de la clé USB introuvable.")
            : Path.GetFullPath(DossierCleUsb);

        if (!Directory.Exists(dossier))
            throw new InvalidOperationException("Dossier de la clé USB introuvable.");
        return dossier;
    }

    private static bool PostgresInstalle()
    {
        try { return OutilsPostgres.TrouverExecutable("psql") != null; }
        catch { return false; }
    }

    private static bool TailscaleInstalle()
    {
        try
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pfx86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            if (File.Exists(Path.Combine(pf, "Tailscale", "tailscale.exe"))) return true;
            if (File.Exists(Path.Combine(pfx86, "Tailscale", "tailscale.exe"))) return true;

            string chemin = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dossier in chemin.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    if (File.Exists(Path.Combine(dossier.Trim(), "tailscale.exe"))) return true;
                }
                catch { /* entrée PATH invalide */ }
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool Port5432Ouvert()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            var resultat = socket.BeginConnect("127.0.0.1", 5432, null, null);
            if (!resultat.AsyncWaitHandle.WaitOne(TimeSpan.FromMilliseconds(500))) return false;
            socket.EndConnect(resultat);
            return socket.Connected;
        }
        catch
        {
            return false;
        }
    }
}
