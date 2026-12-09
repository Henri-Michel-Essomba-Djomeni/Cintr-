using System.Collections.ObjectModel;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Propriétaire : Belvian (S2-38)
public class CommandePaletteViewModel : ViewModelBase
{
    private string _texte = "";
    private CommandePalette? _selection;
    private bool _sansResultat;

    public ObservableCollection<CommandePalette> Resultats { get; } = new();

    public string Texte
    {
        get => _texte;
        set
        {
            if (SetProperty(ref _texte, value))
                Actualiser();
        }
    }

    public CommandePalette? Selection { get => _selection; set => SetProperty(ref _selection, value); }
    public bool SansResultat { get => _sansResultat; set => SetProperty(ref _sansResultat, value); }

    public CommandePaletteViewModel()
    {
        Actualiser();
    }

    private void Actualiser()
    {
        Resultats.Clear();
        foreach (var c in CommandeRegistry.Rechercher(_texte))
            Resultats.Add(c);

        SansResultat = Resultats.Count == 0;
        Selection = Resultats.FirstOrDefault();   // la première commande est prête pour Entrée
    }

    // Flèche bas / flèche haut : on s'arrête aux extrémités
    public void Descendre() => Deplacer(1);
    public void Monter() => Deplacer(-1);

    private void Deplacer(int sens)
    {
        if (Resultats.Count == 0) return;
        var index = Selection == null ? -1 : Resultats.IndexOf(Selection);
        Selection = Resultats[Math.Clamp(index + sens, 0, Resultats.Count - 1)];
    }

    // Lance la commande. La fenêtre est déjà fermée à ce moment-là.
    public static void Executer(CommandePalette commande)
    {
        try
        {
            commande.Action();
        }
        catch (Exception)
        {
            MessageService.Erreur("Cette commande n'a pas pu être lancée.");
        }
    }
}