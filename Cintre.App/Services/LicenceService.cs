using Cintre.App.Models;

namespace Cintre.App.Services;

public static class LicenceService
{
    public static EtatLicence ObtenirEtat() => throw new NotImplementedException();
    public static LicenceInfo ObtenirInfo() => throw new NotImplementedException();
    public static int JoursRestants() => throw new NotImplementedException();
    public static (bool ok, string message) Installer(string contenuFichier) => throw new NotImplementedException();
    public static bool Verifier(string payloadJson, string signatureBase64) => throw new NotImplementedException();
    public static bool OptionActive(string option) => throw new NotImplementedException();
}