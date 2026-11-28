using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Belvian
public static class UtilisateurRepository
{
    // Condition ajoutée aux requêtes qui visent un autre compte :
    // - SuperAdmin : tous les Admin, Caissiers et Opérateurs de tous les pressings
    // - Admin : uniquement les Caissiers et Opérateurs de son pressing
    private static string Portee => Session.EstSuperAdmin
        ? "role IN ('Admin','Caissier','Operateur')"
        : "pressing_id = @pressingCourant AND role IN ('Caissier','Operateur')";

    // Un non SuperAdmin sans pressing courant ne doit rien voir ni rien modifier
    private static bool SansPortee => !Session.EstSuperAdmin && Session.PressingCourantId == null;

    // La connexion lit l'utilisateur avant de connaître son pressing : pas de filtre ici
    public static Utilisateur? ObtenirParLogin(string login)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingleOrDefault<Utilisateur>(
            "SELECT * FROM utilisateur WHERE login = @login",
            new { login });
    }

    // Charge le pressing d'un utilisateur (null pour un SuperAdmin, qui n'a pas de pressing)
    public static Pressing? ObtenirPressingDeUtilisateur(Utilisateur u)
    {
        if (u.PressingId == null) return null;

        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingleOrDefault<Pressing>(
            "SELECT * FROM pressing WHERE id = @id",
            new { id = u.PressingId });
    }

    // Utilisateurs visibles, actifs ou non
    public static List<Utilisateur> ObtenirTous()
    {
        using var cx = DbConnectionFactory.Creer();

        if (Session.EstSuperAdmin)
            return cx.Query<Utilisateur>("SELECT * FROM utilisateur ORDER BY nom").ToList();

        if (SansPortee) return new List<Utilisateur>();

        return cx.Query<Utilisateur>(
            "SELECT * FROM utilisateur WHERE pressing_id = @pressingCourant ORDER BY nom",
            new { pressingCourant = Session.PressingCourantId }).ToList();
    }

    // Retourne l'identifiant créé. Le hash est déjà calculé par l'appelant.
    // Un login déjà pris lève une PostgresException (SqlState 23505), à traiter dans le ViewModel.
    public static int Ajouter(Utilisateur u)
    {
        if (!AuthService.PeutGererRole(u.Role))
            throw new UnauthorizedAccessException("Tu n'as pas le droit de créer ce rôle.");

        // Un Admin crée toujours dans son propre pressing ; le SuperAdmin peut en désigner un
        if (!Session.EstSuperAdmin)
            u.PressingId = Session.PressingCourantId;
        else
            u.PressingId ??= Session.PressingCourantId;

        if (u.PressingId == null)
            throw new InvalidOperationException("Choisis d'abord un pressing.");

        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(@"
            INSERT INTO utilisateur (nom, login, mot_de_passe_hash, role, actif, pressing_id)
            VALUES (@Nom, @Login, @MotDePasseHash, @Role, @Actif, @PressingId)
            RETURNING id",
            new { u.Nom, u.Login, u.MotDePasseHash, Role = u.Role.ToString(), u.Actif, u.PressingId });
    }

    // Seuls le nom et le rôle changent
    public static void Modifier(Utilisateur u)
    {
        if (!AuthService.PeutGererRole(u.Role))
            throw new UnauthorizedAccessException("Tu n'as pas le droit d'attribuer ce rôle.");
        if (SansPortee) return;

        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            $"UPDATE utilisateur SET nom = @Nom, role = @Role WHERE id = @Id AND {Portee}",
            new { u.Nom, Role = u.Role.ToString(), u.Id, pressingCourant = Session.PressingCourantId });
    }

    public static void ChangerEtat(int id, bool actif)
    {
        if (SansPortee) return;

        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            $"UPDATE utilisateur SET actif = @actif WHERE id = @id AND {Portee}",
            new { id, actif, pressingCourant = Session.PressingCourantId });
    }

    // Son propre mot de passe : toujours permis. Celui d'un autre : seulement dans la portée.
    public static void ChangerMotDePasse(int id, string hash)
    {
        using var cx = DbConnectionFactory.Creer();

        if (id == Session.UtilisateurCourant?.Id)
        {
            cx.Execute("UPDATE utilisateur SET mot_de_passe_hash = @hash WHERE id = @id", new { id, hash });
            return;
        }

        if (SansPortee) return;
        cx.Execute(
            $"UPDATE utilisateur SET mot_de_passe_hash = @hash WHERE id = @id AND {Portee}",
            new { id, hash, pressingCourant = Session.PressingCourantId });
    }
}