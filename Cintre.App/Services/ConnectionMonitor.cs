using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

public static class ConnectionMonitor
{
    private const int IntervalleSecondes = 5;
    private const int EchecsAvantPerte = 3;

    private static readonly object _verrou = new();
    private static Timer? _timer;
    private static int _enCours;
    private static int _echecs;
    private static EtatConnexion _etat = EtatConnexion.Connecte;

    public static EtatConnexion Etat
    {
        get { lock (_verrou) return _etat; }
    }

    public static event Action<EtatConnexion>? EtatChange;

    public static void Demarrer()
    {
        lock (_verrou)
        {
            if (_timer != null) return;
            _timer = new Timer(etat => Verifier(), null,
                TimeSpan.FromSeconds(IntervalleSecondes),
                TimeSpan.FromSeconds(IntervalleSecondes));
        }
    }

    public static void Arreter()
    {
        lock (_verrou)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    // Bouton « Réessayer » du bandeau
    public static void ReessayerMaintenant()
    {
        DbConnectionFactory.ReinitialiserHote();
        Task.Run(Verifier);
    }

    // Un test à la fois : DbConnectionFactory.Creer essaie déjà tous les hôtes de la carte
    private static void Verifier()
    {
        if (Interlocked.Exchange(ref _enCours, 1) == 1) return;
        try
        {
            try
            {
                using var cx = DbConnectionFactory.Creer();
                cx.ExecuteScalar<int>("SELECT 1");
                _echecs = 0;
                Changer(EtatConnexion.Connecte);
            }
            catch
            {
                DbConnectionFactory.ReinitialiserHote();
                _echecs++;
                Changer(_echecs >= EchecsAvantPerte ? EtatConnexion.Perdue : EtatConnexion.Reconnexion);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _enCours, 0);
        }
    }

    private static void Changer(EtatConnexion nouveau)
    {
        lock (_verrou)
        {
            if (_etat == nouveau) return;
            _etat = nouveau;
        }
        EtatChange?.Invoke(nouveau);
    }
}