using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Belvian
public static class UtilisateurRepository
{
    // Comptes que l'utilisateur connecté peut modifier :
    // - SuperAdmin : tous
    // - Admin : les Caissiers et Opérateurs de son pressing
    private static string Portee => Session.EstSuperAdmin
        ? "TRUE"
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

    // Pressing d'un utilisateur ; vide pour un SuperAdmin
    public static Pressing? ObtenirPressingDeUtilisateur(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingleOrDefault<Pressing>(
            "SELECT p.* FROM pressing p JOIN utilisateur u ON u.pressing_id = p.id WHERE u.id = @id",
            new { id = utilisateurId });
    }

    // Pressings actifs, pour la liste de l'écran Utilisateurs (SuperAdmin)
    public static List<Pressing> ObtenirPressingsActifs()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<Pressing>("SELECT * FROM pressing WHERE actif ORDER BY nom").ToList();
    }

    // Pour protéger le dernier SuperAdmin
    public static int CompterSuperAdminsActifs()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>("SELECT COUNT(*) FROM utilisateur WHERE role = 'SuperAdmin' AND actif");
    }

    // pressingId vide = tous les pressings (SuperAdmin en mode Tous).
    // Un non SuperAdmin ne voit que son pressing, quoi qu'on demande.
    public static List<Utilisateur> ObtenirTous(int? pressingId)
    {
        if (!Session.EstSuperAdmin)
        {
            pressingId = Session.PressingCourantId;
            if (pressingId == null) return new List<Utilisateur>();
        }

        using var cx = DbConnectionFactory.Creer();
        return cx.Query<UtilisateurAffiche>(@"
            SELECT u.*, p.nom AS pressing_nom
            FROM utilisateur u
            LEFT JOIN pressing p ON p.id = u.pressing_id
                     WHERE (@p::int IS NULL OR u.pressing_id = @p::int)
              AND u.nom NOT LIKE 'Ancien employé #%'
            ORDER BY u.nom",
            new { p = pressingId }).Cast<Utilisateur>().ToList();
    }

    // Retourne l'identifiant créé. Le hash est déjà calculé par l'appelant.
    // Un login déjà pris lève une PostgresException (SqlState 23505), à traiter dans le ViewModel.
    public static int Ajouter(Utilisateur u)
    {
        if (!AuthService.PeutGererRole(u.Role))
            throw new UnauthorizedAccessException("Tu n'as pas le droit de créer ce rôle.");

        // Un SuperAdmin n'a pas de pressing ; un Admin crée toujours dans le sien
        if (u.Role == RoleUtilisateur.SuperAdmin)
            u.PressingId = null;
        else if (!Session.EstSuperAdmin)
            u.PressingId = Session.PressingCourantId;
        if (u.Role != RoleUtilisateur.SuperAdmin && u.PressingId == null)
            throw new InvalidOperationException("Choisis d'abord un pressing.");

        // Sans e-mail, un super administrateur ne pourrait pas récupérer son compte
        if (u.Role == RoleUtilisateur.SuperAdmin && !EmailValide(u.Email))
            throw new InvalidOperationException("L'adresse e-mail du super administrateur est obligatoire et doit être valide.");

        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(@"
            INSERT INTO utilisateur (nom, login, mot_de_passe_hash, role, actif, pressing_id, email)
            VALUES (@Nom, @Login, @MotDePasseHash, @Role, @Actif, @PressingId, @Email)
            RETURNING id",
            new
            {
                u.Nom,
                u.Login,
                u.MotDePasseHash,
                Role = u.Role.ToString(),
                u.Actif,
                u.PressingId,
                Email = string.IsNullOrWhiteSpace(u.Email) ? null : u.Email.Trim()
            });
    }

  public static bool EmailValide(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        try
        {
            var adresse = new System.Net.Mail.MailAddress(email.Trim());
            return adresse.Address == email.Trim();
        }
        catch (FormatException)
        {
            return false;
        }
    }
    // Vrai si un AUTRE super administrateur utilise déjà cette adresse (majuscules ignorées)
    public static bool EmailDejaUtilisePourSuperAdmin(string email, int idExclu = 0)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<bool>(@"
            SELECT EXISTS (SELECT 1 FROM utilisateur
                           WHERE role = 'SuperAdmin' AND id <> @idExclu
                             AND LOWER(email) = LOWER(@email))",
            new { email = email.Trim(), idExclu });
    }

    // Nom, rôle et (SuperAdmin seulement) pressing. Le login ne change jamais.
    // Nom, e-mail, rôle et (SuperAdmin seulement) pressing. Le login ne change jamais.
    public static void Modifier(Utilisateur u)
    {
        if (!AuthService.PeutGererRole(u.Role))
            throw new UnauthorizedAccessException("Tu n'as pas le droit d'attribuer ce rôle.");
        if (SansPortee) return;

        if (u.Role == RoleUtilisateur.SuperAdmin && !EmailValide(u.Email))
            throw new InvalidOperationException("L'adresse e-mail du super administrateur est obligatoire et doit être valide.");

        string? email = string.IsNullOrWhiteSpace(u.Email) ? null : u.Email.Trim();

        using var cx = DbConnectionFactory.Creer();

        if (Session.EstSuperAdmin)
        {
            int? pressing = u.Role == RoleUtilisateur.SuperAdmin ? null : u.PressingId;
            cx.Execute(
                "UPDATE utilisateur SET nom = @Nom, email = @Email, role = @Role, pressing_id = @PressingId WHERE id = @Id",
                new { u.Nom, Email = email, Role = u.Role.ToString(), PressingId = pressing, u.Id });
        }
        else
        {
            cx.Execute(
                $"UPDATE utilisateur SET nom = @Nom, email = @Email, role = @Role WHERE id = @Id AND {Portee}",
                new { u.Nom, Email = email, Role = u.Role.ToString(), u.Id, pressingCourant = Session.PressingCourantId });
        }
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
    // Pour la récupération et WhatsApp. Une valeur vide est enregistrée comme « pas de valeur ».
    public static void ModifierContacts(int id, string? telephone, string? email)
    {
        if (SansPortee) return;

        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            $"UPDATE utilisateur SET telephone = @tel, email = @mail WHERE id = @id AND {Portee}",
            new
            {
                id,
                tel = string.IsNullOrWhiteSpace(telephone) ? null : telephone.Trim(),
                mail = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
                pressingCourant = Session.PressingCourantId
            });
    }

    // Le compte devra changer son mot de passe (colonne doit_changer_mdp)
    public static void ForcerChangementMotDePasse(int id)
    {
        if (SansPortee) return;

        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            $"UPDATE utilisateur SET doit_changer_mdp = TRUE WHERE id = @id AND {Portee}",
            new { id, pressingCourant = Session.PressingCourantId });
    }

    // Remplace la suppression : le nom devient « Ancien employé #id », téléphone, e-mail et photo
    // sont vidés, le compte est désactivé. Les commandes et l'historique gardent leur lien avec l'id.
    // Retourne faux si le compte est hors de ta portée (rien n'est alors modifié).
    public static bool Anonymiser(int id)
    {
        if (SansPortee) return false;

        using var cx = DbConnectionFactory.Creer();
        using var tx = cx.BeginTransaction();

        var lignes = cx.Execute($@"
            UPDATE utilisateur
            SET nom = 'Ancien employé #' || id, telephone = NULL, email = NULL, actif = FALSE
            WHERE id = @id AND {Portee}",
            new { id, pressingCourant = Session.PressingCourantId }, tx);

        if (lignes == 0)
        {
            tx.Rollback();
            return false;
        }

        cx.Execute("UPDATE employe_profil SET photo = NULL WHERE utilisateur_id = @id", new { id }, tx);

        tx.Commit();
        AvatarService.Invalider(id);   // l'ancienne photo ne doit plus rester en cache
        return true;
    }
}