using System.Security.Cryptography;
using System.Text.Json;
using Cintre.App.Models;

namespace Cintre.LicenceStudio;

/*
FORMAT .cintre-setup — version 1 (à lire à l'identique par S2-06)

Fichier final : UTF-8, JSON sans espaces inutiles, propriétés camelCase, octets rendus en Base64 :
{
  "version": 1,
  "kdf": "PBKDF2-SHA256",
  "iterations": 600000,
  "salt": "<16 octets aléatoires en Base64>",
  "nonce": "<12 octets aléatoires en Base64>",
  "tag": "<tag GCM de 16 octets en Base64>",
  "ciphertext": "<octets chiffrés en Base64>",
  "signature": "<signature ECDSA P-256 / SHA-256, format DER, en Base64>"
}

Contenu chiffré : SetupConfig sérialisé en JSON UTF-8 camelCase :
version, groupe,
serveur { port, base, utilisateur, motDePasse },
superAdmin { nom, login, email, telephone, motDePasseTemporaire },
pressings[] { code, nom, adresse, telephone,
              admin { nom, login, telephone, motDePasseTemporaire } }.
Les noms du modèle SetupConfig partagé sont sérialisés avec PropertyNamingPolicy.CamelCase.

Chiffrement : AES-256-GCM, aucune donnée additionnelle authentifiée (AAD vide).
Clé AES-256 : PBKDF2-SHA256, phrase encodée en UTF-8, sel salt, iterations itérations, sortie 32 octets.
nonce : 12 octets aléatoires ; tag : 16 octets ; ciphertext a la longueur du contenu UTF-8 chiffré.
salt, nonce, tag et ciphertext sont les octets exacts encodés en Base64.

Signature, ajoutée APRÈS chiffrement avec CleurService.Signer :
ECDSA P-256 / SHA-256, signature au format DER encodée en Base64, sur les octets UTF-8 exacts du JSON
sans espaces inutiles, propriétés camelCase, listées dans cet ordre, sans la propriété signature :
version, kdf, iterations, salt, nonce, tag, ciphertext.
Aucun mot de passe ni secret n'est journalisé. Aucune clé privée n'est incluse.
*/

public static class GenerateurSetup
{
    private const string Kdf = "PBKDF2-SHA256";
    private const int Iterations = 600_000;
    private const int TailleSel = 16;
    private const int TailleNonce = 12;
    private const int TailleTag = 16;
    private const int TailleCle = 32;

    private static readonly JsonSerializerOptions OptionsJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static byte[] Creer(SetupConfig config, string phrase)
    {
        if (config == null) throw new ArgumentNullException(nameof(config));
        if (string.IsNullOrEmpty(phrase)) throw new ArgumentException("La phrase de chiffrement est obligatoire.", nameof(phrase));

        byte[] sel = RandomNumberGenerator.GetBytes(TailleSel);
        byte[] nonce = RandomNumberGenerator.GetBytes(TailleNonce);
        byte[] tag = new byte[TailleTag];
        byte[] clair = JsonSerializer.SerializeToUtf8Bytes(config, OptionsJson);
        byte[] chiffre = new byte[clair.Length];
        byte[] cle = new byte[TailleCle];

        try
        {
            byte[] cleDerivee = Rfc2898DeriveBytes.Pbkdf2(
                phrase, sel, Iterations, HashAlgorithmName.SHA256, TailleCle);
            Buffer.BlockCopy(cleDerivee, 0, cle, 0, TailleCle);
            CryptographicOperations.ZeroMemory(cleDerivee);

            using var aes = new AesGcm(cle, TailleTag);
            aes.Encrypt(nonce, clair, chiffre, tag);

            var paquet = new FichierSetupChiffre
            {
                Version = 1,
                Kdf = Kdf,
                Iterations = Iterations,
                Salt = Convert.ToBase64String(sel),
                Nonce = Convert.ToBase64String(nonce),
                Tag = Convert.ToBase64String(tag),
                Ciphertext = Convert.ToBase64String(chiffre)
            };

            paquet.Signature = CleurService.Signer(OctetsASigner(paquet));
            return JsonSerializer.SerializeToUtf8Bytes(paquet, OptionsJson);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clair);
            CryptographicOperations.ZeroMemory(cle);
        }
    }

    private static byte[] OctetsASigner(FichierSetupChiffre paquet)
    {
        var sansSignature = new
        {
            version = paquet.Version,
            kdf = paquet.Kdf,
            iterations = paquet.Iterations,
            salt = paquet.Salt,
            nonce = paquet.Nonce,
            tag = paquet.Tag,
            ciphertext = paquet.Ciphertext
        };

        return JsonSerializer.SerializeToUtf8Bytes(sansSignature, OptionsJson);
    }

    private sealed class FichierSetupChiffre
    {
        public int Version { get; set; } = 1;
        public string Kdf { get; set; } = "";
        public int Iterations { get; set; }
        public string Salt { get; set; } = "";
        public string Nonce { get; set; } = "";
        public string Tag { get; set; } = "";
        public string Ciphertext { get; set; } = "";
        public string Signature { get; set; } = "";
    }
}
