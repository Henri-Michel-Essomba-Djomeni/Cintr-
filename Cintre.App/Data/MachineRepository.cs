using Dapper;
using Cintre.App.Models;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Data;

// Propriétaire : Valdez
// Registre des postes connectés au cluster (table globale « machine », sans RLS par pressing)
public static class MachineRepository
{
    private const string SelectMachine =
        @"SELECT id, nom, adresse, pressing_id, role_actuel, eligible_hote, priorite,
                 derniere_vue, lsn, retard_octets, dernier_backup, version_app, maintenance_jusqua,
                 (derniere_vue IS NOT NULL AND derniere_vue > NOW() - INTERVAL '20 seconds') AS en_ligne
          FROM machine";

    // Lit toutes les machines et calcule en base si chacune a répondu il y a moins de 20 secondes
    public static List<Machine> ObtenirToutes()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<Machine>(SelectMachine + " ORDER BY priorite, nom").ToList();
    }

    // Crée ou rafraîchit la présence d'un poste sans écraser son rôle, son éligibilité ni sa priorité
    public static void EnregistrerBattement(string nom, string adresse, string? versionApp)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            @"INSERT INTO machine (nom, adresse, version_app, derniere_vue)
              VALUES (@nom, @adresse, @versionApp, NOW())
              ON CONFLICT (adresse) DO UPDATE
              SET nom = EXCLUDED.nom,
                  version_app = EXCLUDED.version_app,
                  derniere_vue = NOW()",
            new
            {
                nom = Couper(nom, 80) ?? "",
                adresse = Couper(adresse, 60) ?? "",
                versionApp = Couper(versionApp, 20)
            });
    }

    public static void DefinirEligibilite(int id, bool eligible, int priorite)
    {
        if (!Session.EstSuperAdmin)
            throw new UnauthorizedAccessException("Seul un SuperAdmin peut modifier l'éligibilité d'une machine.");

        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            "UPDATE machine SET eligible_hote = @eligible, priorite = @priorite WHERE id = @id",
            new { id, eligible, priorite });
    }

    public static void MettreEnMaintenance(int id, DateTime jusqua)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            "UPDATE machine SET maintenance_jusqua = @jusqua WHERE id = @id",
            // Colonne TIMESTAMP sans fuseau : on retire le DateTimeKind pour Npgsql
            new { id, jusqua = DateTime.SpecifyKind(jusqua, DateTimeKind.Unspecified) });
    }

    public static void SortirDeMaintenance(int id)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute("UPDATE machine SET maintenance_jusqua = NULL WHERE id = @id", new { id });
    }

    public static void MajRole(int id, string role)
    {
        if (role is not ("Principale" or "Secours" or "Client"))
            throw new ArgumentException("Rôle invalide : attendu Principale, Secours ou Client.", nameof(role));

        using var cx = DbConnectionFactory.Creer();
        cx.Execute("UPDATE machine SET role_actuel = @role WHERE id = @id", new { id, role });
    }

    // Lit les derniers événements du cluster, plus récents d'abord (table globale sans RLS)
    public static List<LigneJournalCluster> ObtenirDerniersEvenements(int limite = 20)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<LigneJournalCluster>(
            @"SELECT TO_CHAR(cree_le, 'HH24:MI') AS heure,
                     COALESCE(NULLIF(TRIM(detail), ''), NULLIF(machine || ' · ' || type, ''), type) AS texte
              FROM evenement_cluster
              ORDER BY cree_le DESC, id DESC
              LIMIT @limite",
            new { limite = Math.Max(1, limite) }).ToList();
    }

    private static string? Couper(string? texte, int max) =>
        texte is null || texte.Length <= max ? texte : texte[..max];
}
