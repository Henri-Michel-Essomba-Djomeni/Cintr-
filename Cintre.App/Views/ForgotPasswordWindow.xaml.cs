using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

public partial class ForgotPasswordWindow : Window
{
    private readonly ForgotPasswordViewModel _vm;
    private readonly TextBox[] _cases;

    public ForgotPasswordWindow(string loginInitial = "")
    {
        InitializeComponent();

        _vm = new ForgotPasswordViewModel(loginInitial);
        DataContext = _vm;

        // Les six cases du code : chiffres seulement, passage automatique à la suivante, collage
        _cases = new[] { Case1, Case2, Case3, Case4, Case5, Case6 };
        foreach (var c in _cases)
        {
            c.PreviewTextInput += Case_PreviewTextInput;
            c.PreviewKeyDown += Case_PreviewKeyDown;
            c.TextChanged += Case_TextChanged;
            DataObject.AddPastingHandler(c, Case_Collage);
        }

        // Un PasswordBox ne se lie pas directement : on recopie à la main
        MdpNouveau.PasswordChanged += (_, _) =>
        {
            _vm.NouveauMotDePasse = MdpNouveau.Password;
            _vm.MettreAJourForce();
        };
        MdpConfirmation.PasswordChanged += (_, _) => _vm.ConfirmationMotDePasse = MdpConfirmation.Password;

        // Mêmes propriétés pour le panneau du super administrateur : un seul panneau est visible à la fois
        MdpSaNouveau.PasswordChanged += (_, _) =>
        {
            _vm.NouveauMotDePasse = MdpSaNouveau.Password;
            _vm.MettreAJourForce();
        };
        MdpSaConfirmation.PasswordChanged += (_, _) => _vm.ConfirmationMotDePasse = MdpSaConfirmation.Password;

        _vm.EffacerMotsDePasse += () =>
        {
            MdpNouveau.Clear();
            MdpConfirmation.Clear();
            MdpSaNouveau.Clear();
            MdpSaConfirmation.Clear();
        };

        _vm.EtapeChangee += AnimerEtape;
        _vm.Termine += Close;               // après la coche verte, on revient à la connexion
        Closed += (_, _) => _vm.Arreter();
    }

    private void Case_PreviewTextInput(object sender, TextCompositionEventArgs e)
        => e.Handled = e.Text.Length == 0 || !e.Text.All(char.IsDigit);

    private void Case_TextChanged(object sender, TextChangedEventArgs e)
    {
        var caseActuelle = (TextBox)sender;
        var index = Array.IndexOf(_cases, caseActuelle);

        _vm.Code = string.Concat(_cases.Select(c => c.Text));

        if (caseActuelle.Text.Length == 1 && index < _cases.Length - 1)
            _cases[index + 1].Focus();
    }

    private void Case_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var caseActuelle = (TextBox)sender;
        var index = Array.IndexOf(_cases, caseActuelle);

        if (e.Key == Key.Back && caseActuelle.Text.Length == 0 && index > 0)
        {
            _cases[index - 1].Clear();
            _cases[index - 1].Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Left && index > 0)
        {
            _cases[index - 1].Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Right && index < _cases.Length - 1)
        {
            _cases[index + 1].Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Space)
        {
            e.Handled = true;
        }
    }

    // Un code collé remplit les six cases
    private void Case_Collage(object sender, DataObjectPastingEventArgs e)
    {
        var texte = e.DataObject.GetData(DataFormats.UnicodeText) as string ?? "";
        e.CancelCommand();

        var chiffres = new string(texte.Where(char.IsDigit).Take(6).ToArray());
        if (chiffres.Length == 0) return;

        for (var i = 0; i < _cases.Length; i++)
            _cases[i].Text = i < chiffres.Length ? chiffres[i].ToString() : "";

        _cases[chiffres.Length - 1].Focus();
    }

    // Petite animation d'apparition à chaque changement d'étape
    private void AnimerEtape()
    {
        var panneau = _vm.EstEtape1 ? PanneauEtape1
                    : _vm.EstEtape2 ? PanneauEtape2
                    : _vm.EstModeSuperAdmin ? PanneauSuperAdmin
                    : PanneauSucces;
        panneau.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));

        if (_vm.EstEtape2)
            Case1.Focus();
    }
}