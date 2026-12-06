using System.Globalization;
using System.Windows;
using Cintre.App.Data;
using Cintre.App.Services;
using Cintre.App.ViewModels;

namespace Cintre.App.Views;

// Corrige l'arrivée et le départ d'un pointage (administrateurs). La correction est journalisée.
public partial class CorrectionPointageWindow : Window
{
    private readonly LignePointage _ligne;

    public CorrectionPointageWindow(LignePointage ligne)
    {
        InitializeComponent();
        _ligne = ligne;
        TxtTitre.Text = $"Pointage de {ligne.Nom}";
        TxtJour.Text = ligne.Jour.ToString("dddd d MMMM yyyy", new CultureInfo("fr-FR"));
        ChampArrivee.Text = ligne.ArriveeDate?.ToString("HH:mm") ?? "";
        ChampDepart.Text = ligne.DepartDate?.ToString("HH:mm") ?? "";
    }

    private void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (!LireHeure(ChampArrivee.Text, out var arrivee))
        {
            TxtErreur.Text = "Heure d'arrivée invalide : écrivez par exemple 08:15.";
            return;
        }

        TimeSpan? depart = null;
        if (!string.IsNullOrWhiteSpace(ChampDepart.Text))
        {
            if (!LireHeure(ChampDepart.Text, out var d))
            {
                TxtErreur.Text = "Heure de départ invalide : écrivez par exemple 17:30.";
                return;
            }
            depart = d;
        }

        try
        {
            var auteur = Session.UtilisateurCourant?.Id ?? 0;
            PointageRepository.Corriger((int)_ligne.PointageId!.Value, _ligne.Jour + arrivee,
                depart == null ? null : _ligne.Jour + depart.Value, auteur);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            TxtErreur.Text = ex.Message;
        }
    }

    private static bool LireHeure(string texte, out TimeSpan heure)
        => TimeSpan.TryParseExact(texte.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out heure)
           && heure < TimeSpan.FromDays(1);
}
