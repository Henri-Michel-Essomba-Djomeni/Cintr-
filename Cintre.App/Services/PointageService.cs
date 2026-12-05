using Cintre.App.Models;

namespace Cintre.App.Services;

public static class PointageService
{
    public static (bool ok, string message) Pointer(int utilisateurId, string mode) => throw new NotImplementedException();
    public static ResumePointage CalculerJour(int utilisateurId, DateTime jour) => throw new NotImplementedException();
    public static ResumePointageMois CalculerMois(int utilisateurId, int annee, int mois) => throw new NotImplementedException();
}