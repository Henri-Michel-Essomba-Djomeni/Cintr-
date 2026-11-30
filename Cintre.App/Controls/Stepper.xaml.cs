#nullable disable
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Cintre.App.Controls;

// Indicateur d'étapes : pastilles reliées par un trait.
// Étape courante pleine, étapes passées avec une coche, suivantes grises.
public partial class Stepper : UserControl
{
    public static readonly DependencyProperty EtapeCouranteProperty =
        DependencyProperty.Register(nameof(EtapeCourante), typeof(int), typeof(Stepper),
            new PropertyMetadata(1, (d, e) => ((Stepper)d).Reconstruire()));

    public static readonly DependencyProperty EtapesProperty =
        DependencyProperty.Register(nameof(Etapes), typeof(string[]), typeof(Stepper),
            new PropertyMetadata(new[] { "Client", "Articles", "Récapitulatif" },
                (d, e) => ((Stepper)d).Reconstruire()));

    public int EtapeCourante
    {
        get => (int)GetValue(EtapeCouranteProperty);
        set => SetValue(EtapeCouranteProperty, value);
    }

    public string[] Etapes
    {
        get => (string[])GetValue(EtapesProperty);
        set => SetValue(EtapesProperty, value);
    }

    public Stepper()
    {
        InitializeComponent();
        Loaded += (s, e) => Reconstruire();
    }

    private Brush Pinceau(string cle)
    {
        return TryFindResource(cle) as Brush ?? Brushes.Transparent;
    }

    private void Reconstruire()
    {
        if (Conteneur == null) return;

        Conteneur.Children.Clear();
        Conteneur.ColumnDefinitions.Clear();

        string[] etapes = Etapes ?? new string[0];
        for (int i = 0; i < etapes.Length; i++)
        {
            if (i > 0)
            {
                Conteneur.ColumnDefinitions.Add(
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var trait = new Border
                {
                    Height = 2,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(8, 15, 8, 0),
                    Background = Pinceau(i < EtapeCourante ? "PrimaireBrush" : "BordureBrush")
                };
                Grid.SetColumn(trait, Conteneur.ColumnDefinitions.Count - 1);
                Conteneur.Children.Add(trait);
            }

            Conteneur.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var etape = CreerEtape(i + 1, etapes[i]);
            Grid.SetColumn(etape, Conteneur.ColumnDefinitions.Count - 1);
            Conteneur.Children.Add(etape);
        }
    }

    private UIElement CreerEtape(int numero, string texte)
    {
        bool faite = numero < EtapeCourante;
        bool active = numero == EtapeCourante;

        var pastille = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Pinceau(faite || active ? "PrimaireBrush" : "BordureBrush")
        };

        if (faite)
        {
            pastille.Child = CreerCoche();
        }
        else
        {
            pastille.Child = new TextBlock
            {
                Text = numero.ToString(),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Pinceau(active ? "CarteBrush" : "TexteDiscretBrush")
            };
        }

        var libelle = new TextBlock
        {
            Text = texte,
            FontSize = 12,
            FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = Pinceau(active || faite ? "TexteBrush" : "TexteDiscretBrush")
        };

        var pile = new StackPanel();
        pile.Children.Add(pastille);
        pile.Children.Add(libelle);
        return pile;
    }

    private UIElement CreerCoche()
    {
        var trace = new System.Windows.Shapes.Path
        {
            Data = TryFindResource("IconCoche") as Geometry,
            Stroke = Pinceau("CarteBrush"),
            StrokeThickness = 2.4,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };

        var canevas = new Canvas { Width = 24, Height = 24 };
        canevas.Children.Add(trace);

        return new Viewbox
        {
            Width = 16,
            Height = 16,
            Child = canevas,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }
}