using System.Windows;
using System.Windows.Media;

namespace Cintre.App.Models;

// Une commande de la palette Ctrl+K (S2-38)
public class CommandePalette
{
    public string Libelle { get; init; } = "";
    public string[] MotsCles { get; init; } = Array.Empty<string>();
    public string Icone { get; init; } = "";          // clé de ressource, par exemple "IconDepot"
    public Action Action { get; init; } = () => { };
    public Func<bool>? Visible { get; init; }          // null = toujours visible
    public string Categorie { get; init; } = "Action"; // « Aller à » ou « Action »
    public string Raccourci { get; init; } = "";       // vide si la commande n'a pas de raccourci

    // Texte affiché à droite : le raccourci s'il existe, sinon la catégorie
    public string Indication => string.IsNullOrEmpty(Raccourci) ? Categorie : Raccourci;

    // L'icône est cherchée dans les ressources de l'application (Icons.xaml)
    public Geometry? Geometrie => Application.Current?.TryFindResource(Icone) as Geometry;
}