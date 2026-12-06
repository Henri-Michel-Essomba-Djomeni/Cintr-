using System.Data;
using Dapper;

namespace Cintre.App.Services;

// Propriétaire : Belvian (S2-36)
// Verrouillage après 5 échecs de connexion (15 minutes), compteur remis à zéro après une connexion réussie.
public static class SecuriteCompteService
{
    public const int EssaisMaximum = 5;          // échecs consécutifs avant verrouillage
    public const int MinutesVerrouillage = 15;   // durée du verrouillage

    // ⚠ IMPORTANT : ouvre Data/RecuperationRepository.cs et compare sa méthode Ouvrir()
    // avec celle-ci. Si elles sont différentes, remplace la mienne par la sienne.
    // La table utilisateur n'a pas de sécurité par ligne : la connexion normale suffit,
    // même avant qu'un utilisateur soit connecté (comme UtilisateurRepository.ObtenirParLogin).
    private static IDbConnection Ouvrir() => DbConnectionFactory.Creer();
    // Appelé par AuthService.Connecter après un mot de passe faux.
    // Au 5e échec consécutif, verrouille le compte 15 minutes.
    public static void EnregistrerEchec(string login)
    {
        if (string.IsNullOrWhiteSpace(login)) return;

        try
        {
            using var cx = Ouvrir();

            // Un verrouillage déjà expiré repart de zéro
            cx.Execute(@"
                UPDATE utilisateur
                SET tentatives_echec = 0, verrouille_jusqua = NULL
                WHERE login = @login
                  AND verrouille_jusqua IS NOT NULL AND verrouille_jusqua <= NOW()",
                new { login });

            // Un échec de plus ; au 5e, on verrouille
            cx.Execute(@"
                UPDATE utilisateur
                SET tentatives_echec = tentatives_echec + 1,
                    verrouille_jusqua = CASE
                        WHEN tentatives_echec + 1 >= @essais
                        THEN NOW() + make_interval(mins => @minutes)
                        ELSE verrouille_jusqua
                    END
                WHERE login = @login
                  AND (verrouille_jusqua IS NULL OR verrouille_jusqua <= NOW())",
                new { login, essais = EssaisMaximum, minutes = MinutesVerrouillage });
        }
        catch
        {
            // Jamais bloquant : mieux vaut un échec non compté qu'une connexion cassée
        }
    }

    // (verrouillé ?, temps restant). Reste = TimeSpan.Zero si rien à attendre.
    public static (bool verrouille, TimeSpan reste) EstVerrouille(string login)
    {
        if (string.IsNullOrWhiteSpace(login)) return (false, TimeSpan.Zero);

        try
        {
            using var cx = Ouvrir();
            var secondes = cx.ExecuteScalar<int?>(@"
                SELECT EXTRACT(EPOCH FROM (verrouille_jusqua - NOW()))::int
                FROM utilisateur
                WHERE login = @login
                  AND verrouille_jusqua IS NOT NULL AND verrouille_jusqua > NOW()",
                new { login });

            return secondes is > 0
                ? (true, TimeSpan.FromSeconds(secondes.Value))
                : (false, TimeSpan.Zero);
        }
        catch
        {
            return (false, TimeSpan.Zero);   // en cas de panne, on ne bloque personne
        }
    }

    // Le texte exact du document : « Compte verrouillé. Réessayez dans {n} minutes. »
    public static string MessageVerrouillage(TimeSpan reste)
    {
        var minutes = (int)Math.Ceiling(reste.TotalMinutes);
        if (minutes < 1) minutes = 1;
        return $"Compte verrouillé. Réessayez dans {minutes} minute" + (minutes > 1 ? "s" : "") + ".";
    }

    // Appelé par AuthService.Connecter après une connexion réussie : le compteur repart de zéro.
    public static void Reinitialiser(string login)
    {
        if (string.IsNullOrWhiteSpace(login)) return;

        try
        {
            using var cx = Ouvrir();
            cx.Execute(@"
                UPDATE utilisateur
                SET tentatives_echec = 0, verrouille_jusqua = NULL
                WHERE login = @login",
                new { login });
        }
        catch
        {
            // silencieux
        }
    }
}