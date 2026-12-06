using System.IO;
using System.Windows;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.Views;

// Aperçu du badge d'un employé : enregistrer en PDF, imprimer, régénérer le jeton (badge perdu)
public partial class BadgeWindow : Window
{
    private readonly int _utilisateurId;
    private BadgeDonnees _donnees = new();

    public BadgeWindow(int utilisateurId, string nom)
    {
        InitializeComponent();
        _utilisateurId = utilisateurId;
        TxtTitre.Text = $"Badge de {nom}";
        Rafraichir();
    }

    private void Rafraichir()
    {
        try
        {
            _donnees = BadgeService.ConstruireDonnees(_utilisateurId);
            ApercuRecto.Afficher(_donnees, true);
            ApercuVerso.Afficher(_donnees, false);
        }
        catch (Exception ex)
        {
            TxtStatut.Text = "Impossible d'afficher le badge : " + ex.Message;
        }
    }

    private void EnregistrerPdf_Click(object sender, RoutedEventArgs e)
    {
        var boite = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Enregistrer le badge",
            Filter = "PDF (*.pdf)|*.pdf",
            FileName = $"Badge-{_donnees.Matricule}.pdf"
        };
        if (boite.ShowDialog() != true) return;

        try
        {
            File.WriteAllBytes(boite.FileName, BadgeService.GenererBadge(_utilisateurId));
            TxtStatut.Text = "Badge enregistré : " + boite.FileName;
        }
        catch (Exception ex)
        {
            TxtStatut.Text = "Impossible d'enregistrer le badge : " + ex.Message;
        }
    }

    // Ouvre le PDF dans le lecteur de Windows : on l'imprime de là, à 100 % (taille réelle)
    private void Imprimer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            BadgeService.OuvrirPdfTemporaire(BadgeService.GenererBadge(_utilisateurId), $"Badge-{_donnees.Matricule}.pdf");
            TxtStatut.Text = "PDF ouvert. Imprimez-le à 100 % (taille réelle), sans « ajuster à la page ».";
        }
        catch (Exception ex)
        {
            TxtStatut.Text = "Impossible d'ouvrir le badge : " + ex.Message;
        }
    }

    private void Regenerer_Click(object sender, RoutedEventArgs e)
    {
        if (!MessageService.Confirmer(
                "Régénérer le badge ? L'ancien badge ne fonctionnera plus : il faudra imprimer le nouveau.",
                "Régénérer", danger: true))
            return;

        try
        {
            BadgeService.RegenererJeton(_utilisateurId);
            Rafraichir();
            TxtStatut.Text = "Nouveau jeton créé : l'ancien badge est désormais invalide.";
        }
        catch (Exception ex)
        {
            TxtStatut.Text = "Impossible de régénérer le badge : " + ex.Message;
        }
    }
}
