using System.Data;
using Dapper;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.Data;

// Propriétaire : Belvian (S2-36)
public static class SanctionRepository
{
    // ⚠ IMPORTANT : ouvre Data/RecuperationRepository.cs et compare sa méthode Ouvrir()
    // (au début du fichier) avec celle-ci. Si elles sont différentes, remplace la mienne
    // par la sienne (et reprends aussi ses using du haut). C'est la même fabrique de connexion.
    private static IDbConnection Ouvrir()
  => Session.UtilisateurCourant == null
      ? DbConnectionFactory.CreerSuperAdmin()
      : DbConnectionFactory.Creer();

    // Crée une sanction « Proposée ». Retourne l'id de la ligne créée.
    public static int Creer(int utilisateurId, int pressingId, decimal montant, string motif = "MotDePasseOublie3Fois")
    {
        using var cx = Ouvrir();
        return cx.ExecuteScalar<int>(@"
            INSERT INTO sanction (pressing_id, utilisateur_id, motif, montant, statut)
            VALUES (@pressingId, @utilisateurId, @motif, @montant, 'Proposee')
            RETURNING id",
            new { pressingId, utilisateurId, motif, montant });
    }

    // Le pressing d'une personne : la sanction est enregistrée dans son pressing
    public static int? ObtenirPressingDe(int utilisateurId)
    {
        using var cx = Ouvrir();
        return cx.ExecuteScalar<int?>(
            "SELECT pressing_id FROM utilisateur WHERE id = @id", new { id = utilisateurId });
    }

    // Toutes les sanctions d'une personne, la plus récente d'abord
    public static List<Sanction> ObtenirParUtilisateur(int id)
    {
        using var cx = Ouvrir();
        return cx.Query<Sanction>(@"
            SELECT id AS Id, pressing_id AS PressingId, utilisateur_id AS UtilisateurId,
                   motif AS Motif, montant AS Montant, statut AS Statut,
                   creee_le AS CreeeLe, decidee_par AS DecideePar, decidee_le AS DecideeLe,
                   commentaire AS Commentaire
            FROM sanction
            WHERE utilisateur_id = @id
            ORDER BY creee_le DESC", new { id }).ToList();
    }

    // Liste « À décider » : servira à l'onglet Sanctions de S2-37.
    // ⚠ Si le nom de la colonne du nom n'est pas « nom » dans ta table utilisateur
    // (regarde la requête de ObtenirParLogin dans UtilisateurRepository.cs), corrige le COALESCE.
    public static List<Sanction> ObtenirProposees()
    {
        using var cx = Ouvrir();
        return cx.Query<Sanction>(@"
            SELECT s.id AS Id, s.pressing_id AS PressingId, s.utilisateur_id AS UtilisateurId,
                   s.motif AS Motif, s.montant AS Montant, s.statut AS Statut,
                   s.creee_le AS CreeeLe, s.decidee_par AS DecideePar, s.decidee_le AS DecideeLe,
                   s.commentaire AS Commentaire,
                   COALESCE(u.nom, '') AS NomUtilisateur
            FROM sanction s
            LEFT JOIN utilisateur u ON u.id = s.utilisateur_id
            WHERE s.statut = 'Proposee'
            ORDER BY s.creee_le DESC").ToList();
    }

    // Vrai si une sanction « Proposée » attend déjà une décision pour cette personne
    public static bool AUnePropositionEnCours(int utilisateurId)
    {
        using var cx = Ouvrir();
        var nombre = cx.ExecuteScalar<int>(@"
            SELECT COUNT(*) FROM sanction
            WHERE utilisateur_id = @utilisateurId AND statut = 'Proposee'",
            new { utilisateurId });
        return nombre > 0;
    }

    // L'administrateur (ou le super administrateur) valide ou annule, avec un commentaire.
    // TODO S2-37 : remplir decidee_par avec l'utilisateur connecté au moment du clic
    // (je te donnerai la ligne quand tu m'auras montré comment AuthService expose l'utilisateur courant).
    // L'administrateur (ou le super administrateur) valide ou annule, avec un commentaire.
    // On enregistre qui a décidé. Une sanction déjà décidée ne peut plus changer.
    public static void Decider(int id, bool valider, string commentaire)
    {
        var decideur = Session.UtilisateurCourant?.Id;

        using var cx = Ouvrir();
        cx.Execute(@"
            UPDATE sanction
            SET statut = @statut,
                decidee_par = @decideePar,
                decidee_le = NOW(),
                commentaire = @commentaire
            WHERE id = @id AND statut = 'Proposee'",
            new { id, statut = valider ? "Validee" : "Annulee", decideePar = decideur, commentaire });
    }

    // Lit le réglage « Sanction après 3 oublis » (table parametre).
    // Si la lecture échoue ou que rien n'est réglé : désactivé, montant 0.
    // Le réglage sera branché dans l'écran Paramètres quand Essomba aura validé l'emplacement.
    public static (bool actif, decimal montant) LireReglage(int pressingId)
    {
        try
        {
            using var cx = Ouvrir();
            var actif = cx.ExecuteScalar<string?>(
                "SELECT valeur FROM parametre WHERE pressing_id = @pressingId AND cle = 'sanction_mdp_actif'",
                new { pressingId });
            var montant = cx.ExecuteScalar<string?>(
                "SELECT valeur FROM parametre WHERE pressing_id = @pressingId AND cle = 'sanction_mdp_montant'",
                new { pressingId });

            return (string.Equals(actif, "oui", StringComparison.OrdinalIgnoreCase),
                    decimal.TryParse(montant, out var m) ? m : 0m);
        }
        catch
        {
            return (false, 0m);   // réglage absent ou table différente : désactivé
        }
    }
}