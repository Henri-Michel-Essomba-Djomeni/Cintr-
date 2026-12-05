using Cintre.App.Models;

namespace Cintre.App.Services;

public static class RecuperationService
{
    public static void DemanderRecuperation(string login) => throw new NotImplementedException();
    public static string GenererCode(int demandeId, bool identiteVerifiee) => throw new NotImplementedException();
    public static (bool ok, string message) ValiderCode(string login, string code, string nouveauMotDePasse) => throw new NotImplementedException();
    public static List<DemandeRecuperation> ObtenirDemandesOuvertes() => throw new NotImplementedException();
    public static bool PeutTraiter(Utilisateur traitant, Utilisateur demandeur) => throw new NotImplementedException();
    public static int CompterOublisSur30Jours(int utilisateurId) => throw new NotImplementedException();
}