#nullable disable
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using Cintre.App.Controls;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.Services
{
    // Propriétaire : Hugo
    // Génère, imprime et exporte le ticket remis au client au dépôt (règle 8.1 pour le numéro).
    // T53 : la mise en page est faite une seule fois, dans Controls/TicketVisuel.
    public static class TicketService
    {
        // Rassemble toutes les données du ticket. Ne lève jamais d'exception :
        // sans paramètres de Belvian ou sans QR, le ticket reste complet.
        public static TicketDonnees ConstruireDonnees(Commande c, Client client)
        {
            var donnees = new TicketDonnees
            {
                Commande = c,
                Client = client,
                NomPressing = Lire(() => ParametresService.NomPressing, "Cintré"),
                Adresse = Lire(() => ParametresService.Adresse, ""),
                Telephone = Lire(() => ParametresService.Telephone, ""),
                Devise = Lire(() => ParametresService.Devise, "FCFA")
            };

            // QR code du numéro de ticket (T34). Si la génération échoue, pas de QR.
            if (!string.IsNullOrWhiteSpace(c.NumeroTicket))
            {
                try
                {
                    donnees.Qr = QrHelper.GenererQr(c.NumeroTicket);
                }
                catch
                {
                    // pas de QR : le ticket reste imprimable sans lui
                }
            }

            // Logo du pressing : branché à l'étape suivante (voir T58)

            return donnees;
        }

        // Ouvre la fenêtre d'impression Windows et imprime le ticket.
        public static void Imprimer(Commande c)
        {
            Imprimer(c, null);
        }



public static void Imprimer(Commande c, Client client)
        {

            var dialogue = new PrintDialog();
            if (dialogue.ShowDialog() != true) return; // l'utilisateur a annulé

            var visuel = new TicketVisuel();
            visuel.Remplir(ConstruireDonnees(c, client));

            // Le ticket fait 380 px de large : on le réduit si le papier est plus étroit
            double largeurPapier = dialogue.PrintableAreaWidth;
            if (largeurPapier > 0 && largeurPapier < visuel.Width)
            {
                double echelle = largeurPapier / visuel.Width;
                visuel.LayoutTransform = new ScaleTransform(echelle, echelle);
            }

            visuel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            visuel.Arrange(new Rect(new Point(0, 0), visuel.DesiredSize));
            visuel.UpdateLayout();

            dialogue.PrintVisual(visuel, "Ticket " + c.NumeroTicket);
        }

        // Image PNG du ticket (x2 = 192 dpi), prête à être collée ou envoyée.
        public static byte[] GenererImagePng(Commande c, Client client)
        {
            return SurLeThreadUi(() =>
            {
                var visuel = new TicketVisuel();
                visuel.Remplir(ConstruireDonnees(c, client));

                RenderTargetBitmap bitmap = Rendre(visuel, 2);

                // 24 bits sans transparence : lu sans souci par tous les lecteurs et par le PDF
                var opaque = new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0);

                var encodeur = new PngBitmapEncoder();
                encodeur.Frames.Add(BitmapFrame.Create(opaque));
                using var flux = new MemoryStream();
                encodeur.Save(flux);
                return flux.ToArray();
            });
        }

        // PDF du ticket : une page de 80 mm de large, l'image du ticket placée dessus.
        public static byte[] GenererPdf(Commande c, Client client)
        {
            byte[] png = GenererImagePng(c, client);
            PdfSharp.PdfSharpLicense.SetAgplLicense();
            using var document = new PdfDocument();
            document.Info.Title = "Ticket " + c.NumeroTicket;

            using var fluxImage = new MemoryStream(png);
            using XImage image = XImage.FromStream(fluxImage);

            XUnit largeur = XUnit.FromMillimeter(80);
            double largeurPt = largeur.Point;
            double hauteurPt = largeurPt * image.PixelHeight / image.PixelWidth;

            PdfPage page = document.AddPage();
            page.Width = largeur;
            page.Height = XUnit.FromPoint(hauteurPt);

            using (XGraphics gfx = XGraphics.FromPdfPage(page))
            {
                gfx.DrawImage(image, 0, 0, largeurPt, hauteurPt);
            }

            using var sortie = new MemoryStream();
            document.Save(sortie, false);
            return sortie.ToArray();
        }

        // ---------- Petits outils ----------

        // Dessine un élément WPF dans une image (échelle 2 = 192 dpi)
        private static RenderTargetBitmap Rendre(FrameworkElement element, double echelle)
        {
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            element.Arrange(new Rect(new Point(0, 0), element.DesiredSize));
            element.UpdateLayout();

            int largeur = (int)Math.Ceiling(element.ActualWidth * echelle);
            int hauteur = (int)Math.Ceiling(element.ActualHeight * echelle);

            var bitmap = new RenderTargetBitmap(largeur, hauteur, 96 * echelle, 96 * echelle, PixelFormats.Pbgra32);
            bitmap.Render(element);
            return bitmap;
        }

        // Le dessin WPF doit se faire sur le thread de l'interface
        private static T SurLeThreadUi<T>(Func<T> action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess()) return action();
            return dispatcher.Invoke(action);
        }

        // Lit un paramètre sans jamais planter (le service de Belvian peut ne pas être prêt)
        private static string Lire(Func<string> lecture, string parDefaut)
        {
            try
            {
                var v = lecture();
                return string.IsNullOrWhiteSpace(v) ? parDefaut : v;
            }
            catch
            {
                return parDefaut;
            }
        }
    }
}
