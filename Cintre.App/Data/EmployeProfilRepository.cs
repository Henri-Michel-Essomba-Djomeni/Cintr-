using System.Security.Cryptography;
using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Raïssa (S2-39)
// La table employe_profil n'a pas de pressing_id : le pressing se lit dans la table utilisateur.
// Règle d'accès : on lit/écrit son propre profil ; un Admin ceux de SON pressing ; un SuperAdmin tous.
// La photo est une donnée personnelle : elle n'est JAMAIS écrite dans un journal ni un message d'erreur.
public static class EmployeProfilRepository
{
    // Fragment SQL « cet utilisateur est dans ma portée » (u = table utilisateur)
    private const string Portee =
        "(@moi = u.id OR @super OR (@admin AND u.pressing_id = @pc::int))";

    private static object Contexte(int id) => new
    {
        id,
        moi = Session.UtilisateurCourant?.Id ?? 0,
        @super = Session.EstSuperAdmin,
        admin = Session.EstAdmin,
        pc = Session.PressingCourantId
    };

    // Liste des employés à afficher : comptes actifs (hors SuperAdmin) du pressing courant,
    // ou de tous les pressings pour un SuperAdmin en mode Tous. Réservé aux Admin et SuperAdmin.
    public static List<EmployeLigne> ListerEmployes()
    {
        if (!PeutGerer || (!Session.EstSuperAdmin && Session.PressingCourantId == null))
            return new List<EmployeLigne>();

        using var cx = DbConnectionFactory.Creer();
        return cx.Query<EmployeLigne>(@"
            SELECT u.id, u.nom, u.role, p.nom AS pressing_nom, e.matricule, (e.photo IS NOT NULL) AS a_photo
            FROM utilisateur u
            LEFT JOIN pressing p ON p.id = u.pressing_id
            LEFT JOIN employe_profil e ON e.utilisateur_id = u.id
            WHERE u.actif AND u.role <> 'SuperAdmin'
              AND (@pc::int IS NULL OR u.pressing_id = @pc::int)
            ORDER BY u.nom",
            new { pc = Session.PressingCourantId }).ToList();
    }

    public static EmployeProfil? ObtenirParUtilisateur(int id)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<EmployeProfil>(
            @"SELECT e.* FROM employe_profil e
              JOIN utilisateur u ON u.id = e.utilisateur_id
              WHERE e.utilisateur_id = @id AND " + Portee,
            Contexte(id));
    }

    // Retrouve un employé par le jeton de son badge. Réservé aux Admin et SuperAdmin ; un Admin ne retrouve
    // que les employés de son pressing. Vide si le jeton est inconnu (ou si le badge a été régénéré).
    public static EmployeProfil? ObtenirParJeton(string jeton)
    {
        if (!PeutGerer) return null;

        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<EmployeProfil>(
            @"SELECT e.* FROM employe_profil e
              JOIN utilisateur u ON u.id = e.utilisateur_id
              WHERE e.jeton_badge = @jeton
                AND (@super OR u.pressing_id = @pc::int)",
            new { jeton, @super = Session.EstSuperAdmin, pc = Session.PressingCourantId });
    }

    // Seulement la photo (octets JPEG) ; vide s'il n'y en a pas. Sans le jeton du badge : sert à l'avatar,
    // que n'importe quel écran peut afficher.
    public static byte[]? ObtenirPhoto(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<byte[]?>(
            "SELECT photo FROM employe_profil WHERE utilisateur_id = @utilisateurId",
            new { utilisateurId });
    }

    public static string? ObtenirNomUtilisateur(int utilisateurId)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.ExecuteScalar<string?>(
            "SELECT nom FROM utilisateur WHERE id = @utilisateurId", new { utilisateurId });
    }

    // Enregistre la photo (déjà réduite à 400 px par ImageHelper.Redimensionner). Crée le profil au besoin.
    public static void DefinirPhoto(int id, byte[] image)
    {
        if (!PeutGerer)
            throw new UnauthorizedAccessException("Seul un administrateur peut changer une photo.");

        CreerSiAbsent(id);
        using var cx = DbConnectionFactory.Creer();
        var n = cx.Execute(
            @"UPDATE employe_profil e SET photo = @image
              FROM utilisateur u
              WHERE u.id = e.utilisateur_id AND e.utilisateur_id = @id
                AND (@super OR u.pressing_id = @pc::int)",
            new { id, image, @super = Session.EstSuperAdmin, pc = Session.PressingCourantId });
        if (n == 0)
            throw new UnauthorizedAccessException("Cet employé n'est pas dans votre pressing.");
    }

    // Retourne le profil ; le crée (matricule E-0001... et jeton de badge aléatoire de 32 caractères) s'il n'existe pas
    public static EmployeProfil CreerSiAbsent(int utilisateurId)
    {
        var existant = ObtenirParUtilisateur(utilisateurId);
        if (existant != null) return existant;

        var jeton = NouveauJeton();
        using (var cx = DbConnectionFactory.Creer())
        {
            var p = new DynamicParameters(Contexte(utilisateurId));
            p.Add("jeton", jeton);
            cx.Execute(
                @"INSERT INTO employe_profil (utilisateur_id, jeton_badge)
                  SELECT u.id, @jeton FROM utilisateur u
                  WHERE u.id = @id AND " + Portee + @"
                  ON CONFLICT (utilisateur_id) DO NOTHING", p);
        }

        return ObtenirParUtilisateur(utilisateurId)
               ?? throw new UnauthorizedAccessException("Cet employé n'est pas dans votre pressing.");
    }

    // Un employé de la portée (nom, rôle, pressing et son téléphone, matricule) ; vide s'il est hors de portée
    public static EmployeLigne? ObtenirLigne(int id)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<EmployeLigne>(
            @"SELECT u.id, u.nom, u.role, u.pressing_id, p.nom AS pressing_nom, p.telephone AS pressing_telephone,
                     e.matricule, (e.photo IS NOT NULL) AS a_photo, u.actif
              FROM utilisateur u
              LEFT JOIN pressing p ON p.id = u.pressing_id
              LEFT JOIN employe_profil e ON e.utilisateur_id = u.id
              WHERE u.id = @id AND " + Portee,
            Contexte(id));
    }

    // Badge perdu : nouveau jeton aléatoire. L'ancien QR ne retrouvera plus personne.
    public static void RegenererJeton(int id)
    {
        if (!PeutGerer)
            throw new UnauthorizedAccessException("Seul un administrateur peut régénérer un badge.");

        CreerSiAbsent(id);
        using var cx = DbConnectionFactory.Creer();
        var n = cx.Execute(
            @"UPDATE employe_profil e SET jeton_badge = @jeton, badge_genere_le = NOW()
              FROM utilisateur u
              WHERE u.id = e.utilisateur_id AND e.utilisateur_id = @id
                AND (@super OR u.pressing_id = @pc::int)",
            new { id, jeton = NouveauJeton(), @super = Session.EstSuperAdmin, pc = Session.PressingCourantId });
        if (n == 0)
            throw new UnauthorizedAccessException("Cet employé n'est pas dans votre pressing.");
    }

    // Note la date de la dernière impression du badge
    public static void MarquerBadgeGenere(int id)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            @"UPDATE employe_profil e SET badge_genere_le = NOW()
              FROM utilisateur u
              WHERE u.id = e.utilisateur_id AND e.utilisateur_id = @id
                AND (@super OR u.pressing_id = @pc::int)",
            new { id, @super = Session.EstSuperAdmin, pc = Session.PressingCourantId });
    }

    // 16 octets aléatoires en hexadécimal = 32 caractères
    private static string NouveauJeton() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static bool PeutGerer => Session.EstSuperAdmin || Session.EstAdmin;
}
