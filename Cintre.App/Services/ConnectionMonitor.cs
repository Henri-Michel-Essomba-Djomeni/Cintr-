using Cintre.App.Models;

namespace Cintre.App.Services;

public static class ConnectionMonitor
{
    public static EtatConnexion Etat => throw new NotImplementedException();
    public static event Action<EtatConnexion>? EtatChange;

    public static void Demarrer() => throw new NotImplementedException();
    public static void Arreter() => throw new NotImplementedException();
    public static void ReessayerMaintenant() => throw new NotImplementedException();
}