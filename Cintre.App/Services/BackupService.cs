using Cintre.App.Models;

namespace Cintre.App.Services;

public static class BackupService
{
    public static Task<Sauvegarde> CreerSauvegardeAsync(bool auto) => throw new NotImplementedException();
    public static void ChiffrerFichier(string source, string cible, string phrase) => throw new NotImplementedException();
    public static bool DechiffrerFichier(string source, string cible, string phrase) => throw new NotImplementedException();
    public static string ObtenirDossier() => throw new NotImplementedException();
    public static void SupprimerAnciennes(int garder) => throw new NotImplementedException();
}