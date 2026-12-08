using System.Windows;
using System.Windows.Controls;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class ModelesMessagesView : UserControl
{
    // Dernière zone de texte où le curseur se trouvait (pour insérer une variable)
    private TextBox? _derniereZone;

    public ModelesMessagesView()
    {
        InitializeComponent();
        DataContext = new ModelesMessagesViewModel();
    }

    private void Zone_GotFocus(object sender, RoutedEventArgs e)
    {
        _derniereZone = sender as TextBox;
    }

    // Clic sur une pastille : insère la variable à la position du curseur
    private void Variable_Click(object sender, RoutedEventArgs e)
    {
        if (_derniereZone is null || sender is not Button bouton || bouton.Content is not string variable)
            return;

        var position = _derniereZone.SelectionStart;
        _derniereZone.SelectedText = variable;
        _derniereZone.SelectionStart = position + variable.Length;
        _derniereZone.SelectionLength = 0;
        _derniereZone.Focus();
    }
}