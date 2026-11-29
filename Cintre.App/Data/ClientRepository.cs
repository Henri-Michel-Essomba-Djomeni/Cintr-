using Cintre.App.Models;
using Cintre.App.Services;
using Dapper;
using Npgsql;

namespace Cintre.App.Data;

// Propriétaire : Raïssa
// Les clients appartiennent à un pressing : la base ne montre que ceux du pressing courant
// (sécurité par ligne) et remplit pressing_id toute seule. Aucun INSERT ne cite pressing_id.
public static class ClientRepository
{
    // Colonnes d'un client, avec le nom de son pressing (utile en mode Tous)
    private const string SelectClient =
        @"SELECT c.*, p.nom AS pressing_nom
          FROM client c
          LEFT JOIN pressing p ON p.id = c.pressing_id";

    // Cherche dans le nom et le téléphone, sans tenir compte des majuscules. Texte vide = tous les clients.
    public static List<Client> Rechercher(string texte)
    {
        using var cx = DbConnectionFactory.Creer();
        texte = (texte ?? "").Trim();
        return cx.Query<Client>(
            SelectClient + @"
              WHERE @t = '' OR c.nom ILIKE '%' || @t || '%' OR c.telephone ILIKE '%' || @t || '%'
              ORDER BY c.nom",
            new { t = texte }).ToList();
    }

    public static Client? ObtenirParId(int id)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QueryFirstOrDefault<Client>(SelectClient + " WHERE c.id = @id", new { id });
    }

    // La sécurité par ligne limite la recherche au pressing courant
    public static Client? ObtenirParTelephone(string telephone)
    {
        using var cx = DbConnectionFactory.Creer();
        return ObtenirParTelephone(cx, telephone);
    }

    // Retourne l'id du nouveau client. Refuse un téléphone déjà utilisé dans le même pressing.
    public static int Ajouter(Client c)
    {
        ExigerPressing();
        using var cx = DbConnectionFactory.Creer();
        try
        {
            return cx.ExecuteScalar<int>(
                @"INSERT INTO client (nom, telephone, email, adresse)
                  VALUES (@Nom, @Telephone, @Email, @Adresse)
                  RETURNING id",
                new { c.Nom, Telephone = c.Telephone.Trim(), c.Email, c.Adresse });
        }
        catch (PostgresException ex) when (ex.SqlState == "23505")
        {
            throw DoublonTelephone(cx, c.Telephone);
        }
    }

    public static void Modifier(Client c)
    {
        ExigerPressing();
        using var cx = DbConnectionFactory.Creer();
        try
        {
            cx.Execute(
                @"UPDATE client
                  SET nom = @Nom, telephone = @Telephone, email = @Email, adresse = @Adresse
                  WHERE id = @Id",
                new { c.Nom, Telephone = c.Telephone.Trim(), c.Email, c.Adresse, c.Id });
        }
        catch (PostgresException ex) when (ex.SqlState == "23505")
        {
            throw DoublonTelephone(cx, c.Telephone);
        }
    }

    // Refuse si le client a des commandes
    public static void Supprimer(int id)
    {
        ExigerPressing();
        using var cx = DbConnectionFactory.Creer();
        var nb = cx.ExecuteScalar<int>("SELECT COUNT(*) FROM commande WHERE client_id = @id", new { id });
        if (nb > 0)
            throw new InvalidOperationException(
                $"Ce client a {nb} commande(s) : impossible de le supprimer. Gardez-le dans la liste.");
        cx.Execute("DELETE FROM client WHERE id = @id", new { id });
    }

    // Ajoute des points (ou en retire si négatif). Les points ne descendent jamais sous 0.
    public static void AjouterPoints(int clientId, int points)
    {
        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            "UPDATE client SET points_fidelite = GREATEST(points_fidelite + @points, 0) WHERE id = @clientId",
            new { clientId, points });
    }

    // Nombre de commandes de chaque client (clé = id du client). Sert aux cartes de la liste.
    public static Dictionary<int, int> CompterCommandesParClient()
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.Query("SELECT client_id, COUNT(*)::int AS nb FROM commande GROUP BY client_id")
                 .ToDictionary(r => (int)r.client_id, r => (int)r.nb);
    }

    private static Client? ObtenirParTelephone(NpgsqlConnection cx, string telephone) =>
        cx.QueryFirstOrDefault<Client>(
            SelectClient + " WHERE c.telephone = @tel",
            new { tel = (telephone ?? "").Trim() });

    // Un SuperAdmin en mode Tous peut consulter, pas écrire : il doit d'abord choisir un pressing
    private static void ExigerPressing()
    {
        if (!Session.PeutEcrire)
            throw new InvalidOperationException("Choisis d'abord un pressing");
    }

    // Violation d'unicité (pressing_id, telephone) : on relit le client qui a déjà ce numéro
    private static InvalidOperationException DoublonTelephone(NpgsqlConnection cx, string telephone)
    {
        var existant = ObtenirParTelephone(cx, telephone);
        return new InvalidOperationException($"Ce numéro appartient déjà à {existant?.Nom ?? "un autre client"}");
    }
}
