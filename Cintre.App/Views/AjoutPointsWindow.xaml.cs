using System.Windows;
using Cintre.App.Services;

namespace Cintre.App.Views;

// Ajoute des points manuels (-10 à +10) avec un motif obligatoire. L'ajout est journalisé.
public partial class AjoutPointsWindow : Window
{
    private readonly int _utilisateurId;

    public AjoutPointsWindow(int utilisateurId, string nom)
    {
        InitializeComponent();
        _utilisateurId = utilisateurId;
        TxtTitre.Text = $"Points pour {nom}";
    }

    private void Curseur_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtValeur == null) return;
        int v = (int)Math.Round(e.NewValue);
        TxtValeur.Text = v > 0 ? $"+{v}" : v.ToString();
    }

    private void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        int points = (int)Math.Round(Curseur.Value);
        if (points == 0)
        {
            TxtErreur.Text = "Choisissez un nombre de points différent de 0.";
            return;
        }
        if (ChampMotif.Text.Trim().Length < 10)
        {
            TxtErreur.Text = "Le motif est obligatoire : écrivez au moins 10 caractères.";
            return;
        }

        try
        {
            NotationService.AjouterPoints(_utilisateurId, points, ChampMotif.Text);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            TxtErreur.Text = ex.Message;
        }
    }
}
