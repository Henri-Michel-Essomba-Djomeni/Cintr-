using Cintre.App.Helpers;
using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

// Propriétaire : Valdez (S2-17)
// Planifie les sauvegardes automatiques en arrière-plan sur la machine hôte uniquement
public static class BackupScheduler
{
    private const int IntervalleDefautMinutes = 60;
    private const int IntervalleMaxTimerMinutes = 30_000;

    // TODO S2-10 : passer à true lorsque EnvoyerAuxSecoursAsync sera implémentée
    private const bool EnvoiSecoursDisponible = false;

    private static readonly object _verrou = new();
    private static System.Threading.Timer? _timer;
    private static bool _actif;
    private static int _cycleEnCours;

    // Lit l'intervalle dans parametre_systeme (60 min par défaut si absent, invalide ou base injoignable)
    public static int IntervalleMinutes
    {
        get
        {
            string? valeur = LireParametreSysteme("sauvegarde_auto_minutes");
            return int.TryParse(valeur, out int minutes) && minutes >= 1
                ? minutes
                : IntervalleDefautMinutes;
        }
    }

    // Lance un timer unique en tâche de fond : aucun appel base sur le thread appelant, premier déclenchement après un intervalle complet
    public static void Demarrer()
    {
        lock (_verrou)
        {
            if (_actif)
                return;

            _actif = true;
            _timer = new System.Threading.Timer(
                _ => _ = ExecuterCycleAsync(),
                null,
                Timeout.Infinite,
                Timeout.Infinite);
        }

        _ = Task.Run(ReprogrammerTimer);
    }

    // Arrête la planification et libère le timer proprement
    public static void Arreter()
    {
        System.Threading.Timer? timerALiberer;
        lock (_verrou)
        {
            _actif = false;
            timerALiberer = _timer;
            _timer = null;
        }

        if (timerALiberer != null)
        {
            try
            {
                timerALiberer.Change(Timeout.Infinite, Timeout.Infinite);
                timerALiberer.Dispose();
            }
            catch
            {
                // Le timer a déjà été libéré
            }
        }
    }

    public static Task EnvoyerAuxSecoursAsync(Sauvegarde s) => throw new NotImplementedException();

    private static async Task ExecuterCycleAsync()
    {
        // Évite tout chevauchement si la sauvegarde précédente est encore en cours
        if (Interlocked.CompareExchange(ref _cycleEnCours, 1, 0) != 0)
            return;

        try
        {
            if (_actif && EstMachineHote())
            {
                Sauvegarde sauvegarde = await BackupService.CreerSauvegardeAsync(true);

                // TODO S2-10 : activer l'envoi vers les machines de secours quand EnvoyerAuxSecoursAsync sera prêt
                if (EnvoiSecoursDisponible && sauvegarde.Statut == "Ok")
                {
                    try
                    {
                        await EnvoyerAuxSecoursAsync(sauvegarde);
                    }
                    catch (NotImplementedException)
                    {
                        // Pas encore implémenté (S2-10)
                    }
                    catch
                    {
                        // Un échec de copie vers les secours ne doit jamais faire planter la planification
                    }
                }
            }
        }
        catch
        {
            // Sauvegarde automatique silencieuse : aucune popup et aucune exception non gérée
        }
        finally
        {
            Interlocked.Exchange(ref _cycleEnCours, 0);
            // Relit l'intervalle à la fin du cycle sans période fixe, pour éviter tout rattrapage en rafale
            ReprogrammerTimer();
        }
    }

    private static void ReprogrammerTimer()
    {
        int minutes = Math.Min(IntervalleMinutes, IntervalleMaxTimerMinutes);

        lock (_verrou)
        {
            if (!_actif || _timer == null)
                return;

            try
            {
                _timer.Change(TimeSpan.FromMinutes(minutes), Timeout.InfiniteTimeSpan);
            }
            catch (ObjectDisposedException)
            {
                // Arreter() a été appelé entre-temps : on ne replanifie rien
            }
        }
    }

    // Vrai si PostgreSQL est hébergé sur ce PC.
    // Règle actuelle : comparaison de Host (ConfigService) avec localhost, 127.0.0.1, ::1,
    // Environment.MachineName et les IPv4 locales de ReseauHelper.ObtenirAdressesIp().
    // À remplacer plus tard par ClusterConfig (S2-09) pour suivre la machine principale du cluster.
    private static bool EstMachineHote()
    {
        try
        {
            string hote = (ConfigService.Obtenir().Host ?? "").Trim();
            if (hote.Length == 0)
                return false;

            if (string.Equals(hote, "localhost", StringComparison.OrdinalIgnoreCase)
                || hote == "127.0.0.1"
                || hote == "::1"
                || hote == "[::1]"
                || string.Equals(hote, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return ReseauHelper.ObtenirAdressesIp()
                .Any(ip => string.Equals(ip, hote, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    // Lit une valeur dans parametre_systeme (table globale sans RLS) en silence
    private static string? LireParametreSysteme(string cle)
    {
        try
        {
            using var cx = DbConnectionFactory.Creer();
            return cx.QueryFirstOrDefault<string>(
                "SELECT valeur FROM parametre_systeme WHERE cle = @cle",
                new { cle });
        }
        catch
        {
            return null;
        }
    }
}
