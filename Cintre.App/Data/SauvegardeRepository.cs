using Dapper;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.Data;

// Historique des sauvegardes (table globale « sauvegarde », sans pressing)
public static class SauvegardeRepository
{
    // Enregistre une ligne d'historique et retourne son numéro.
    // cree_le n'est pas envoyé : c'est l'horloge du serveur de base qui date la ligne,
    // ainsi toutes les machines affichent la même heure.
    public static int Ajouter(Sauvegarde s)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(@"
            INSERT INTO sauvegarde (fichier, taille_octets, type, cree_par, machine, copies_vers, statut, detail)
            VALUES (@Fichier, @TailleOctets, @Type, @CreePar, @Machine, @CopiesVers, @Statut, @Detail)
            RETURNING id", s);
    }

    // Les plus récentes d'abord
    public static List<Sauvegarde> ObtenirToutes()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<Sauvegarde>(@"
            SELECT id, fichier, taille_octets, type, cree_le, cree_par, machine, copies_vers, statut, detail
            FROM sauvegarde
            ORDER BY cree_le DESC, id DESC").ToList();
    }
}