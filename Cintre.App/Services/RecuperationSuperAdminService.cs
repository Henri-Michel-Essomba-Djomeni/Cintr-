using Cintre.App.Models;

namespace Cintre.App.Services;

public static class RecuperationSuperAdminService
{
    public static Task<(bool ok, string message)> EnvoyerCodeEmail(string login) => throw new NotImplementedException();
    public static (bool ok, string message) ValiderCodeEmail(string login, string code, string nouveauMotDePasse) => throw new NotImplementedException();
}