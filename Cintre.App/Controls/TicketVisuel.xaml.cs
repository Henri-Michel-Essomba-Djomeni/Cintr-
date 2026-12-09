#nullable disable
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Cintre.App.Models;

namespace Cintre.App.Controls;

// T53 : mise en page unique du ticket (largeur 380 px, fond blanc).
// Utilisée pour l'impression, l'export PNG et l'export PDF.
public partial class TicketVisuel : UserControl
{
    private static readonly CultureInfo Fr = new CultureInfo("fr-FR");

    public TicketVisuel()
    {
        InitializeComponent();
    }

    // Remplit le ticket avec les données. Ne lève jamais d'exception si
    // le logo, le QR, l'adresse ou le téléphone sont absents.
    public void Remplir(TicketDonnees d)
    {
        Commande c = d.Commande;

        if (d.Logo != null)
        {
            ImgLogo.Source = d.Logo;
            ImgLogo.Visibility = Visibility.Visible;
        }

        TxtNom.Text = d.NomPressing;
        MontrerSiRempli(TxtAdresse, d.Adresse);
        MontrerSiRempli(TxtTelephone, d.Telephone);

        TxtNumero.Text = c.NumeroTicket;

        if (d.Qr != null)
        {
            ImgQr.Source = d.Qr;
            ImgQr.Visibility = Visibility.Visible;
            TxtMentionQr.Visibility = Visibility.Visible;
        }

        TxtDate.Text = "Date : " + c.DateDepot.ToString("dd/MM/yyyy HH:mm", Fr);
        TxtClient.Text = "Client : " + c.ClientNom;
        TxtUrgent.Visibility = c.Urgent ? Visibility.Visible : Visibility.Collapsed;

        // Articles : description à gauche, sous-total à droite
        PanneauLignes.Children.Clear();
        if (c.Lignes != null)
        {
            foreach (var l in c.Lignes)
            {
                string texte = $"{l.Quantite} x {l.TypeVetementNom} - {l.ServiceNom}";
                if (!string.IsNullOrWhiteSpace(l.Couleur)) texte += $" ({l.Couleur})";
                PanneauLignes.Children.Add(Rangee(texte, Montant(l.SousTotal, d.Devise), false));
            }
        }

        // Totaux
        PanneauTotaux.Children.Clear();
        if (c.RemisePourcent > 0)
            PanneauTotaux.Children.Add(Rangee("Remise fidélité", "-" + c.RemisePourcent.ToString("0.##", Fr) + " %", false));
        PanneauTotaux.Children.Add(Rangee("TOTAL", Montant(c.MontantTotal, d.Devise), true));
        if (c.MontantPaye > 0)
        {
            PanneauTotaux.Children.Add(Rangee("Déjà payé", Montant(c.MontantPaye, d.Devise), false));
            PanneauTotaux.Children.Add(Rangee("Reste à payer", Montant(c.MontantTotal - c.MontantPaye, d.Devise), true));
        }

        TxtRetrait.Text = c.DatePrevue.ToString("dddd dd/MM/yyyy", Fr);
    }

    private static void MontrerSiRempli(TextBlock bloc, string texte)
    {
        bloc.Text = texte;
        bloc.Visibility = string.IsNullOrWhiteSpace(texte) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string Montant(decimal valeur, string devise)
    {
        return valeur.ToString("N0", Fr) + " " + devise;
    }

    // Une ligne à deux colonnes en Star 3:1 (ne jamais mélanger Star et pixels)
    private static Grid Rangee(string gauche, string droite, bool gras)
    {
        var poids = gras ? FontWeights.Bold : FontWeights.Normal;
        var grille = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grille.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        grille.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var texteGauche = new TextBlock { Text = gauche, FontWeight = poids, TextWrapping = TextWrapping.Wrap };
        var texteDroite = new TextBlock
        {
            Text = droite,
            FontWeight = poids,
            TextAlignment = TextAlignment.Right,
            Margin = new Thickness(6, 0, 0, 0)
        };
        Grid.SetColumn(texteDroite, 1);

        grille.Children.Add(texteGauche);
        grille.Children.Add(texteDroite);
        return grille;
    }
}
