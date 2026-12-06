using Cintre.App.Data;
using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

public static class RappelService
{
    // Commandes « Prêt » en attente depuis au moins joursMini jours.
    // Une commande déjà relancée depuis moins de joursMini jours (au moins 1) n'est pas reproposée.
    public static List<RappelCommande> ObtenirARelancer(int joursMini)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<RappelCommande>(
            @"SELECT x.*,
                     EXTRACT(DAY FROM (LOCALTIMESTAMP - x.pretdepuis))::int AS JoursAttente
              FROM (
                  SELECT c.id AS CommandeId,
                         c.numero_ticket AS Ticket,
                         cl.nom AS ClientNom,
                         cl.telephone AS ClientTelephone,
                         COALESCE((SELECT MAX(h.date_changement)
                                   FROM historique_statut h
                                   WHERE h.commande_id = c.id AND h.nouveau_statut = 'Pret'),
                                  c.date_depot) AS PretDepuis,
                         (c.montant_total - c.montant_paye) AS Reste
                  FROM commande c
                  JOIN client cl ON cl.id = c.client_id
                  WHERE c.statut = 'Pret'
                    AND NOT EXISTS (
                        SELECT 1 FROM notification n
                        WHERE n.commande_id = c.id
                          AND n.detail = 'Rappel'
                          AND n.date_envoi > LOCALTIMESTAMP - make_interval(days => GREATEST(@joursMini, 1)))
              ) x
              WHERE x.pretdepuis <= LOCALTIMESTAMP - make_interval(days => @joursMini)
              ORDER BY x.pretdepuis",
            new { joursMini }).ToList();
    }

    // Note dans le journal des notifications qu'un rappel WhatsApp a été ouvert pour cette commande.
    public static void EnregistrerRappel(int commandeId)
    {
        NotificationRepository.Enregistrer(new Notification
        {
            CommandeId = commandeId,
            Evenement = EvenementNotification.Pret,
            Canal = CanalNotification.WhatsApp,
            Statut = StatutNotification.Ouvert,
            Detail = "Rappel"
        });
    }
}