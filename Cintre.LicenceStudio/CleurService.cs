using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace Cintre.LicenceStudio;

// Paire de clés ECDSA P-256. La clé privée n'est jamais écrite en clair : elle est chiffrée
// (PKCS#8, AES-256, PBKDF2-SHA256) avec la phrase secrète, et déchiffrée seulement en mémoire.
public static class CleurService
{
    private static ECDsa? _cle;   // clé déverrouillée, en mémoire seulement

    public sealed class FichierCle
    {
        public int Version { get; set; } = 1;
        public string ClePublique { get; set; } = "";
        public string ClePrivee { get; set; } = "";    // chiffrée
    }

    // Hors du dépôt Git : impossible de commiter la clé par erreur
    public static string DossierDonnees => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CintreLicenceStudio");

    public static string CheminCleParDefaut => Path.Combine(DossierDonnees, "cintre.cle");

    public static bool EstDeverrouille => _cle != null;

    public static (string clePublique, string cleprivee) GenererPaire(string phrase)
    {
        if (string.IsNullOrEmpty(phrase) || phrase.Length < 12)
            throw new ArgumentException("La phrase secrète doit faire au moins 12 caractères.");

        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string publique = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
        byte[] chiffree = ecdsa.ExportEncryptedPkcs8PrivateKey(phrase,
            new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000));
        return (publique, Convert.ToBase64String(chiffree));
    }

    // Refuse d'écraser une clé existante : la remplacer invaliderait toutes les licences déjà émises
    public static void Enregistrer(string chemin, string clePublique, string cleprivee)
    {
        chemin = Path.GetFullPath(chemin);
        if (File.Exists(chemin))
            throw new IOException("Une clé existe déjà. La remplacer invaliderait toutes les licences émises.");

        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        var fichier = new FichierCle { ClePublique = clePublique, ClePrivee = cleprivee };
        File.WriteAllText(chemin, JsonSerializer.Serialize(fichier, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static string LireClePublique(string chemin)
    {
        var f = JsonSerializer.Deserialize<FichierCle>(File.ReadAllText(chemin))
                ?? throw new InvalidDataException("Fichier de clé illisible.");
        return f.ClePublique;
    }

    // Retourne la clé publique recalculée depuis la clé privée déchiffrée
    public static string Deverrouiller(string chemin, string phrase)
    {
        var f = JsonSerializer.Deserialize<FichierCle>(File.ReadAllText(chemin))
                ?? throw new InvalidDataException("Fichier de clé illisible.");

        var ecdsa = ECDsa.Create();
        try
        {
            ecdsa.ImportEncryptedPkcs8PrivateKey(phrase, Convert.FromBase64String(f.ClePrivee), out _);
        }
        catch (CryptographicException)
        {
            ecdsa.Dispose();
            throw new UnauthorizedAccessException("Phrase secrète incorrecte.");
        }

        _cle?.Dispose();
        _cle = ecdsa;
        return Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
    }

    public static void Verrouiller()
    {
        _cle?.Dispose();
        _cle = null;
    }

    // Signature au format DER, celle que LicenceService.Verifier attend dans l'application
    public static string Signer(byte[] donnees)
    {
        if (_cle == null)
            throw new InvalidOperationException("Déverrouille d'abord la clé avec ta phrase secrète.");

        return Convert.ToBase64String(
            _cle.SignData(donnees, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
    }
}