using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Raïssa
// Le journal des envois. pressing_id se remplit tout seul (valeur par défaut de la base) :
// aucun INSERT ne le cite, et la sécurité par ligne ne montre que les lignes du pressing courant.
public static class NotificationRepository
{
    // Insère une ligne et retourne son id
    public static int Enregistrer(Notification n)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(
            @"INSERT INTO notification (commande_id, evenement, canal, statut, detail, utilisateur_id)
              VALUES (@CommandeId, @Evenement, @Canal, @Statut, @Detail, @UtilisateurId)
              RETURNING id",
            new
            {
                n.CommandeId,
                Evenement = n.Evenement.ToString(),
                Canal = n.Canal.ToString(),
                Statut = n.Statut.ToString(),
                Detail = Couper(n.Detail, 300),   // la colonne est limitée à 300 caractères
                n.UtilisateurId
            });
    }

    // Les plus récentes d'abord
    public static List<Notification> ObtenirParCommande(int commandeId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<Notification>(
            @"SELECT * FROM notification
              WHERE commande_id = @commandeId
              ORDER BY date_envoi DESC, id DESC",
            new { commandeId }).ToList();
    }

    // Vrai s'il existe une ligne Envoye ou Ouvert (un Echec ne compte pas : on peut réessayer)
    public static bool ADejaEteEnvoyee(int commandeId, EvenementNotification evenement, CanalNotification canal)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<bool>(
            @"SELECT EXISTS (
                SELECT 1 FROM notification
                WHERE commande_id = @commandeId AND evenement = @evenement AND canal = @canal
                  AND statut IN ('Envoye', 'Ouvert'))",
            new { commandeId, evenement = evenement.ToString(), canal = canal.ToString() });
    }

    private static string? Couper(string? texte, int max) =>
        texte is null || texte.Length <= max ? texte : texte[..max];
}
