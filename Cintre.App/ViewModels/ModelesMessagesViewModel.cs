using System.Text.RegularExpressions;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Propriétaire : Hugo (S2-25). Réglages et modèles de messages : voir la fiche S2-25.

// Une carte = un message modifiable (Dépôt, Prêt, Retrait ou Rappel).
public class CarteModele : ViewModelBase
{
    private readonly Func<string> _defaut;
    private string _texte;
    private bool _auto;

    public CarteModele(string titre, string description, EvenementNotification? evenement,
                       string texte, bool auto, Func<string> defaut)
    {
        Titre = titre;
        Description = description;
        Evenement = evenement;
        _texte = texte;
        _auto = auto;
        _defaut = defaut;
        Restaurer = new RelayCommand(_ => Texte = _defaut());
    }

    public string Titre { get; }
    public string Description { get; }

    // null = modèle de rappel (pas d'envoi automatique)
    public EvenementNotification? Evenement { get; }
    public bool AutoVisible => Evenement is not null;

    public string Texte
    {
        get => _texte;
        set { if (SetProperty(ref _texte, value)) OnPropertyChanged(nameof(Apercu)); }
    }

    public bool Auto
    {
        get => _auto;
        set => SetProperty(ref _auto, value);
    }

    public string Apercu => ModelesMessagesViewModel.ConstruireApercu(_texte);

    public ICommand Restaurer { get; }
}

public class ModelesMessagesViewModel : ViewModelBase
{
    public ModelesMessagesViewModel()
    {
        Cartes = new List<CarteModele>
        {
            Creer("Dépôt", "Envoyé quand le linge est déposé.", EvenementNotification.Depot, ParametresService.WhatsAppAutoDepot),
            Creer("Prêt", "Envoyé quand le linge est prêt à être retiré.", EvenementNotification.Pret, ParametresService.WhatsAppAutoPret),
            Creer("Retrait", "Envoyé quand le client a récupéré son linge.", EvenementNotification.Retrait, ParametresService.WhatsAppAutoRetrait),
            new CarteModele("Rappel", "Envoyé aux clients qui tardent à venir.", null,
                ParametresService.ObtenirModeleRappel(), false,
                () => ParametresService.ModeleRappelParDefaut)
        };

        Enregistrer = new RelayCommand(_ => EnregistrerTout());
    }

    public List<CarteModele> Cartes { get; }

    // Variables proposées sous forme de pastilles cliquables
    public string[] Variables { get; } =
        { "{client}", "{pressing}", "{ticket}", "{total}", "{reste}", "{date_prevue}", "{jours}" };

    public ICommand Enregistrer { get; }

    private static CarteModele Creer(string titre, string description, EvenementNotification e, bool auto)
        => new(titre, description, e, ParametresService.ObtenirModele(e), auto,
               () => ParametresService.ModeleParDefaut(e));

    private void EnregistrerTout()
    {
        try
        {
            foreach (var carte in Cartes)
            {
                if (carte.Evenement is EvenementNotification e)
                {
                    ParametresService.DefinirModele(e, carte.Texte);

                    switch (e)
                    {
                        case EvenementNotification.Depot: ParametresService.DefinirWhatsAppAutoDepot(carte.Auto); break;
                        case EvenementNotification.Pret: ParametresService.DefinirWhatsAppAutoPret(carte.Auto); break;
                        case EvenementNotification.Retrait: ParametresService.DefinirWhatsAppAutoRetrait(carte.Auto); break;
                    }
                }
                else
                {
                    ParametresService.DefinirModeleRappel(carte.Texte);
                }
            }

            ToastService.Succes("Modèles enregistrés");
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Enregistrement impossible : " + ex.Message);
        }
    }

    // Aperçu en direct avec une commande fictive (même règle que NotificationService.Remplir)
    public static string ConstruireApercu(string? modele)
    {
        var devise = ParametresService.Devise;

        var texte = (modele ?? "")
            .Replace("{client}", "Awa Diallo")
            .Replace("{pressing}", ParametresService.NomPressing)
            .Replace("{ticket}", "42")
            .Replace("{total}", "5 000 " + devise)
            .Replace("{reste}", "2 000 " + devise)
            .Replace("{date_prevue}", DateTime.Today.AddDays(3).ToString("dd/MM/yyyy"))
            .Replace("{jours}", "5");

        return Regex.Replace(texte, @"\{[a-z_]+\}", "");
    }
}