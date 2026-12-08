using System.Data;
using System.Security.Cryptography;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Belvian (S2-35)
// Table code_secours : codes de dernier recours du super administrateur.
// Les codes ne sont JAMAIS stockés en clair : seulement leur empreinte BCrypt.
public static class CodeSecoursRepository
{
    // Sans les caractères qui se confondent à l'écriture : 0/O et 1/I
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int Longueur = 10;

    // Même principe que RecuperationRepository : la récupération se fait avant la connexion
    private static IDbConnection Ouvrir()
    {
        if (Session.UtilisateurCourant == null)
            return DbConnectionFactory.CreerSuperAdmin();
        return DbConnectionFactory.Creer();
    }

    private sealed class LigneCode
    {
        public int Id { get; set; }
        public string CodeHash { get; set; } = "";
    }

    // Un code saisi : on ignore les espaces, les tirets et la casse
    private static string Normaliser(string code)
        => new string(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();

    // Génère un nouveau lot et annule les anciens codes non utilisés.
    // Les codes en clair sont retournés UNE seule fois : à l'appelant de les afficher.
    public static List<string> GenererLot(int utilisateurId, int nombre = 8)
    {
        var codes = new List<string>();
        for (int i = 0; i < nombre; i++)
        {
            var caracteres = new char[Longueur];
            for (int j = 0; j < Longueur; j++)
                caracteres[j] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
            codes.Add(new string(caracteres));
        }

        // Le hachage est lent volontairement : on le fait avant d'ouvrir la transaction
        var hashes = codes.Select(c => BCrypt.Net.BCrypt.HashPassword(c)).ToList();

        using var cx = Ouvrir();
        using var tx = cx.BeginTransaction();

        // Un nouveau lot remplace l'ancien : les anciens codes inutilisés ne valent plus rien
        cx.Execute("DELETE FROM code_secours WHERE utilisateur_id = @utilisateurId AND utilise_le IS NULL",
            new { utilisateurId }, tx);

        foreach (var hash in hashes)
            cx.Execute("INSERT INTO code_secours (utilisateur_id, code_hash) VALUES (@utilisateurId, @hash)",
                new { utilisateurId, hash }, tx);

        tx.Commit();
        return codes;
    }

    // Vrai si le code est valable. Il est alors consommé : il ne marchera plus jamais.
    // Ne change PAS le mot de passe : c'est le rôle du service.
    public static bool Consommer(string login, string code)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(code)) return false;

        var propre = Normaliser(code);
        if (propre.Length != Longueur) return false;

        using var cx = Ouvrir();

        // Les empreintes BCrypt sont salées : on ne peut pas chercher un code en SQL,
        // on compare à chaque code encore libre de ce compte (8 au plus).
        var libres = cx.Query<LigneCode>(@"
            SELECT c.id AS Id, c.code_hash AS CodeHash
            FROM code_secours c
            JOIN utilisateur u ON u.id = c.utilisateur_id
            WHERE u.login = @login AND u.actif AND u.role = 'SuperAdmin'
              AND c.utilise_le IS NULL",
            new { login = login.Trim() }).ToList();

        foreach (var ligne in libres)
        {
            if (!BCrypt.Net.BCrypt.Verify(propre, ligne.CodeHash)) continue;

            // La condition IS NULL empêche d'utiliser deux fois le même code (deux PC en même temps)
            return cx.Execute(
                "UPDATE code_secours SET utilise_le = NOW() WHERE id = @id AND utilise_le IS NULL",
                new { id = ligne.Id }) > 0;
        }

        return false;
    }
    private sealed class LigneCodeCompte
    {
        public int Id { get; set; }
        public int UtilisateurId { get; set; }
        public string CodeHash { get; set; } = "";
    }

    // Une seule transaction : le code est consommé ET le mot de passe change, ou rien ne change.
    public static bool ConsommerEtChangerMotDePasse(string login, string code, string nouveauHash)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(code)) return false;

        var propre = Normaliser(code);
        if (propre.Length != Longueur) return false;

        using var cx = Ouvrir();

        var libres = cx.Query<LigneCodeCompte>(@"
            SELECT c.id AS Id, c.utilisateur_id AS UtilisateurId, c.code_hash AS CodeHash
            FROM code_secours c
            JOIN utilisateur u ON u.id = c.utilisateur_id
            WHERE u.login = @login AND u.actif AND u.role = 'SuperAdmin'
              AND c.utilise_le IS NULL",
            new { login = login.Trim() }).ToList();

        var trouve = libres.FirstOrDefault(l => BCrypt.Net.BCrypt.Verify(propre, l.CodeHash));
        if (trouve == null) return false;

        using var tx = cx.BeginTransaction();

        // IS NULL : impossible d'utiliser deux fois le même code
        var lignes = cx.Execute(
            "UPDATE code_secours SET utilise_le = NOW() WHERE id = @id AND utilise_le IS NULL",
            new { id = trouve.Id }, tx);
        if (lignes == 0)
        {
            tx.Rollback();
            return false;
        }

        // Un compte récupéré est aussi déverrouillé
        cx.Execute(@"
            UPDATE utilisateur
            SET mot_de_passe_hash = @nouveauHash, doit_changer_mdp = FALSE,
                tentatives_echec = 0, verrouille_jusqua = NULL
            WHERE id = @utilisateurId",
            new { nouveauHash, utilisateurId = trouve.UtilisateurId }, tx);

        tx.Commit();
        return true;
    }
}