using System.Reflection;
using Cintre.App.Data;
using Cintre.App.Helpers;

namespace Cintre.App.Services;

// Propriétaire : Valdez
// Signale régulièrement la présence de ce poste en base sans jamais bloquer l'application
public static class MachineRegistryService
{
    private const int PeriodeBattementMs = 5000;

    private static readonly object _verrou = new();
    private static System.Threading.Timer? _timer;
    private static int _battementEnCours;
    private static string _nom = "";
    private static string _adresse = "";
    private static string? _versionApp;

    // Lance un battement immédiat puis toutes les 5 s en tâche de fond ; sans effet si déjà démarré ou sans IP
    public static void Demarrer()
    {
        try
        {
            lock (_verrou)
            {
                if (_timer != null)
                    return;

                var adresses = ReseauHelper.ObtenirAdressesIp();
                if (adresses.Count == 0)
                    return;

                _nom = Environment.MachineName;
                _adresse = adresses[0];
                _versionApp = LireVersionApp();

                // dueTime = 0 délègue le premier battement au ThreadPool sans appel base sur le thread appelant
                _timer = new System.Threading.Timer(_ => EnvoyerBattementSilencieux(), null, 0, PeriodeBattementMs);
            }
        }
        catch
        {
            // L'enregistrement réseau ne doit jamais empêcher le démarrage de l'application
        }
    }

    private static void EnvoyerBattementSilencieux()
    {
        // Empêche un chevauchement si le battement précédent attend encore la réponse de la base
        if (Interlocked.CompareExchange(ref _battementEnCours, 1, 0) != 0)
            return;

        try
        {
            MachineRepository.EnregistrerBattement(_nom, _adresse, _versionApp);
        }
        catch
        {
            // Base injoignable ou réseau coupé : on ignore en silence jusqu'au prochain cycle
        }
        finally
        {
            Interlocked.Exchange(ref _battementEnCours, 0);
        }
    }

    private static string? LireVersionApp()
    {
        var version = Assembly.GetEntryAssembly()?.GetName().Version;
        if (version is null)
            return null;

        var texte = version.Build >= 0 ? version.ToString(3) : version.ToString();
        return texte.Length > 20 ? texte[..20] : texte;
    }
}
