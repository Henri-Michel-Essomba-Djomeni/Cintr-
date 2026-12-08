using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Cintre.App.ViewModels;
using Cintre.App.Models;

namespace Cintre.App.Controls;

// Panneau de 380 px qui glisse depuis la droite en 250 ms ; se ferme avec la croix ou Échap
public partial class ChatPanel : UserControl
{
    public static readonly DependencyProperty EstOuvertProperty = DependencyProperty.Register(
        nameof(EstOuvert), typeof(bool), typeof(ChatPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, SurEstOuvertChange));

    public bool EstOuvert
    {
        get => (bool)GetValue(EstOuvertProperty);
        set => SetValue(EstOuvertProperty, value);
    }

    public ChatPanel()
    {
        InitializeComponent();

        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ChatViewModel ancien)
                ancien.MessagesCourants.CollectionChanged -= SurMessagesChange;
            if (e.NewValue is ChatViewModel nouveau)
                nouveau.MessagesCourants.CollectionChanged += SurMessagesChange;
        };
    }

    private static void SurEstOuvertChange(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((ChatPanel)d).Animer((bool)e.NewValue);

    private void Animer(bool ouvrir)
    {
        var duree = TimeSpan.FromMilliseconds(250);

        if (ouvrir)
        {
            Visibility = Visibility.Visible;
            var entree = new DoubleAnimation(420, 0, duree) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            Glissement.BeginAnimation(TranslateTransform.XProperty, entree);
            Dispatcher.BeginInvoke(new Action(() => Saisie.Focus()), DispatcherPriority.Loaded);
        }
        else
        {
            var sortie = new DoubleAnimation(0, 420, duree) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            sortie.Completed += (_, _) => { if (!EstOuvert) Visibility = Visibility.Collapsed; };
            Glissement.BeginAnimation(TranslateTransform.XProperty, sortie);
        }
    }

    // Nouveau message : on descend en bas du fil. Les messages plus anciens s'ajoutent en haut : on ne bouge pas.
    private void SurMessagesChange(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add) return;
        if (e.NewStartingIndex == 0 && DataContext is ChatViewModel { MessagesCourants.Count: > 1 }) return;

        Dispatcher.BeginInvoke(new Action(() => Fil.ScrollToEnd()), DispatcherPriority.Background);
    }

    // Entrée envoie ; Maj+Entrée laisse le TextBox sauter une ligne
    private void Saisie_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || (Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;

        e.Handled = true;
        if (DataContext is ChatViewModel vm && vm.EnvoyerCommand.CanExecute(null))
            vm.EnvoyerCommand.Execute(null);
    }

    private void Fermer_Click(object sender, RoutedEventArgs e) => EstOuvert = false;
}