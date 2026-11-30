using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;
using Npgsql;

namespace Cintre.App.Data;

// Propriétaire : Valdez
public static class PressingRepository
{
    private const string Colonnes = "id, code, nom, adresse, telephone, actif, cree_le";

    // Code toujours comparé en majuscules, sans espaces autour
    private static string Normaliser(string? code) => (code ?? "").Trim().ToUpperInvariant();

    private static string? Vide(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();

    // ===== Lecture (la table pressing n'a pas de sécurité par ligne) =====

    public static List<Pressing> ObtenirTous(bool seulementActifs)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query<Pressing>(
            $@"SELECT {Colonnes} FROM pressing
               WHERE (@seulementActifs = FALSE OR actif)
               ORDER BY nom",
            new { seulementActifs }).ToList();
    }

    public static Pressing? ObtenirParId(int id)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingleOrDefault<Pressing>(
            $"SELECT {Colonnes} FROM pressing WHERE id = @id",
            new { id });
    }

    public static Pressing? ObtenirParCode(string code)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingleOrDefault<Pressing>(
            $"SELECT {Colonnes} FROM pressing WHERE code = @code",
            new { code = Normaliser(code) });
    }

    // sauf = identifiant ignoré (en modification, le pressing ne se compare pas à lui-même)
    public static bool CodeExiste(string code, int? sauf = null)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<bool>(
            @"SELECT EXISTS (SELECT 1 FROM pressing
                              WHERE code = @code AND (@sauf::int IS NULL OR id <> @sauf::int))",
            new { code = Normaliser(code), sauf });
    }

    public static int CompterActifs()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>("SELECT COUNT(*) FROM pressing WHERE actif");
    }

    // Pour l'affichage (la table utilisateur n'a pas de sécurité par ligne)
    public static int CompterUtilisateurs(int pressingId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM utilisateur WHERE pressing_id = @pressingId",
            new { pressingId });
    }

    // ===== Création =====

    // Crée le pressing, copie le catalogue du pressing modèle et, si "admin" est fourni, crée
    // son administrateur : le tout dans UNE transaction, donc tout ou rien.
    // Ce sont les seuls INSERT de l'application qui écrivent pressing_id explicitement.
    public static int Creer(Pressing p, int? copierCatalogueDepuis, Utilisateur? admin = null)
    {
        using var cx = DbConnectionFactory.CreerSuperAdmin();   // refuse tout non SuperAdmin
        using var tx = cx.BeginTransaction();
        try
        {
            int nouveau = cx.ExecuteScalar<int>(
                @"INSERT INTO pressing (code, nom, adresse, telephone)
                  VALUES (@code, @nom, @adresse, @telephone)
                  RETURNING id",
                new
                {
                    code = Normaliser(p.Code),
                    nom = (p.Nom ?? "").Trim(),
                    adresse = Vide(p.Adresse),
                    telephone = Vide(p.Telephone)
                }, tx);

            if (copierCatalogueDepuis != null)
                CopierCatalogue(cx, tx, nouveau, copierCatalogueDepuis.Value);

            // Nom, adresse et téléphone du nouveau pressing (écrasent ceux copiés du modèle)
            EcrireParametre(cx, tx, nouveau, "nom_pressing", (p.Nom ?? "").Trim());
            EcrireParametre(cx, tx, nouveau, "adresse", Vide(p.Adresse) ?? "");
            EcrireParametre(cx, tx, nouveau, "telephone", Vide(p.Telephone) ?? "");

            if (admin != null)
            {
                cx.Execute(
                    @"INSERT INTO utilisateur (nom, login, mot_de_passe_hash, role, actif, pressing_id)
                      VALUES (@nom, @login, @hash, @role, TRUE, @pressing)",
                    new
                    {
                        nom = admin.Nom,
                        login = admin.Login,
                        hash = admin.MotDePasseHash,
                        role = RoleUtilisateur.Admin.ToString(),
                        pressing = nouveau
                    }, tx);
            }

            tx.Commit();
            return nouveau;
        }
        catch (PostgresException ex) when (ex.SqlState == "23505")
        {
            // Doublon détecté par la base : la transaction est annulée à la sortie du using
            var contrainte = ex.ConstraintName ?? "";
            if (contrainte.Contains("login"))
                throw new InvalidOperationException("Cet identifiant est déjà utilisé.");
            if (contrainte.Contains("code"))
                throw new InvalidOperationException("Ce code est déjà utilisé par un autre pressing.");
            throw new InvalidOperationException("Une valeur existe déjà : " + ex.MessageText);
        }
    }

    // @new = nouveau pressing, @source = pressing modèle
    private static void CopierCatalogue(NpgsqlConnection cx, NpgsqlTransaction tx, int nouveau, int source)
    {
        var p = new { @new = nouveau, source };

        cx.Execute(
            @"INSERT INTO service (pressing_id, nom, description, actif)
              SELECT @new, nom, description, actif FROM service WHERE pressing_id = @source", p, tx);

        cx.Execute(
            @"INSERT INTO type_vetement (pressing_id, nom)
              SELECT @new, nom FROM type_vetement WHERE pressing_id = @source", p, tx);

        cx.Execute(
            @"INSERT INTO tarif (pressing_id, service_id, type_vetement_id, prix)
              SELECT @new, sn.id, tn.id, t.prix FROM tarif t
              JOIN service so ON so.id = t.service_id
              JOIN type_vetement vo ON vo.id = t.type_vetement_id
              JOIN service sn ON sn.nom = so.nom AND sn.pressing_id = @new
              JOIN type_vetement tn ON tn.nom = vo.nom AND tn.pressing_id = @new
              WHERE t.pressing_id = @source", p, tx);

        cx.Execute(
            @"INSERT INTO parametre (pressing_id, cle, valeur)
              SELECT @new, cle, valeur FROM parametre WHERE pressing_id = @source", p, tx);
    }

    // Écrit un paramètre du pressing, qu'il existe déjà ou non
    private static void EcrireParametre(NpgsqlConnection cx, NpgsqlTransaction tx, int pressingId, string cle, string valeur)
    {
        cx.Execute(
            @"INSERT INTO parametre (pressing_id, cle, valeur) VALUES (@pressingId, @cle, @valeur)
              ON CONFLICT (pressing_id, cle) DO UPDATE SET valeur = EXCLUDED.valeur",
            new { pressingId, cle, valeur }, tx);
    }

    // ===== Modification =====

    // Nom, adresse, téléphone : jamais le code
    public static void Modifier(Pressing p) => ModifierIdentite(p.Id, p.Nom, p.Adresse ?? "", p.Telephone ?? "");

    // SuperAdmin, ou Admin pour son propre pressing seulement (écran Paramètres, T58)
    public static void ModifierIdentite(int id, string nom, string adresse, string telephone)
    {
        bool autorise = Session.EstSuperAdmin || (Session.EstAdmin && Session.PressingCourantId == id);
        if (!autorise)
            throw new UnauthorizedAccessException("Tu ne peux modifier que ton propre pressing.");

        using var cx = DbConnectionFactory.Creer();
        int lignes = cx.Execute(
            "UPDATE pressing SET nom = @nom, adresse = @adresse, telephone = @telephone WHERE id = @id",
            new { id, nom = (nom ?? "").Trim(), adresse = Vide(adresse), telephone = Vide(telephone) });

        if (lignes == 0)
            throw new InvalidOperationException("Pressing introuvable.");
    }

    // On ne supprime jamais un pressing : on le désactive
    public static void ChangerActif(int id, bool actif)
    {
        if (!Session.EstSuperAdmin)
            throw new UnauthorizedAccessException("Opération réservée au SuperAdmin.");

        using var cx = DbConnectionFactory.Creer();
        cx.Execute("UPDATE pressing SET actif = @actif WHERE id = @id", new { id, actif });
    }
}