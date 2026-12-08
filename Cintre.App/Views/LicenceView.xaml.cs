using System.Windows.Controls;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class LicenceView : UserControl
{
    public LicenceView()
    {
        InitializeComponent();
        DataContext = new LicenceViewModel();
    }
}
