using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Cintre.App.Controls;

// Bulle ronde de 56 px en bas à droite ; se balance quand le nombre de non lus augmente
public partial class ChatBubble : UserControl
{
    public static readonly DependencyProperty NonLusProperty = DependencyProperty.Register(
        nameof(NonLus), typeof(int), typeof(ChatBubble), new PropertyMetadata(0, SurNonLusChange));

    public static readonly DependencyProperty CommandeProperty = DependencyProperty.Register(
        nameof(Commande), typeof(ICommand), typeof(ChatBubble), new PropertyMetadata(null));

    public int NonLus
    {
        get => (int)GetValue(NonLusProperty);
        set => SetValue(NonLusProperty, value);
    }

    // Exécutée au clic (ouvre ou ferme le panneau)
    public ICommand? Commande
    {
        get => (ICommand?)GetValue(CommandeProperty);
        set => SetValue(CommandeProperty, value);
    }

    public ChatBubble()
    {
        InitializeComponent();
    }

    private static void SurNonLusChange(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bulle = (ChatBubble)d;
        int ancien = (int)e.OldValue;
        int nouveau = (int)e.NewValue;

        bulle.Pastille.Visibility = nouveau > 0 ? Visibility.Visible : Visibility.Collapsed;
        bulle.TxtNonLus.Text = nouveau > 99 ? "99+" : nouveau.ToString();

        if (nouveau > ancien)
            bulle.Balancer();
    }

    // Petit balancement de 0,7 s
    private void Balancer()
    {
        var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(700) };
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(-14, KeyTime.FromPercent(0.15)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(12, KeyTime.FromPercent(0.35)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(-8, KeyTime.FromPercent(0.55)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(4, KeyTime.FromPercent(0.8)));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        Balancement.BeginAnimation(RotateTransform.AngleProperty, animation);
    }

    private void Declencheur_Click(object sender, RoutedEventArgs e)
    {
        if (Commande?.CanExecute(null) == true)
            Commande.Execute(null);
    }
}