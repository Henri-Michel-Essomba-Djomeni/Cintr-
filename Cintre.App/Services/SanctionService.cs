using Cintre.App.Data;
namespace Cintre.App.Services;

// Propriétaire : Belvian (S2-36)
// Au 3e « mot de passe oublié » utilisé en 30 jours, crée une sanction « Proposée ».
// L'application propose, l'humain décide : rien n'est jamais déduit automatiquement.
public static class SanctionService
{
    public const int OublisPourSanction = 3;   // oublis sur les 30 derniers jours

    // Appelé juste après qu'un mot de passe a été changé avec un code (ValiderCode réussi).
    // Ne lève jamais d'exception : une panne ici ne doit pas empêcher de récupérer son compte.
    public static void EvaluerApresRecuperation(int utilisateurId)
    {
        try
        {
            var oublis = RecuperationService.CompterOublisSur30Jours(utilisateurId);
            if (oublis < OublisPourSanction) return;

            // Une proposition déjà en attente ? On n'en crée pas une deuxième
            if (SanctionRepository.AUnePropositionEnCours(utilisateurId)) return;

            var pressingId = SanctionRepository.ObtenirPressingDe(utilisateurId);
            if (pressingId == null) return;

            // Réglage « Sanction après 3 oublis ». Tant qu'il n'est pas branché dans l'écran
            // Paramètres, LireReglage retourne désactivé : la sanction est créée avec un montant de 0.
            var (actif, montant) = SanctionRepository.LireReglage(pressingId.Value);
            var montantPropose = actif ? montant : 0m;

            SanctionRepository.Creer(utilisateurId, pressingId.Value, montantPropose);

            AuditService.JournaliserPour(pressingId, null, "Système", "SanctionProposee", "Utilisateur", utilisateurId.ToString(), new { montant = montantPropose });
            // TODO messagerie : prévenir l'administrateur (ChatService.EnvoyerSysteme)
            //   quand S2-07 sera fusionné. En attendant, la sanction apparaît dans la
            //   liste « À décider » de l'onglet Sanctions de UtilisateursView (S2-37).
        }
        catch
        {
            // silencieux, comme convenu : l'employé doit pouvoir changer son mot de passe quoi qu'il arrive
        }
    }
}