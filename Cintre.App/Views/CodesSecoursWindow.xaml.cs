using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cintre.App.Services;

namespace Cintre.App.Views;

// Affiche les 8 codes de secours UNE seule fois : à noter, imprimer ou enregistrer en PDF.
// La fenêtre ne se ferme pas tant que « Je les ai notés » n'est pas coché.
public partial class CodesSecoursWindow : Window
{
    private bool _peutFermer;

    public CodesSecoursWindow(string nomCompte, IReadOnlyList<string> codes)
    {
        InitializeComponent();

        TxtEntete.Text = $"Codes de secours Cintré : {nomCompte}";
        TxtDate.Text = "Générés le " + DateTime.Now.ToString("dd/MM/yyyy HH:mm");

        for (int i = 0; i < codes.Count; i++)
        {
            Grille.Children.Add(new TextBlock
            {
                Text = $"{i + 1}.  {Formater(codes[i])}",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 18,
                Foreground = Brushes.Black,
                Margin = new Thickness(0, 6, 16, 6)
            });
        }
    }

    // « ABCDE-FGHJK » : plus facile à recopier ; la saisie ignore le tiret
    private static string Formater(string code)
        => code.Length == 10 ? code[..5] + "-" + code[5..] : code;

    private void CaseNotes_Changed(object sender, RoutedEventArgs e)
    {
        _peutFermer = CaseNotes.IsChecked == true;
        if (BtnFermer != null) BtnFermer.IsEnabled = _peutFermer;
    }

    private void Fermer_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_peutFermer)
        {
            e.Cancel = true;
            TxtStatut.Text = "Coche « Je les ai notés » avant de fermer : ces codes ne seront plus affichés.";
            return;
        }
        base.OnClosing(e);
    }

    // Dessine la zone blanche en image JPEG (2x pour la netteté), puis l'enveloppe dans un PDF
    private byte[] GenererPdf()
    {
        int w = (int)Math.Ceiling(ZoneImpression.ActualWidth);
        int h = (int)Math.Ceiling(ZoneImpression.ActualHeight);
        const double echelle = 2;

        var rtb = new RenderTargetBitmap((int)(w * echelle), (int)(h * echelle),
                                         96 * echelle, 96 * echelle, PixelFormats.Pbgra32);
        var dessin = new DrawingVisual();
        using (var dc = dessin.RenderOpen())
            dc.DrawRectangle(new VisualBrush(ZoneImpression), null, new Rect(0, 0, w, h));
        rtb.Render(dessin);

        var encodeur = new JpegBitmapEncoder { QualityLevel = 95 };
        encodeur.Frames.Add(BitmapFrame.Create(rtb));
        using var flux = new MemoryStream();
        encodeur.Save(flux);

        return PdfMinimal.DepuisJpeg(flux.ToArray(), rtb.PixelWidth, rtb.PixelHeight, 150);
    }

    private void EnregistrerPdf_Click(object sender, RoutedEventArgs e)
    {
        var boite = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Enregistrer les codes de secours",
            Filter = "PDF (*.pdf)|*.pdf",
            FileName = "Codes-de-secours.pdf"
        };
        if (boite.ShowDialog() != true) return;

        try
        {
            File.WriteAllBytes(boite.FileName, GenererPdf());
            TxtStatut.Text = "PDF enregistré : " + boite.FileName + ". Il contient les codes en clair : garde-le en lieu sûr.";
        }
        catch (Exception ex)
        {
            TxtStatut.Text = "Impossible d'enregistrer le PDF : " + ex.Message;
        }
    }

    private void Imprimer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            BadgeService.OuvrirPdfTemporaire(GenererPdf(), "Codes-de-secours.pdf");
            TxtStatut.Text = "PDF ouvert : imprime-le à 100 % (taille réelle).";
        }
        catch (Exception ex)
        {
            TxtStatut.Text = "Impossible d'ouvrir le PDF : " + ex.Message;
        }
    }
}