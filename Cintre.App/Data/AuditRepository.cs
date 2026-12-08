using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

public class UtilisateurAudit
{
    public int Id { get; set; }
    public string Nom { get; set; } = "";
}

public static class AuditRepository
{
    private const string Colonnes =
        @"id AS Id, pressing_id AS PressingId, utilisateur_id AS UtilisateurId,
          utilisateur_nom AS UtilisateurNom, role AS Role, action AS Action,
          entite AS Entite, entite_id AS EntiteId, details AS Details,
          machine AS Machine, cree_le AS CreeLe";

    // Page demandée (à partir de 1), les plus récentes d'abord.
    public static List<EntreeAudit> Rechercher(FiltreAudit f, int page, int taille)
    {
        using var cx = DbConnectionFactory.Creer();
        var p = Parametres(f);
        p.Add("limite", taille);
        p.Add("decalage", (Math.Max(page, 1) - 1) * taille);
        return cx.Query<EntreeAudit>(
            $@"SELECT {Colonnes} FROM journal_audit {Condition(f)}
               ORDER BY cree_le DESC, id DESC
               LIMIT @limite OFFSET @decalage", p).ToList();
    }

    public static int Compter(FiltreAudit f)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(
            $"SELECT COUNT(*) FROM journal_audit {Condition(f)}", Parametres(f));
    }

    // Pour les listes déroulantes des filtres
    public static List<UtilisateurAudit> ListerUtilisateurs()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<UtilisateurAudit>(
            @"SELECT DISTINCT utilisateur_id AS Id, utilisateur_nom AS Nom
              FROM journal_audit
              WHERE utilisateur_id IS NOT NULL
              ORDER BY utilisateur_nom").ToList();
    }

    public static List<string> ListerActions()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<string>(
            "SELECT DISTINCT action FROM journal_audit ORDER BY action").ToList();
    }

    private static string Condition(FiltreAudit f)
    {
        var c = new List<string>();
        if (f.Du.HasValue) c.Add("cree_le >= @du");
        if (f.Au.HasValue) c.Add("cree_le < @auExclu");
        if (f.UtilisateurId.HasValue) c.Add("utilisateur_id = @utilisateurId");
        if (!string.IsNullOrWhiteSpace(f.Action)) c.Add("action = @action");
        if (!string.IsNullOrWhiteSpace(f.Texte))
            c.Add(@"(action ILIKE @texte OR entite ILIKE @texte OR entite_id ILIKE @texte
                     OR details ILIKE @texte OR utilisateur_nom ILIKE @texte)");
        return c.Count == 0 ? "" : "WHERE " + string.Join(" AND ", c);
    }

    private static DynamicParameters Parametres(FiltreAudit f)
    {
        var p = new DynamicParameters();
        if (f.Du.HasValue) p.Add("du", f.Du.Value.Date);
        if (f.Au.HasValue) p.Add("auExclu", f.Au.Value.Date.AddDays(1)); // jour de fin inclus
        if (f.UtilisateurId.HasValue) p.Add("utilisateurId", f.UtilisateurId.Value);
        if (!string.IsNullOrWhiteSpace(f.Action)) p.Add("action", f.Action);
        if (!string.IsNullOrWhiteSpace(f.Texte)) p.Add("texte", "%" + f.Texte.Trim() + "%");
        return p;
    }
}