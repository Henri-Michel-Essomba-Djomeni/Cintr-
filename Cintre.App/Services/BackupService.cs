using System.IO;
using System.Security.Cryptography;
using System.Text;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Sauvegarde complète et chiffrée de la base (S2-15)
public static class BackupService
{
    // Format d'un fichier .sauv :
    // « CNTSAUV1 » (8 octets) + sel (16) + nonce (12) + étiquette GCM (16) + données chiffrées
    private static readonly byte[] Marque = Encoding.ASCII.GetBytes("CNTSAUV1");
    private const int TailleSel = 16;
    private const int TailleNonce = 12;
    private const int TailleEtiquette = 16;
    private const int Iterations = 200_000;
    private const int NombreAGarder = 14;
    private const int DelaiMaxMinutes = 10;

    private static string DossierCintre =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Cintre");

    private static string CheminSecret => Path.Combine(DossierCintre, "secret.bin");

    // %ProgramData%\Cintre\Sauvegardes (créé s'il n'existe pas)
    public static string ObtenirDossier()
    {
        string dossier = Path.Combine(DossierCintre, "Sauvegardes");
        Directory.CreateDirectory(dossier);
        return dossier;
    }

    // ---------- Phrase secrète ----------
    // Jamais en clair sur le disque : elle est protégée par DPAPI (coffre de Windows).
    // LocalMachine plutôt que CurrentUser : la sauvegarde automatique doit marcher
    // même si une autre session Windows ouvre l'application sur ce PC.

    public static bool PhraseDefinie() => File.Exists(CheminSecret);

    public static void DefinirPhrase(string phrase)
    {
        if (string.IsNullOrWhiteSpace(phrase) || phrase.Length < 8)
            throw new ArgumentException("La phrase secrète doit contenir au moins 8 caractères.");

        Directory.CreateDirectory(DossierCintre);
        byte[] protege = ProtectedData.Protect(Encoding.UTF8.GetBytes(phrase), null, DataProtectionScope.LocalMachine);
        File.WriteAllBytes(CheminSecret, protege);
    }

    // Retourne null si aucune phrase n'est enregistrée (ou si le fichier est illisible sur ce PC)
    public static string? ObtenirPhrase()
    {
        try
        {
            if (!File.Exists(CheminSecret)) return null;
            byte[] clair = ProtectedData.Unprotect(File.ReadAllBytes(CheminSecret), null, DataProtectionScope.LocalMachine);
            return Encoding.UTF8.GetString(clair);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
        // ---------- Compte PostgreSQL pour pg_dump / pg_restore ----------
    // Les tables sont protégées par l'isolation par pressing : le compte de l'application ne peut pas
    // tout sauvegarder. Il faut un compte qui contourne cette isolation (ex. postgres).
    // Même principe que la phrase secrète : chiffré par DPAPI, jamais en clair sur le disque.

    private static string CheminCompte => Path.Combine(DossierCintre, "compte_sauvegarde.bin");

    public static void DefinirCompteSauvegarde(string utilisateur, string motDePasse)
    {
        if (string.IsNullOrWhiteSpace(utilisateur) || string.IsNullOrEmpty(motDePasse))
            throw new ArgumentException("L'identifiant et le mot de passe du compte sont obligatoires.");

        Directory.CreateDirectory(DossierCintre);
        byte[] protege = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(utilisateur.Trim() + "\n" + motDePasse), null, DataProtectionScope.LocalMachine);
        File.WriteAllBytes(CheminCompte, protege);
    }

    // Public : RestoreService (S2-16) utilise le même compte
    public static (string utilisateur, string motDePasse) ObtenirCompteSauvegarde()
    {
        try
        {
            if (File.Exists(CheminCompte))
            {
                string texte = Encoding.UTF8.GetString(
                    ProtectedData.Unprotect(File.ReadAllBytes(CheminCompte), null, DataProtectionScope.LocalMachine));
                int i = texte.IndexOf('\n');
                if (i > 0) return (texte[..i], texte[(i + 1)..]);
            }
        }
        catch (CryptographicException)
        {
            // fichier illisible sur ce PC : on retombe sur le compte de l'application
        }

        var c = ConfigService.Obtenir();
        return (c.Utilisateur, c.MotDePasse);
    }
    // ---------- Chiffrement (AES-256-GCM, clé dérivée de la phrase par PBKDF2) ----------

    public static void ChiffrerFichier(string source, string cible, string phrase)
    {
        // Le fichier est lu en entier : AES-GCM travaille sur un bloc complet.
        // Une base de pressing fait quelques dizaines de Mo, c'est sans problème.
        byte[] clair = File.ReadAllBytes(source);
        byte[] sel = RandomNumberGenerator.GetBytes(TailleSel);
        byte[] nonce = RandomNumberGenerator.GetBytes(TailleNonce);
        byte[] cle = Rfc2898DeriveBytes.Pbkdf2(phrase, sel, Iterations, HashAlgorithmName.SHA256, 32);
        byte[] entete = ConstruireEntete(sel);

        byte[] chiffre = new byte[clair.Length];
        byte[] etiquette = new byte[TailleEtiquette];
        using (var aes = new AesGcm(cle, TailleEtiquette))
            aes.Encrypt(nonce, clair, chiffre, etiquette, entete);   // l'en-tête est authentifié aussi

        using var flux = File.Create(cible);
        flux.Write(entete);
        flux.Write(nonce);
        flux.Write(etiquette);
        flux.Write(chiffre);
    }

    // false si la phrase est fausse ou si le fichier n'est pas une sauvegarde Cintré.
    // Le fichier cible n'est écrit qu'après un déchiffrement réussi (jamais de fichier à moitié écrit).
    public static bool DechiffrerFichier(string source, string cible, string phrase)
    {
        try
        {
            byte[] tout = File.ReadAllBytes(source);
            int tailleEntete = Marque.Length + TailleSel;
            int debutDonnees = tailleEntete + TailleNonce + TailleEtiquette;

            if (tout.Length < debutDonnees) return false;
            if (!tout.AsSpan(0, Marque.Length).SequenceEqual(Marque)) return false;

            byte[] entete = tout[..tailleEntete];
            byte[] sel = tout[Marque.Length..tailleEntete];
            byte[] nonce = tout[tailleEntete..(tailleEntete + TailleNonce)];
            byte[] etiquette = tout[(tailleEntete + TailleNonce)..debutDonnees];
            byte[] chiffre = tout[debutDonnees..];

            byte[] cle = Rfc2898DeriveBytes.Pbkdf2(phrase, sel, Iterations, HashAlgorithmName.SHA256, 32);
            byte[] clair = new byte[chiffre.Length];
            using (var aes = new AesGcm(cle, TailleEtiquette))
                aes.Decrypt(nonce, chiffre, etiquette, clair, entete);

            File.WriteAllBytes(cible, clair);
            return true;
        }
        catch (CryptographicException)
        {
            // Mauvaise phrase ou fichier modifié : l'étiquette GCM ne correspond pas
            return false;
        }
    }

    private static byte[] ConstruireEntete(byte[] sel)
    {
        byte[] entete = new byte[Marque.Length + sel.Length];
        Marque.CopyTo(entete, 0);
        sel.CopyTo(entete, Marque.Length);
        return entete;
    }

    // ---------- Création ----------

    // Une erreur attendue (pas de phrase, pg_dump absent, base injoignable...) ne lève pas d'exception :
    // elle donne une ligne « Echec » dans l'historique, que l'écran affichera en rouge.
    public static async Task<Sauvegarde> CreerSauvegardeAsync(bool auto)
    {
        string nom = $"cintre_{DateTime.Now:yyyyMMdd_HHmmss}.sauv";
        var s = new Sauvegarde
        {
            Fichier = nom,
            Type = auto ? "Auto" : "Manuelle",
            CreeLe = DateTime.Now,
            CreePar = auto ? null : Session.UtilisateurCourant?.Id,
            Machine = Environment.MachineName
        };

        string temporaire = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dump");
        try
        {
            string phrase = ObtenirPhrase()
                ?? throw new InvalidOperationException("Aucune phrase secrète n'est définie. Définis-la dans l'écran Sauvegardes.");

            string pgDump = OutilsPostgres.TrouverExecutable("pg_dump")
                ?? throw new InvalidOperationException("pg_dump est introuvable. Installe PostgreSQL (outils en ligne de commande) sur cette machine.");

                       var config = ConfigService.Obtenir();
            var (utilisateur, motDePasse) = ObtenirCompteSauvegarde();
            // -Fc : format compressé ; -w : ne jamais demander de mot de passe (le mot de passe passe par PGPASSWORD)
            string arguments = $"-h \"{config.Host}\" -p {config.Port} -U \"{utilisateur}\" -d \"{config.Base}\" -Fc -w -f \"{temporaire}\"";

            using var delai = new CancellationTokenSource(TimeSpan.FromMinutes(DelaiMaxMinutes));
            var (code, _, erreur) = await OutilsPostgres.ExecuterAsync(pgDump, arguments, motDePasse, delai.Token);
            if (code != 0)
                throw new InvalidOperationException("pg_dump a échoué : " + erreur.Trim());

            string chemin = Path.Combine(ObtenirDossier(), nom);
            ChiffrerFichier(temporaire, chemin, phrase);

            s.TailleOctets = new FileInfo(chemin).Length;
            s.Statut = "Ok";
        }
        catch (OperationCanceledException)
        {
            s.Statut = "Echec";
            s.Detail = $"La sauvegarde a dépassé {DelaiMaxMinutes} minutes et a été arrêtée.";
        }
        catch (Exception ex)
        {
            s.Statut = "Echec";
            s.Detail = Tronquer(ex.Message, 300);   // la colonne detail accepte 300 caractères
        }
        finally
        {
            // Le dump non chiffré ne doit jamais rester sur le disque
            try { File.Delete(temporaire); } catch (IOException) { }
        }

        try
        {
            s.Id = SauvegardeRepository.Ajouter(s);
        }
        catch (Exception)
        {
            // Base injoignable : la sauvegarde existe peut-être, mais l'historique n'a pas pu être écrit
            s.Detail ??= "Fichier créé, mais l'historique n'a pas pu être enregistré (base injoignable).";
        }

        if (s.Statut == "Ok")
        {
            try { AuditService.Journaliser("SauvegardeCreee", "sauvegarde", s.Id.ToString(), new { s.Fichier, s.Type }); }
            catch (Exception) { /* un échec d'audit ne bloque jamais la sauvegarde */ }

            try { SupprimerAnciennes(NombreAGarder); }
            catch (Exception) { /* la rotation est un confort, jamais une cause d'échec */ }
        }

        return s;
    }

    // Garde les « garder » sauvegardes les plus récentes. Le nom contient la date : trier par nom suffit.
    // L'historique en base n'est pas touché, seulement les fichiers.
    public static void SupprimerAnciennes(int garder)
    {
        var fichiers = Directory.GetFiles(ObtenirDossier(), "*.sauv")
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
            .Skip(garder);

        foreach (var fichier in fichiers)
        {
            try { File.Delete(fichier); } catch (IOException) { }
        }
    }

    private static string Tronquer(string texte, int max) => texte.Length <= max ? texte : texte[..max];
}