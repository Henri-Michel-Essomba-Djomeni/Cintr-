using System.Data;
using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Belvian (S2-32, S2-33, S2-34)
// Table demande_recuperation : pas de sécurité par ligne (elle est lue avant la connexion),
// donc le code filtre lui-même par pressing.
public static class RecuperationRepository
{
    // La connexion normale suffit, même avant qu'un utilisateur soit connecté
    // (comme UtilisateurRepository.ObtenirParLogin).
    private static IDbConnection Ouvrir() => DbConnectionFactory.Creer();

    public static Utilisateur? ObtenirUtilisateur(int id)
    {
        using var cx = Ouvrir();
        return cx.QuerySingleOrDefault<Utilisateur>(
            "SELECT * FROM utilisateur WHERE id = @id", new { id });
    }

    public static DemandeRecuperation? ObtenirParId(int id)
    {
        using var cx = Ouvrir();
        return cx.QuerySingleOrDefault<DemandeRecuperation>(
            "SELECT * FROM demande_recuperation WHERE id = @id", new { id });
    }

    // La demande dont le code a été généré et qui n'est pas terminée
    public static DemandeRecuperation? ObtenirCodeActif(int utilisateurId)
    {
        using var cx = Ouvrir();
        return cx.QueryFirstOrDefault<DemandeRecuperation>(@"
            SELECT * FROM demande_recuperation
            WHERE utilisateur_id = @utilisateurId AND statut = 'CodeGenere'
            ORDER BY demandee_le DESC
            LIMIT 1", new { utilisateurId });
    }

    // Une nouvelle demande annule les anciennes (une seule demande ouverte à la fois)
    public static void AnnulerDemandesEnCours(int utilisateurId)
    {
        using var cx = Ouvrir();
        cx.Execute(@"
            UPDATE demande_recuperation SET statut = 'Annulee'
            WHERE utilisateur_id = @utilisateurId AND statut IN ('Ouverte', 'CodeGenere')",
            new { utilisateurId });
    }

    public static int CreerDemande(int utilisateurId, int? pressingId)
    {
        using var cx = Ouvrir();
        return cx.ExecuteScalar<int>(@"
            INSERT INTO demande_recuperation (utilisateur_id, pressing_id)
            VALUES (@utilisateurId, @pressingId)
            RETURNING id", new { utilisateurId, pressingId });
    }

    // Les dates utilisent l'heure du serveur de base (NOW()), pas celle du PC : tous les PC sont d'accord
    public static bool EnregistrerCode(int demandeId, string codeHash, int generePar, int minutes)
    {
        using var cx = Ouvrir();
        return cx.Execute(@"
            UPDATE demande_recuperation
            SET statut = 'CodeGenere', code_hash = @codeHash,
                code_genere_le = NOW(), code_expire_le = NOW() + (@minutes * INTERVAL '1 minute'),
                genere_par = @generePar, identite_verifiee = TRUE, essais = 0
            WHERE id = @demandeId AND statut IN ('Ouverte', 'CodeGenere')",
            new { demandeId, codeHash, generePar, minutes }) > 0;
    }

    public static bool CodeExpire(int demandeId)
    {
        using var cx = Ouvrir();
        return cx.ExecuteScalar<bool>(@"
            SELECT COALESCE(code_expire_le < NOW(), TRUE)
            FROM demande_recuperation WHERE id = @demandeId", new { demandeId });
    }

    public static void ChangerStatut(int demandeId, string statut)
    {
        using var cx = Ouvrir();
        cx.Execute("UPDATE demande_recuperation SET statut = @statut WHERE id = @demandeId",
            new { demandeId, statut });
    }

    // Retourne le nombre d'essais après celui-ci
    public static int AjouterEssai(int demandeId)
    {
        using var cx = Ouvrir();
        return cx.ExecuteScalar<int>(@"
            UPDATE demande_recuperation SET essais = essais + 1
            WHERE id = @demandeId RETURNING essais", new { demandeId });
    }

    // Une seule transaction : le code est consommé ET le mot de passe change, ou rien ne change.
    // La condition sur le statut empêche d'utiliser deux fois le même code.
    public static bool ConsommerEtChangerMotDePasse(int demandeId, int utilisateurId, string nouveauHash)
    {
        using var cx = Ouvrir();
        using var tx = cx.BeginTransaction();

        var lignes = cx.Execute(@"
            UPDATE demande_recuperation SET statut = 'Utilisee', utilisee_le = NOW()
            WHERE id = @demandeId AND statut = 'CodeGenere' AND code_expire_le > NOW()",
            new { demandeId }, tx);

        if (lignes == 0)
        {
            tx.Rollback();
            return false;
        }

        // Un compte récupéré est aussi déverrouillé
        cx.Execute(@"
            UPDATE utilisateur
            SET mot_de_passe_hash = @nouveauHash, doit_changer_mdp = FALSE,
                tentatives_echec = 0, verrouille_jusqua = NULL
            WHERE id = @utilisateurId",
            new { nouveauHash, utilisateurId }, tx);

        tx.Commit();
        return true;
    }

    // Les demandes en cours : on marque d'abord comme expirées celles dont le code est périmé
    private static void ExpirerLesCodesPerimes(IDbConnection cx)
    {
        cx.Execute(@"
            UPDATE demande_recuperation SET statut = 'Expiree'
            WHERE statut = 'CodeGenere' AND code_expire_le < NOW()");
    }

    // Pour un administrateur : les employés de son pressing
    public static List<DemandeRecuperation> ObtenirOuvertesPourAdmin(int pressingId)
    {
        using var cx = Ouvrir();
        ExpirerLesCodesPerimes(cx);
        return cx.Query<DemandeRecuperation>(@"
            SELECT d.*, u.nom AS utilisateur_nom, u.telephone AS utilisateur_telephone
            FROM demande_recuperation d
            JOIN utilisateur u ON u.id = d.utilisateur_id
            WHERE d.statut IN ('Ouverte', 'CodeGenere') AND u.actif
              AND u.pressing_id = @pressingId AND u.role IN ('Caissier', 'Operateur')
            ORDER BY d.demandee_le", new { pressingId }).ToList();
    }

    // Pour le super administrateur : les administrateurs de tous les pressings
    public static List<DemandeRecuperation> ObtenirOuvertesPourSuperAdmin()
    {
        using var cx = Ouvrir();
        ExpirerLesCodesPerimes(cx);
        return cx.Query<DemandeRecuperation>(@"
            SELECT d.*, u.nom AS utilisateur_nom, u.telephone AS utilisateur_telephone
            FROM demande_recuperation d
            JOIN utilisateur u ON u.id = d.utilisateur_id
            WHERE d.statut IN ('Ouverte', 'CodeGenere') AND u.actif AND u.role = 'Admin'
            ORDER BY d.demandee_le").ToList();
    }

    public static int CompterUtilisees30Jours(int utilisateurId)
    {
        using var cx = Ouvrir();
        return cx.ExecuteScalar<int>(@"
            SELECT COUNT(*) FROM demande_recuperation
            WHERE utilisateur_id = @utilisateurId AND statut = 'Utilisee'
              AND utilisee_le >= NOW() - INTERVAL '30 days'", new { utilisateurId });
    }

    // Secondes avant l'expiration du code (heure du serveur), ou null s'il n'y a pas de code actif
    public static int? SecondesRestantes(int utilisateurId)
    {
        using var cx = Ouvrir();
        return cx.ExecuteScalar<int?>(@"
            SELECT EXTRACT(EPOCH FROM (code_expire_le - NOW()))::int
            FROM demande_recuperation
            WHERE utilisateur_id = @utilisateurId AND statut = 'CodeGenere'
            ORDER BY demandee_le DESC LIMIT 1", new { utilisateurId });
    }

    // Refuse une demande encore en cours. Retourne faux si elle n'est plus ouverte.
    public static bool Refuser(int demandeId)
    {
        using var cx = Ouvrir();
        return cx.Execute(@"
            UPDATE demande_recuperation SET statut = 'Refusee'
            WHERE id = @demandeId AND statut IN ('Ouverte', 'CodeGenere')",
            new { demandeId }) > 0;
    }

    // Qui prévenir : les administrateurs actifs du pressing de l'employé,
    // ou les super administrateurs quand c'est un administrateur qui a oublié son mot de passe
    public static List<int> ObtenirDestinataires(Utilisateur demandeur)
    {
        using var cx = Ouvrir();

        if (demandeur.Role == RoleUtilisateur.Admin)
            return cx.Query<int>(
                "SELECT id FROM utilisateur WHERE actif AND role = 'SuperAdmin'").ToList();

        return cx.Query<int>(@"
            SELECT id FROM utilisateur
            WHERE actif AND role = 'Admin' AND pressing_id = @pressingId",
            new { pressingId = demandeur.PressingId }).ToList();
    }
}