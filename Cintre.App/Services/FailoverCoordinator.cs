using Cintre.App.Models;

namespace Cintre.App.Services;

public static class FailoverCoordinator
{
    public static void Demarrer() => throw new NotImplementedException();
    public static void Arreter() => throw new NotImplementedException();
    public static EtatMachine? ChoisirCandidat(List<EtatMachine> etats) => throw new NotImplementedException();
    public static bool QuorumAtteint(int voixPourPanne, int totalEligibles) => throw new NotImplementedException();
    public static Task PromouvoirAsync(EtatMachine candidat) => throw new NotImplementedException();
    public static void PromouvoirManuellement(int machineId) => throw new NotImplementedException();
}