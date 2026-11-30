using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cintre.App.Helpers;

namespace Cintre.App.Services;

/// Fabrique et met en cache un certificat HTTPS auto-signé pour le serveur de scan mobile.
/// Le certificat est régénéré si les adresses IP de la machine ont changé,
/// ce qui arrive quand on change de réseau Wi-Fi ou de VPN Tailscale.
public static class CertificatLocal
{
    private const string NomFichier = "scan-cert.pfx";
    private const int DureeValiditeAns = 2;

    // Cache en mémoire pour ne pas relire le fichier à chaque appel
    private static X509Certificate2? _cache;

    /// Retourne le certificat auto-signé, en le créant ou le régénérant si nécessaire.
    public static X509Certificate2 Obtenir()
    {
        var dossier = ObtenirDossier();
        var chemin = Path.Combine(dossier, NomFichier);

        // Vérifier si le certificat en cache ou sur disque est encore valable
        if (_cache != null && CertificatValide(_cache))
            return _cache;

        if (File.Exists(chemin))
        {
            try
            {
                var existant = ChargerDepuisFichier(chemin);
                if (CertificatValide(existant))
                {
                    _cache = existant;
                    return _cache;
                }
            }
            catch
            {
                // Fichier corrompu : on le régénère
            }
        }

        // Créer un nouveau certificat avec les adresses IP actuelles
        _cache = GenererEtSauvegarder(chemin);
        return _cache;
    }

    /// Vérifie que le certificat n'est pas expiré et couvre toutes les adresses IP actuelles.
    private static bool CertificatValide(X509Certificate2 cert)
    {
        if (cert.NotAfter < DateTime.Now)
            return false;

        // Vérifier que chaque adresse IP actuelle figure dans les SAN du certificat
        var adresses = ReseauHelper.ObtenirAdressesIp();
        if (adresses.Count == 0)
            return true; // pas de réseau, le certificat existant fera l'affaire

        var san = cert.Extensions["2.5.29.17"]; // Subject Alternative Name
        if (san == null) return false;

        // Le SAN formaté contient les IP sous la forme "Adresse IP=x.x.x.x"
        var texte = san.Format(true);
        foreach (var ip in adresses)
        {
            if (!texte.Contains(ip))
                return false;
        }

        return true;
    }

    /// Génère un certificat RSA 2048 auto-signé avec les SAN nécessaires (localhost, nom machine, IPs).
    private static X509Certificate2 GenererEtSauvegarder(string chemin)
    {
        using var cle = RSA.Create(2048);
        var requete = new CertificateRequest(
            "CN=Cintre Scan",
            cle,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        // Extension : utilisation serveur TLS (OID Server Authentication)
        requete.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(
                new OidCollection { new("1.3.6.1.5.5.7.3.1") },
                critical: false));

        // Noms alternatifs : localhost, nom machine et chaque adresse IP
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddDnsName(Environment.MachineName);

        foreach (var ip in ReseauHelper.ObtenirAdressesIp())
        {
            if (IPAddress.TryParse(ip, out var adresse))
                san.AddIpAddress(adresse);
        }

        requete.CertificateExtensions.Add(san.Build());

        // Certificat valide depuis hier (tolérance d'horloge) pendant 2 ans
        var debut = DateTimeOffset.UtcNow.AddDays(-1);
        var fin = debut.AddYears(DureeValiditeAns);
        var auto = requete.CreateSelfSigned(debut, fin);

        // Windows exige un réimport PFX pour que la clé privée soit utilisable par Kestrel
        var pfx = auto.Export(X509ContentType.Pfx);
        var final_ = X509CertificateLoader.LoadPkcs12(pfx, null,
            X509KeyStorageFlags.Exportable);

        // Sauvegarder sur disque pour ne pas régénérer à chaque lancement
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        File.WriteAllBytes(chemin, pfx);

        return final_;
    }

    /// Charge un certificat PFX depuis le disque, avec réimport pour clé privée exploitable.
    private static X509Certificate2 ChargerDepuisFichier(string chemin)
    {
        var octets = File.ReadAllBytes(chemin);
        return X509CertificateLoader.LoadPkcs12(octets, null,
            X509KeyStorageFlags.Exportable);
    }

    /// Dossier %AppData%/Cintre où l'on stocke le certificat.
    private static string ObtenirDossier()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "Cintre");
    }
}
