using Cintre.App.Models;

namespace Cintre.App.Services;

public static class AgentHaClient
{
    public static Task<EtatMachine?> ObtenirEtatAsync(string adresse) => throw new NotImplementedException();
    public static Task<bool> NotifierNouveauPrincipalAsync(string adresse, string nouvellePrincipale, int epoch) => throw new NotImplementedException();
    public static Task<bool> EnvoyerSauvegardeAsync(string adresse, string cheminFichier) => throw new NotImplementedException();
}