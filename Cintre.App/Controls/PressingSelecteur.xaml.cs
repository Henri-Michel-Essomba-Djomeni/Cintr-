using System.Windows;
using System.Windows.Controls;
using Cintre.App.Data;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.Controls;

// Un choix de la liste : « Tous les pressings » (Pressing vide) ou un pressing actif
public class ChoixPressing
{
    public Pressing? Pressing { get; set; }
    public string Libelle { get; set; } = "";
}

// Sélecteur de pressing du menu : visible seulement pour un SuperAdmin
public partial class PressingSelecteur : UserControl
{
    private bool _chargement;   // vrai pendant qu'on remplit la liste : on ignore alors les changements
    private bool _local;        // vrai quand c'est ce sélecteur qui change le pressing courant

    public PressingSelecteur()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            Session.ContexteChange -= Synchroniser;
            Session.ContexteChange += Synchroniser;
            Actualiser();
        };
        Unloaded += (_, _) => Session.ContexteChange -= Synchroniser;
    }

    // Reste synchronisé quand le pressing change ailleurs (bouton « Ouvrir ce pressing »)
    private void Synchroniser()
    {
        if (_local) return;
        Actualiser();
    }

    private void Actualiser()
    {
        Visibility = Session.EstSuperAdmin ? Visibility.Visible : Visibility.Collapsed;
        if (!Session.EstSuperAdmin) return;

        _chargement = true;
        try
        {
            var choix = new List<ChoixPressing>
            {
                new() { Pressing = null, Libelle = "Tous les pressings" }
            };
            foreach (var p in PressingRepository.ObtenirTous(true))
                choix.Add(new ChoixPressing { Pressing = p, Libelle = p.Nom });

            Liste.ItemsSource = choix;

            int? courant = Session.PressingCourantId;
            Liste.SelectedItem = choix.FirstOrDefault(c => c.Pressing?.Id == courant) ?? choix[0];
        }
        catch (Exception)
        {
            // Base injoignable : on garde la liste actuelle, le sélecteur ne doit jamais faire planter le menu
        }
        finally
        {
            _chargement = false;
        }
    }

    private void Liste_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_chargement || Liste.SelectedItem is not ChoixPressing choix) return;

        _local = true;
        try
        {
            PressingService.SelectionnerContexte(choix.Pressing?.Id);
        }
        catch (Exception ex)
        {
            MessageService.Erreur(ex.Message);
            _local = false;
            Actualiser();
        }
        finally
        {
            _local = false;
        }
    }

    // Un pressing peut avoir été créé ou désactivé depuis l'ouverture : on relit la liste si elle a changé
    private void Liste_DropDownOpened(object? sender, EventArgs e)
    {
        try
        {
            var ids = PressingRepository.ObtenirTous(true).Select(p => p.Id).ToList();
            var actuels = (Liste.ItemsSource as List<ChoixPressing>)?
                .Where(c => c.Pressing != null).Select(c => c.Pressing!.Id).ToList();
            if (actuels != null && actuels.SequenceEqual(ids)) return;
        }
        catch (Exception)
        {
            return;
        }
        Actualiser();
    }
}