using Cintre.App.Data;
using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

public static class BrandingService
{
    public const string NomApplicationDefaut = "Cintré";
    public const string SignatureDefaut = "Cintré · Réalisé par le Groupe 9";

    private const string OptionRenommer = "RENOMMER_APP";
    private const string OptionMarqueBlanche = "MARQUE_BLANCHE";
    private const string CleNomApplication = "nom_application";   // clé parametre_systeme ; absente = valeur par défaut
    private const string CleSignature = "signature";              // clé parametre_systeme ; absente = valeur par défaut
    private const string OptionNonIncluse = "Cette option n'est pas incluse dans votre licence";

    public static string NomApplication
    {
        get
        {
            try
            {
                if (!PeutPersonnaliser(OptionRenommer)) return NomApplicationDefaut;
                string? valeur = LireParametre(CleNomApplication);
                return string.IsNullOrWhiteSpace(valeur) ? NomApplicationDefaut : valeur.Trim();
            }
            catch (Exception ex)
            {
                Journal.Ecrire("Marque : lecture du nom", ex);
                return NomApplicationDefaut;
            }
        }
    }

    public static string Signature
    {
        get
        {
            try
            {
                if (!PeutPersonnaliser(OptionMarqueBlanche)) return SignatureDefaut;
                string? valeur = LireParametre(CleSignature);
                return string.IsNullOrWhiteSpace(valeur) ? SignatureDefaut : valeur.Trim();
            }
            catch (Exception ex)
            {
                Journal.Ecrire("Marque : lecture de la signature", ex);
                return SignatureDefaut;
            }
        }
    }

    public static bool PeutPersonnaliser(string option)
    {
        try { return LicenceService.OptionActive(option); }
        catch (Exception ex)
        {
            Journal.Ecrire("Marque : vérification de l'option", ex);
            return false;
        }
    }

    public static (bool ok, string message) Definir(string nom, string signature)
    {
        try
        {
            string nomFinal = (nom ?? "").Trim();
            string signatureFinal = (signature ?? "").Trim();
            bool peutRenommer = PeutPersonnaliser(OptionRenommer);
            bool peutMarqueBlanche = PeutPersonnaliser(OptionMarqueBlanche);

            bool changeNom = !string.Equals(nomFinal, NomApplication, StringComparison.Ordinal);
            bool changeSignature = !string.Equals(signatureFinal, Signature, StringComparison.Ordinal);

            if ((changeNom && !peutRenommer) || (changeSignature && !peutMarqueBlanche))
                return (false, OptionNonIncluse);

            if (!changeNom && !changeSignature)
                return (true, "Marque inchangée.");

            using var cx = DbConnectionFactory.Creer();
            using var tx = cx.BeginTransaction();

            if (changeNom && peutRenommer)
                EcrireParametre(cx, CleNomApplication, nomFinal, tx);

            if (changeSignature && peutMarqueBlanche)
                EcrireParametre(cx, CleSignature, signatureFinal, tx);

            tx.Commit();
            return (true, "Marque enregistrée.");
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Marque : enregistrement", ex);
            return (false, "Impossible d'enregistrer la marque.");
        }
    }

    private static string? LireParametre(string cle)
    {
        using var cx = DbConnectionFactory.Creer();
        return cx.QuerySingleOrDefault<string>(
            "SELECT valeur FROM parametre_systeme WHERE cle = @cle", new { cle });
    }

    private static void EcrireParametre(System.Data.IDbConnection cx, string cle, string valeur, System.Data.IDbTransaction tx)
    {
        // La clé est créée au premier enregistrement : aucune migration nécessaire si elle n'existait pas
        cx.Execute(@"
            INSERT INTO parametre_systeme (cle, valeur, modifie_le)
            VALUES (@cle, @valeur, NOW())
            ON CONFLICT (cle) DO UPDATE
            SET valeur = EXCLUDED.valeur, modifie_le = NOW()",
            new { cle, valeur }, tx);
    }
}