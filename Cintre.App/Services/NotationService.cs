using Cintre.App.Models;

namespace Cintre.App.Services;

public static class NotationService
{
    public static ScoreEmploye CalculerScore(int utilisateurId, int annee, int mois) => throw new NotImplementedException();
    public static void AjouterPoints(int utilisateurId, int points, string motif) => throw new NotImplementedException();
    public static PrimeProposee? ProposerPrime(int utilisateurId, int annee, int mois) => throw new NotImplementedException();
    public static void DeciderPrime(int primeId, bool valider, string commentaire) => throw new NotImplementedException();
}