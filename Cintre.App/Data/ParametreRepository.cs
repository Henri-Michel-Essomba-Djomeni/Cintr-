using Cintre.App.Services;
using Dapper;

namespace Cintre.App.Data;

// Propriétaire : Belvian
public static class ParametreRepository
{
    // Retourne null si la clé n'existe pas pour le pressing courant
    // (ou si aucun pressing n'est choisi : le SuperAdmin en mode « Tous » n'a pas de paramètres propres)
    public static string? Obtenir(string cle)
    {
        if (Session.PressingCourantId == null) return null;

        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingleOrDefault<string>(
            "SELECT valeur FROM parametre WHERE cle = @cle AND pressing_id = @pressing",
            new { cle, pressing = Session.PressingCourantId });
    }

    // pressing_id se remplit tout seul (valeur par défaut app_pressing_id()) : on ne le cite pas
    public static void Definir(string cle, string valeur)
    {
        if (!Session.PeutEcrire)
            throw new InvalidOperationException("Choisis d'abord un pressing.");

        using var cx = DbConnectionFactory.Creer();
        cx.Execute(@"
            INSERT INTO parametre (cle, valeur)
            VALUES (@cle, @valeur)
            ON CONFLICT (pressing_id, cle) DO UPDATE SET valeur = EXCLUDED.valeur",
            new { cle, valeur });
    }

    // ---------- Logo ----------

    // Vide s'il n'y a pas de logo pour le pressing courant
    public static byte[]? ObtenirLogo()
    {
        if (Session.PressingCourantId == null) return null;

        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingleOrDefault<byte[]>(
            "SELECT image FROM logo WHERE pressing_id = @pressing",
            new { pressing = Session.PressingCourantId });
    }

    public static void DefinirLogo(byte[] image)
    {
        if (!Session.PeutEcrire)
            throw new InvalidOperationException("Choisis d'abord un pressing.");

        using var cx = DbConnectionFactory.Creer();
        cx.Execute(@"
            INSERT INTO logo (image) VALUES (@image)
            ON CONFLICT (pressing_id) DO UPDATE SET image = EXCLUDED.image, modifie_le = NOW()",
            new { image });
    }

    public static void SupprimerLogo()
    {
        if (!Session.PeutEcrire)
            throw new InvalidOperationException("Choisis d'abord un pressing.");

        using var cx = DbConnectionFactory.Creer();
        cx.Execute(
            "DELETE FROM logo WHERE pressing_id = @pressing",
            new { pressing = Session.PressingCourantId });
    }
}