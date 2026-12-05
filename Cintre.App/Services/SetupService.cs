using Cintre.App.Models;

namespace Cintre.App.Services;

public static class SetupService
{
    public static SetupConfig? LireFichierSetup(string chemin, string phrase) => throw new NotImplementedException();
    public static List<Prerequis> DetecterPrerequis() => throw new NotImplementedException();
    public static Task InstallerPostgresAsync(IProgress<string> progres) => throw new NotImplementedException();
    public static Task CreerBaseAsync(SetupConfig c) => throw new NotImplementedException();
    public static void OuvrirPareFeu() => throw new NotImplementedException();
    public static void CreerPressingsEtAdmins(SetupConfig c) => throw new NotImplementedException();
}