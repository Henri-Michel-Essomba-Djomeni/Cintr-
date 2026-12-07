using System.Windows.Controls;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class AuditView : UserControl
{
    public AuditView()
    {
        InitializeComponent();
        DataContext = new AuditViewModel();
    }
}