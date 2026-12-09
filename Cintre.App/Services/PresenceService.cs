using Cintre.App.Data;

namespace Cintre.App.Services;

// Propriétaire : Essomba (S2-07)
// Un battement toutes les 20 secondes ; « en ligne » = vu depuis moins de 45 secondes.
public static class PresenceService
{
    private static readonly object _verrou = new();
    private static Timer? _minuteur;
    private static bool _echecSignale;

    // À appeler une fois l'utilisateur connecté ; Arreter() à la déconnexion
    public static void Demarrer()
    {
        lock (_verrou)
        {
            _minuteur ??= new Timer(_ => Battre(), null, TimeSpan.Zero, TimeSpan.FromSeconds(20));
        }
    }

    public static void Arreter()
    {
        lock (_verrou)
        {
            _minuteur?.Dispose();
            _minuteur = null;
        }
    }

    // Un battement raté ne doit jamais gêner l'application
    public static void Battre()
    {
        try
        {
            var utilisateur = Session.UtilisateurCourant;
            if (utilisateur == null) return;

            ChatRepository.BattrePresence(utilisateur.Id, Environment.MachineName);
            _echecSignale = false;
        }
        catch (Exception ex)
        {
            if (_echecSignale) return;
            _echecSignale = true;
            Journal.Ecrire("Présence : battement impossible", ex);
        }
    }

    // Identifiants des utilisateurs en ligne dans le pressing courant (tous les pressings en mode « Tous »)
    public static HashSet<int> ObtenirEnLigne()
    {
        if (Session.UtilisateurCourant == null) return new HashSet<int>();
        return ChatRepository.ObtenirEnLigne(Session.PressingCourantId);
    }
}