using Cintre.App.Models;

namespace Cintre.App.Services;

public static class CommandeRegistry
{
    public static void Enregistrer(string libelle, string[] motsCles, string icone, Action action, Func<bool>? visible = null) => throw new NotImplementedException();
    public static List<CommandePalette> Rechercher(string texte) => throw new NotImplementedException();
    public static void Initialiser() => throw new NotImplementedException();
}