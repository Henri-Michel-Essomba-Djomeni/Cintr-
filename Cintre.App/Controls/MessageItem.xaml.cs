using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Cintre.App.Models;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Controls;

// Un message du fil : bulle de texte, carte Ticket, bandeau d'alerte ou message de l'application avec boutons
public partial class MessageItem : UserControl
{
    private const double LargeurMax = 210;

    private static readonly JsonSerializerOptions OptionsJson = new() { PropertyNameCaseInsensitive = true };

    public static readonly DependencyProperty ExecuterActionCommandProperty = DependencyProperty.Register(
        nameof(ExecuterActionCommand), typeof(ICommand), typeof(MessageItem), new PropertyMetadata(null));

    public static readonly DependencyProperty OuvrirTicketCommandProperty = DependencyProperty.Register(
        nameof(OuvrirTicketCommand), typeof(ICommand), typeof(MessageItem), new PropertyMetadata(null));

    // Reçoit l'ActionRapide du bouton cliqué
    public ICommand? ExecuterActionCommand
    {
        get => (ICommand?)GetValue(ExecuterActionCommandProperty);
        set => SetValue(ExecuterActionCommandProperty, value);
    }

    // Reçoit le numéro de ticket de la carte cliquée
    public ICommand? OuvrirTicketCommand
    {
        get => (ICommand?)GetValue(OuvrirTicketCommandProperty);
        set => SetValue(OuvrirTicketCommandProperty, value);
    }

    public MessageItem()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Construire();
    }

    private void Construire()
    {
        Racine.Children.Clear();
        if (DataContext is not Message m) return;

        bool duSysteme = m.ExpediteurId == null;
        bool miens = !duSysteme && m.ExpediteurId == Session.UtilisateurCourant?.Id;

        FrameworkElement carte = m.Type switch
        {
            TypeMessage.Ticket => CreerCarteTicket(m),
            TypeMessage.Alerte or TypeMessage.Action => CreerBandeau(m, alerte: true),
            _ => duSysteme ? CreerBandeau(m, alerte: false) : CreerBulle(m, miens)
        };

        // Mes messages à droite, ceux des autres à gauche, ceux de l'application sur toute la largeur
        var alignement = duSysteme ? HorizontalAlignment.Stretch
                       : miens ? HorizontalAlignment.Right
                       : HorizontalAlignment.Left;
        carte.HorizontalAlignment = alignement;

        var legende = new TextBlock
        {
            Text = duSysteme || miens ? Heure(m.CreeLe) : $"{ChatViewModel.NomDe(m.ExpediteurId)} · {Heure(m.CreeLe)}",
            FontSize = 11,
            Margin = new Thickness(4, 3, 4, 0),
            HorizontalAlignment = alignement == HorizontalAlignment.Stretch ? HorizontalAlignment.Left : alignement
        };
        legende.SetResourceReference(TextBlock.ForegroundProperty, "TexteDiscretBrush");

        var pile = new StackPanel();
        pile.Children.Add(carte);
        pile.Children.Add(legende);
        Racine.Children.Add(pile);
    }

    private static string Heure(DateTime date)
        => date.Date == DateTime.Today ? date.ToString("HH:mm") : date.ToString("dd/MM HH:mm");

    // Message de texte : bulle de couleur primaire pour moi, bulle claire pour les autres
    private static FrameworkElement CreerBulle(Message m, bool miens)
    {
        var texte = new TextBlock { Text = m.Contenu, TextWrapping = TextWrapping.Wrap };
        if (miens) texte.Foreground = Brushes.White;
        else texte.SetResourceReference(TextBlock.ForegroundProperty, "TexteBrush");

        var bulle = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 8, 12, 8),
            MaxWidth = LargeurMax,
            Child = texte
        };
        bulle.SetResourceReference(Border.BackgroundProperty, miens ? "PrimaireBrush" : "FondBrush");
        return bulle;
    }

    // Carte Ticket : un clic ouvre la commande (ReferenceId = numéro de ticket)
    private FrameworkElement CreerCarteTicket(Message m)
    {
        var etiquette = new TextBlock { Text = "TICKET", FontSize = 11, FontWeight = FontWeights.Bold };
        etiquette.SetResourceReference(TextBlock.ForegroundProperty, "PrimaireBrush");

        var numero = new TextBlock { Text = m.ReferenceId ?? "", FontSize = 16, FontWeight = FontWeights.Bold };
        numero.SetResourceReference(TextBlock.ForegroundProperty, "TexteBrush");

        var pile = new StackPanel();
        pile.Children.Add(etiquette);
        pile.Children.Add(numero);

        if (!string.IsNullOrWhiteSpace(m.Contenu))
        {
            var texte = new TextBlock { Text = m.Contenu, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
            texte.SetResourceReference(TextBlock.ForegroundProperty, "TexteBrush");
            pile.Children.Add(texte);
        }

        var carte = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10, 12, 10),
            MaxWidth = LargeurMax,
            BorderThickness = new Thickness(1.5),
            Cursor = Cursors.Hand,
            ToolTip = "Ouvrir la commande",
            Child = pile
        };
        carte.SetResourceReference(Border.BackgroundProperty, "CarteBrush");
        carte.SetResourceReference(Border.BorderBrushProperty, "PrimaireBrush");

        carte.MouseLeftButtonUp += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(m.ReferenceId) && OuvrirTicketCommand?.CanExecute(m.ReferenceId) == true)
                OuvrirTicketCommand.Execute(m.ReferenceId);
        };
        return carte;
    }

    // Bandeau orange pour les alertes (avec boutons d'action s'il y en a), carte neutre pour un texte de l'application
    private FrameworkElement CreerBandeau(Message m, bool alerte)
    {
        var pile = new StackPanel();

        if (alerte)
        {
            var titre = new TextBlock { Text = "Alerte", FontSize = 12, FontWeight = FontWeights.SemiBold };
            titre.SetResourceReference(TextBlock.ForegroundProperty, "AlerteTexteBrush");
            pile.Children.Add(titre);
        }

        var texte = new TextBlock
        {
            Text = m.Contenu,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, alerte ? 2 : 0, 0, 0)
        };
        texte.SetResourceReference(TextBlock.ForegroundProperty, "TexteBrush");
        pile.Children.Add(texte);

        var actions = LireActions(m.Actions);
        if (actions.Count > 0)
        {
            var boutons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            for (int i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                var bouton = new Button
                {
                    Content = action.Libelle,
                    Margin = new Thickness(0, 0, 8, 6),
                    Padding = new Thickness(12, 5, 12, 5)
                };
                if (i == 0) bouton.SetResourceReference(StyleProperty, "BoutonPrimaire");   // la première action est la principale

                bouton.Click += (_, _) =>
                {
                    if (ExecuterActionCommand?.CanExecute(action) == true)
                        ExecuterActionCommand.Execute(action);
                };
                boutons.Children.Add(bouton);
            }
            pile.Children.Add(boutons);
        }

        var bandeau = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10), Child = pile };
        bandeau.SetResourceReference(Border.BackgroundProperty, alerte ? "AvertissementFondBrush" : "FondBrush");
        return bandeau;
    }

    // Les boutons d'action sont stockés en JSON dans le message ; un JSON illisible n'affiche simplement aucun bouton
    private static List<ActionRapide> LireActions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<ActionRapide>();
        try
        {
            return JsonSerializer.Deserialize<List<ActionRapide>>(json, OptionsJson) ?? new List<ActionRapide>();
        }
        catch (JsonException)
        {
            return new List<ActionRapide>();
        }
    }
}