using System.Globalization;
using System.IO;
using System.Text;

namespace Cintre.App.Services;

// Écrit un PDF d'une seule page contenant une image JPEG, sans bibliothèque ni licence à déclarer.
public static class PdfMinimal
{
    public static byte[] DepuisJpeg(byte[] jpeg, int largeurPx, int hauteurPx, double largeurMm = 80)
    {
        double largeurPt = largeurMm / 25.4 * 72;
        double hauteurPt = largeurPt * hauteurPx / largeurPx;
        string l = largeurPt.ToString("0.##", CultureInfo.InvariantCulture);
        string h = hauteurPt.ToString("0.##", CultureInfo.InvariantCulture);

        using var flux = new MemoryStream();
        var positions = new List<long>();

        void Ecrire(string texte) => flux.Write(Encoding.ASCII.GetBytes(texte));
        void Objet(string contenu)
        {
            positions.Add(flux.Position);
            Ecrire($"{positions.Count} 0 obj\n{contenu}\nendobj\n");
        }

        Ecrire("%PDF-1.4\n");
        Objet("<< /Type /Catalog /Pages 2 0 R >>");
        Objet("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Objet($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {l} {h}] /Resources << /XObject << /Im0 5 0 R >> >> /Contents 4 0 R >>");
        string dessin = $"q {l} 0 0 {h} 0 0 cm /Im0 Do Q";
        Objet($"<< /Length {dessin.Length} >>\nstream\n{dessin}\nendstream");

        // Objet 5 : l'image JPEG, en binaire
        positions.Add(flux.Position);
        Ecrire($"5 0 obj\n<< /Type /XObject /Subtype /Image /Width {largeurPx} /Height {hauteurPx} " +
               $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
        flux.Write(jpeg);
        Ecrire("\nendstream\nendobj\n");

        // Table des positions : chaque ligne fait exactement 20 octets
        long debutTable = flux.Position;
        Ecrire($"xref\n0 {positions.Count + 1}\n0000000000 65535 f \n");
        foreach (var p in positions)
            Ecrire($"{p:D10} 00000 n \n");
        Ecrire($"trailer\n<< /Size {positions.Count + 1} /Root 1 0 R >>\nstartxref\n{debutTable}\n%%EOF\n");

        return flux.ToArray();
    }
}