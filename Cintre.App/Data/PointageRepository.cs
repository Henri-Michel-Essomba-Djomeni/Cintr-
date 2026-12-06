using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Raïssa (S2-41, S2-42). La sécurité par ligne limite les lectures au pressing courant.
public static class PointageRepository
{
    // Dernier pointage d'un employé (le plus récent), ou vide s'il n'a jamais pointé
    public static PointageLigne? ObtenirDernier(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<PointageLigne>(
            @"SELECT id, utilisateur_id, arrivee, depart, mode
              FROM pointage WHERE utilisateur_id = @utilisateurId
              ORDER BY arrivee DESC LIMIT 1",
            new { utilisateurId });
    }

    public static void Corriger(int id, DateTime arrivee, DateTime? depart, int auteurId) => throw new NotImplementedException();
}
