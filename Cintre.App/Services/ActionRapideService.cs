using Cintre.App.Data;
using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

// Propriétaire : Hugo (S2-28)
// Exécute les actions des boutons des messages système.
// Codes prévus : BASCULE_CONFIRMER, BASCULE_REFUSER, RECUPERATION_OUVRIR
public static class ActionRapideService
{
    public static void Executer(string codeAction, string charge)
    {
        if (string.IsNullOrWhiteSpace(codeAction)) return;

        switch (codeAction.Trim().ToUpperInvariant())
        {
            case "BASCULE_CONFIRMER":
                ConfirmerBascule(charge);
                break;

            case "BASCULE_REFUSER":
                RefuserBascule(charge);
                break;

            case "RECUPERATION_OUVRIR":
                // Ouverture de l'écran des demandes (géré côté UI)
                // On ne fait rien ici ; le ViewModel écoute ce code.
                break;

            default:
                System.Diagnostics.Debug.WriteLine($"ActionRapide inconnue : {codeAction}");
                break;
        }
    }

    private static void ConfirmerBascule(string charge)
    {
        if (!int.TryParse(charge, out int machineId)) return;

        // L'administrateur confirme que la machine reste allumée.
        // On écrit juste un événement + un toast.
        try
        {
            using var cx = DbConnectionFactory.Creer();
            cx.Execute(@"
                INSERT INTO evenement_cluster (type, machine, detail, epoch)
                VALUES ('ConfirmationHote', @nom, 'Admin a confirmé que la machine reste allumée', 
                        (SELECT COALESCE(valeur::int, 0) FROM parametre_systeme WHERE cle = 'epoch'))",
                new { nom = Environment.MachineName });

            ToastService.Succes("Confirmation enregistrée. Merci de laisser cette machine allumée.");
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Confirmation bascule", ex);
            ToastService.Erreur("Impossible d'enregistrer la confirmation.");
        }
    }

    private static void RefuserBascule(string charge)
    {
        if (!int.TryParse(charge, out int machineId)) return;

        try
        {
            // On met la machine en maintenance 24 h pour qu'elle ne soit plus candidate
            using var cx = DbConnectionFactory.Creer();
            cx.Execute(@"
                UPDATE machine
                SET maintenance_jusqua = NOW() + INTERVAL '24 hours',
                    eligible_hote = FALSE
                WHERE id = @id",
                new { id = machineId });

            cx.Execute(@"
                INSERT INTO evenement_cluster (type, machine, detail, epoch)
                VALUES ('RefusHote', @nom, 'Admin a refusé : machine en maintenance 24 h',
                        (SELECT COALESCE(valeur::int, 0) FROM parametre_systeme WHERE cle = 'epoch'))",
                new { nom = Environment.MachineName });

            ToastService.Info("Machine passée en maintenance 24 h. Une autre machine sera choisie.");
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Refus bascule", ex);
            ToastService.Erreur("Impossible d'enregistrer le refus.");
        }
    }
}