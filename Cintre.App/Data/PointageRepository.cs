using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Raïssa (S2-41, S2-42). La sécurité par ligne limite tout au pressing courant.
public static class PointageRepository
{
    private const string Colonnes = "id, utilisateur_id, arrivee, depart, mode";

    // Dernier pointage d'un employé (le plus récent), ou vide s'il n'a jamais pointé
    public static PointageLigne? ObtenirDernier(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<PointageLigne>(
            $"SELECT {Colonnes} FROM pointage WHERE utilisateur_id = @utilisateurId ORDER BY arrivee DESC LIMIT 1",
            new { utilisateurId });
    }

    // La ligne « ouverte » de ce jour : arrivée enregistrée, départ pas encore
    public static PointageLigne? ObtenirOuvert(int utilisateurId, DateTime jour)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<PointageLigne>(
            $@"SELECT {Colonnes} FROM pointage
               WHERE utilisateur_id = @utilisateurId AND depart IS NULL
                 AND arrivee >= @debut AND arrivee < @fin
               ORDER BY arrivee DESC LIMIT 1",
            new { utilisateurId, debut = jour.Date, fin = jour.Date.AddDays(1) });
    }

    // Pointages entre deux dates (fin exclue), d'un employé ou de tous ceux du pressing courant
    public static List<PointageLigne> Lister(DateTime debut, DateTime fin, int? utilisateurId = null)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<PointageLigne>(
            $@"SELECT {Colonnes} FROM pointage
               WHERE arrivee >= @debut AND arrivee < @fin
                 AND (@utilisateurId::int IS NULL OR utilisateur_id = @utilisateurId::int)
               ORDER BY arrivee",
            new { debut, fin, utilisateurId }).ToList();
    }

    // Le pressing est rempli par la base (sécurité par ligne) : il faut avoir choisi un pressing
    public static long AjouterArrivee(int utilisateurId, DateTime arrivee, string mode)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<long>(
            @"INSERT INTO pointage (utilisateur_id, arrivee, mode)
              VALUES (@utilisateurId, @arrivee, @mode) RETURNING id",
            new { utilisateurId, arrivee, mode });
    }

    public static void MarquerDepart(long id, DateTime depart)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute("UPDATE pointage SET depart = @depart WHERE id = @id", new { id, depart });
    }

    // Correction manuelle : réservée aux administrateurs. L'auteur est gardé dans la ligne (corrige_par)
    // et l'action est inscrite au journal d'audit.
    public static void Corriger(int id, DateTime arrivee, DateTime? depart, int auteurId)
    {
        if (!Session.EstSuperAdmin && !Session.EstAdmin)
            throw new UnauthorizedAccessException("Seul un administrateur peut corriger un pointage.");
        if (depart != null && depart <= arrivee)
            throw new ArgumentException("Le départ doit être après l'arrivée.");

        using var cx = DbConnectionFactory.Creer();
        var n = cx.Execute(
            "UPDATE pointage SET arrivee = @arrivee, depart = @depart, corrige_par = @auteurId WHERE id = @id",
            new { id, arrivee, depart, auteurId });
        if (n == 0)
            throw new InvalidOperationException("Pointage introuvable.");

        try
        {
            AuditService.Journaliser("pointage.correction", "pointage", id.ToString(),
                new { arrivee, depart, auteurId });
        }
        catch (Exception)
        {
            // Le journal d'audit est une aide : la correction reste enregistrée (corrige_par) même s'il est indisponible
        }
    }
}
