using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Essomba (S2-02)
// Les tables licence et parametre_systeme sont globales (pas de pressing_id, pas de RLS).
public static class LicenceRepository
{
    // Ce dont LicenceService a besoin pour décider, lu en une seule requête
    public sealed class ContexteLicence
    {
        public DateTime MaintenantUtc { get; set; }        // heure du SERVEUR de base (UTC), jamais celle du PC
        public string? InstallationId { get; set; }
        public int JoursDepuisPremierLancement { get; set; }
    }

    internal sealed class LigneLicence
    {
        public string Contenu { get; set; } = "";
        public string Signature { get; set; } = "";
    }

    // Dernière licence active (le contenu signé et sa signature), ou null s'il n'y en a pas
    public static (string contenu, string signature)? ObtenirActive()
    {
        using var cx = DbConnectionFactory.Creer();
        var ligne = cx.QueryFirstOrDefault<LigneLicence>(
            "SELECT contenu, signature FROM licence WHERE active ORDER BY id DESC LIMIT 1");
        return ligne == null ? null : (ligne.Contenu, ligne.Signature);
    }

    public static ContexteLicence ObtenirContexte()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingle<ContexteLicence>(@"
            SELECT (NOW() AT TIME ZONE 'UTC') AS maintenant_utc,
                   (SELECT valeur FROM parametre_systeme WHERE cle = 'installation_id') AS installation_id,
                   COALESCE((SELECT FLOOR(EXTRACT(EPOCH FROM (NOW() - valeur::timestamp)) / 86400)::int
                             FROM parametre_systeme WHERE cle = 'premier_lancement'), 0) AS jours_depuis_premier_lancement");
    }

    // L'ancienne licence est désactivée, la nouvelle devient la seule active (une seule transaction)
    public static int Installer(string contenu, string signature, string plan, DateTime expireLe, int? installeePar)
    {
        using var cx = DbConnectionFactory.Creer();
        using var tx = cx.BeginTransaction();

        cx.Execute("UPDATE licence SET active = FALSE WHERE active", transaction: tx);
        int id = cx.ExecuteScalar<int>(@"
            INSERT INTO licence (contenu, signature, plan, expire_le, installee_par)
            VALUES (@contenu, @signature, @plan, @expireLe, @installeePar)
            RETURNING id",
            new { contenu, signature, plan, expireLe, installeePar }, tx);

        tx.Commit();
        return id;
    }

        internal sealed class LigneContact
    {
        public string Nom { get; set; } = "";
        public string? Telephone { get; set; }
    }

    // Nom et téléphone du super administrateur (la table utilisateur n'est pas filtrée par pressing)
    public static (string nom, string? telephone)? ObtenirSuperAdmin()
    {
        using var cx = DbConnectionFactory.Creer();
        var ligne = cx.QueryFirstOrDefault<LigneContact>(
            "SELECT nom, telephone FROM utilisateur WHERE role = 'SuperAdmin' AND actif ORDER BY id LIMIT 1");
        return ligne == null ? null : (ligne.Nom, ligne.Telephone);
    }

}