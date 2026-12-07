using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace Cintre.App.Views;

// Fenêtre d'export (S2-23) : ExportDialog.Afficher("caisse_2026-12-05", () => pdf, () => excel)
public partial class ExportDialog : Window
{
    private readonly string _nomBase;
    private readonly Func<byte[]> _pdf;
    private readonly Func<byte[]> _excel;
    private string? _cheminEnregistre;

    private ExportDialog(string nomFichier, Func<byte[]> pdf, Func<byte[]> excel)
    {
        InitializeComponent();
        _nomBase = Path.GetFileNameWithoutExtension(nomFichier);
        _pdf = pdf;
        _excel = excel;
    }

    // nomFichier : nom proposé par défaut, avec ou sans extension (l'extension suit le format choisi)
    public static void Afficher(string nomFichier, Func<byte[]> pdf, Func<byte[]> excel)
    {
        var fenetre = new ExportDialog(nomFichier, pdf, excel);
        var proprietaire = Application.Current?.MainWindow;
        if (proprietaire is { IsLoaded: true }) fenetre.Owner = proprietaire;
        fenetre.ShowDialog();
    }

    private void Pdf_Click(object sender, RoutedEventArgs e) => Exporter(true);

    private void Excel_Click(object sender, RoutedEventArgs e) => Exporter(false);

    private void Exporter(bool pdf)
    {
        TxtErreur.Text = "";
        string extension = pdf ? ".pdf" : ".xlsx";

        var boite = new SaveFileDialog
        {
            Title = "Enregistrer l'export",
            FileName = _nomBase + extension,
            DefaultExt = extension,
            AddExtension = true,
            Filter = pdf ? "Document PDF (*.pdf)|*.pdf" : "Classeur Excel (*.xlsx)|*.xlsx"
        };
        if (boite.ShowDialog(this) != true) return;

        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            byte[] octets = (pdf ? _pdf : _excel)();
            File.WriteAllBytes(boite.FileName, octets);

            _cheminEnregistre = boite.FileName;
            TxtChemin.Text = boite.FileName;
            PanneauChoix.Visibility = Visibility.Collapsed;
            PanneauSucces.Visibility = Visibility.Visible;
        }
        catch (IOException)
        {
            TxtErreur.Text = "Le fichier est ouvert dans un autre programme. Ferme-le ou choisis un autre nom.";
        }
        catch (Exception ex)
        {
            TxtErreur.Text = "Export impossible : " + ex.Message;
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private void Ouvrir_Click(object sender, RoutedEventArgs e)
    {
        if (_cheminEnregistre == null) return;
        try
        {
            Process.Start(new ProcessStartInfo(_cheminEnregistre) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Impossible d'ouvrir le fichier : " + ex.Message, "Export");
        }
    }

    private void Fermer_Click(object sender, RoutedEventArgs e) => Close();
}