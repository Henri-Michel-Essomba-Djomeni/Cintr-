using Cintre.App.Data;
using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

// Propriétaire : Hugo (S2-28)
// Envoie un message système à l'administrateur du pressing de la machine
// choisie comme nouvel hôte, avec deux boutons d'action rapide.
public static class BasculeNotificationService
{
    public static void NotifierPromotion(Machine machine, int epoch)
    {
        if (machine == null) return;

        // On cherche le (ou les) Admin du pressing de la machine.
        // Si la machine n'a pas de pressing, on prévient tous les SuperAdmin.
        var destinataires = TrouverAdmins(machine.PressingId);

        if (destinataires.Count == 0)
        {
            System.Diagnostics.Debug.WriteLine($"Bascule : aucun administrateur trouvé pour la machine {machine.Nom}");
            return;
        }

        string contenu =
            $"Cette machine ({machine.Nom}) devient l'hôte de la base (epoch {epoch}). " +
            "Elle doit rester allumée.";

        var actions = new List<ActionRapide>
        {
            new()
            {
                Libelle = "Je confirme, la machine reste allumée",
                Code    = "BASCULE_CONFIRMER",
                Charge  = machine.Id.ToString()
            },
            new()
            {
                Libelle = "Je ne peux pas",
                Code    = "BASCULE_REFUSER",
                Charge  = machine.Id.ToString()
            }
        };

        ChatService.EnvoyerSysteme(
            destinataires,
            contenu,
            TypeMessage.Action,
            refType: "Machine",
            refId:   machine.Id.ToString(),
            actions: actions);

        // Trace dans l'audit (sans donnée sensible)
        AuditService.Journaliser(
            ActionsAudit.Bascule,
            entite:   "Machine",
            entiteId: machine.Id.ToString(),
            details:  new { machine = machine.Nom, epoch });
    }

    private static List<int> TrouverAdmins(int? pressingId)
    {
        using var cx = DbConnectionFactory.CreerSysteme();

        if (pressingId.HasValue)
        {
            // Admins du pressing + SuperAdmins
            return cx.Query<int>(@"
                SELECT id FROM utilisateur
                WHERE actif = TRUE
                  AND (
                        (role = 'Admin' AND pressing_id = @p)
                     OR  role = 'SuperAdmin'
                  )",
                new { p = pressingId.Value }).ToList();
        }

        // Machine sans pressing : seulement les SuperAdmin
        return cx.Query<int>(@"
            SELECT id FROM utilisateur
            WHERE actif = TRUE AND role = 'SuperAdmin'").ToList();
    }
}