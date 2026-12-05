using Cintre.App.Models;

namespace Cintre.App.Services;

public static class RestoreService
{
    public static Task<(bool ok, string message)> RestaurerAsync(string fichier, string phrase, bool devenirHote, IProgress<string> progres) => throw new NotImplementedException();
    public static (bool ok, string message) VerifierFichier(string fichier, string phrase) => throw new NotImplementedException();
    public static void DevenirHote() => throw new NotImplementedException();
}