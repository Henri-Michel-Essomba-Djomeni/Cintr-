#nullable disable
using System;
using System.Windows;
using System.Windows.Controls;

namespace Cintre.App.Controls;

// Sélecteur de quantité : boutons − et +, valeur bornée entre Minimum et Maximum.
public partial class QuantiteSpinner : UserControl
{
    public static readonly DependencyProperty ValeurProperty =
        DependencyProperty.Register(nameof(Valeur), typeof(int), typeof(QuantiteSpinner),
            new FrameworkPropertyMetadata(1,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                (d, e) => ((QuantiteSpinner)d).MettreAJourBoutons(),
                (d, v) => ((QuantiteSpinner)d).Borner((int)v)));

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(int), typeof(QuantiteSpinner),
            new PropertyMetadata(1, (d, e) => d.CoerceValue(ValeurProperty)));

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(int), typeof(QuantiteSpinner),
            new PropertyMetadata(99, (d, e) => d.CoerceValue(ValeurProperty)));

    public int Valeur
    {
        get => (int)GetValue(ValeurProperty);
        set => SetValue(ValeurProperty, value);
    }

    public int Minimum
    {
        get => (int)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public int Maximum
    {
        get => (int)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public QuantiteSpinner()
    {
        InitializeComponent();
        Loaded += (s, e) => MettreAJourBoutons();
    }

    private int Borner(int valeur)
    {
        return Math.Min(Maximum, Math.Max(Minimum, valeur));
    }

    private void MettreAJourBoutons()
    {
        if (BoutonMoins == null || BoutonPlus == null) return;
        BoutonMoins.IsEnabled = Valeur > Minimum;
        BoutonPlus.IsEnabled = Valeur < Maximum;
    }

    private void Moins_Click(object sender, RoutedEventArgs e)
    {
        Valeur = Valeur - 1;
    }

    private void Plus_Click(object sender, RoutedEventArgs e)
    {
        Valeur = Valeur + 1;
    }
}