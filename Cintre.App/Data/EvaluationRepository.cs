using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Raïssa (S2-43). Tables evaluation_point et prime : la sécurité par ligne limite tout au pressing courant.
public static class EvaluationRepository
{
    // ---------- Points manuels ----------

    public static List<PointManuel> ListerPoints(int utilisateurId, DateTime periode)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<PointManuel>(
            @"SELECT p.id, p.points, p.motif, COALESCE(a.nom, '?') AS auteur_nom, p.cree_le
              FROM evaluation_point p
              LEFT JOIN utilisateur a ON a.id = p.auteur_id
              WHERE p.utilisateur_id = @utilisateurId AND p.periode = @periode::date
              ORDER BY p.cree_le DESC, p.id DESC",
            new { utilisateurId, periode }).ToList();
    }

    public static int SommePoints(int utilisateurId, DateTime periode)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(
            @"SELECT COALESCE(SUM(points), 0) FROM evaluation_point
              WHERE utilisateur_id = @utilisateurId AND periode = @periode::date",
            new { utilisateurId, periode });
    }

    public static void AjouterPoint(int utilisateurId, DateTime periode, int points, string motif, int auteurId)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            @"INSERT INTO evaluation_point (utilisateur_id, periode, points, motif, auteur_id)
              VALUES (@utilisateurId, @periode::date, @points, @motif, @auteurId)",
            new { utilisateurId, periode, points, motif, auteurId });
    }

    // ---------- Données du score ----------

    // Commandes « traitées » : déposées par l'employé, ou dont il a changé le statut, dans la période
    public static int CompterCommandes(int utilisateurId, DateTime debut, DateTime fin)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(
            @"SELECT COUNT(*) FROM (
                SELECT id FROM commande
                 WHERE utilisateur_id = @utilisateurId AND date_depot >= @debut AND date_depot < @fin
                UNION
                SELECT commande_id FROM historique_statut
                 WHERE utilisateur_id = @utilisateurId AND date_changement >= @debut AND date_changement < @fin
              ) x",
            new { utilisateurId, debut, fin });
    }

    // Incidents déclarés dans la période sur les commandes créées par l'employé
    public static int CompterIncidents(int utilisateurId, DateTime debut, DateTime fin)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(
            @"SELECT COUNT(*) FROM incident i
              JOIN commande c ON c.id = i.commande_id
              WHERE c.utilisateur_id = @utilisateurId AND i.date_incident >= @debut AND i.date_incident < @fin",
            new { utilisateurId, debut, fin });
    }

    // Comptes actifs de même rôle et du même pressing (l'employé lui-même compris)
    public static List<int> IdsMemeRole(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<int>(
            @"SELECT u.id FROM utilisateur u
              JOIN utilisateur m ON m.id = @utilisateurId
              WHERE u.actif AND u.role = m.role AND u.pressing_id IS NOT DISTINCT FROM m.pressing_id",
            new { utilisateurId }).ToList();
    }

    // ---------- Primes ----------

    // Crée la proposition si elle n'existe pas déjà pour ce mois (une seule par employé et par mois)
    public static void CreerPropositionSiAbsente(int utilisateurId, DateTime periode, int score, decimal montant)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            @"INSERT INTO prime (utilisateur_id, periode, score, montant)
              VALUES (@utilisateurId, @periode::date, @score, @montant)
              ON CONFLICT (utilisateur_id, periode) DO NOTHING",
            new { utilisateurId, periode, score, montant });
    }

    public static PrimeADecider? ObtenirPrime(int utilisateurId, DateTime periode)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<PrimeADecider>(
            @"SELECT p.id, p.utilisateur_id, u.nom, p.periode, p.score, p.montant, p.statut
              FROM prime p JOIN utilisateur u ON u.id = p.utilisateur_id
              WHERE p.utilisateur_id = @utilisateurId AND p.periode = @periode::date",
            new { utilisateurId, periode });
    }

    public static List<PrimeADecider> ListerAdecider()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<PrimeADecider>(
            @"SELECT p.id, p.utilisateur_id, u.nom, p.periode, p.score, p.montant, p.statut
              FROM prime p JOIN utilisateur u ON u.id = p.utilisateur_id
              WHERE p.statut = 'Proposee'
              ORDER BY p.periode DESC, u.nom").ToList();
    }

    // Retourne le nombre de lignes changées : 0 si la prime était déjà décidée
    public static int Decider(int primeId, string statut, int decideurId, string? commentaire)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Execute(
            @"UPDATE prime SET statut = @statut, decidee_par = @decideurId, decidee_le = NOW(), commentaire = @commentaire
              WHERE id = @primeId AND statut = 'Proposee'",
            new { primeId, statut, decideurId, commentaire });
    }
}
