#nullable disable
using System;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using Cintre.App.Helpers;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class DepotView : UserControl
{
    public DepotView()
    {
        InitializeComponent();
        DataContext = new DepotViewModel();
        Loaded += (s, e) => AnimationHelper.FadeIn(this);
    }
}

// Première lettre du nom, en majuscule, pour la pastille ronde d'un client.
public class InitialeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string texte = (value as string ?? "").Trim();
        return texte.Length == 0 ? "?" : texte.Substring(0, 1).ToUpper(culture);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}