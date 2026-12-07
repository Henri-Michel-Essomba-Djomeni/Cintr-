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

    // PDF de plusieurs pages (une image JPEG par page), toutes à la taille EXACTE largeurMm x hauteurMm.
    // Sert aux badges (85,6 x 54 mm) et aux planches A4 (210 x 297 mm).
    public static byte[] DepuisJpegs(IReadOnlyList<(byte[] jpeg, int largeurPx, int hauteurPx)> pages,
                                     double largeurMm, double hauteurMm)
    {
        string l = (largeurMm / 25.4 * 72).ToString("0.##", CultureInfo.InvariantCulture);
        string h = (hauteurMm / 25.4 * 72).ToString("0.##", CultureInfo.InvariantCulture);

        using var flux = new MemoryStream();
        var positions = new Dictionary<int, long>();

        void Ecrire(string texte) => flux.Write(Encoding.ASCII.GetBytes(texte));
        void Objet(int numero, string contenu)
        {
            positions[numero] = flux.Position;
            Ecrire($"{numero} 0 obj\n{contenu}\nendobj\n");
        }

        // Numéros : 1 catalogue, 2 liste des pages, puis 3 objets par page (page, contenu, image)
        var enfants = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{3 + 3 * i} 0 R"));
        Ecrire("%PDF-1.4\n");
        Objet(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Objet(2, $"<< /Type /Pages /Kids [{enfants}] /Count {pages.Count} >>");

        for (int i = 0; i < pages.Count; i++)
        {
            int np = 3 + 3 * i, nc = np + 1, ni = np + 2;
            var (jpeg, wPx, hPx) = pages[i];
            Objet(np, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {l} {h}] /Resources << /XObject << /Im0 {ni} 0 R >> >> /Contents {nc} 0 R >>");
            string dessin = $"q {l} 0 0 {h} 0 0 cm /Im0 Do Q";
            Objet(nc, $"<< /Length {dessin.Length} >>\nstream\n{dessin}\nendstream");

            positions[ni] = flux.Position;
            Ecrire($"{ni} 0 obj\n<< /Type /XObject /Subtype /Image /Width {wPx} /Height {hPx} " +
                   $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
            flux.Write(jpeg);
            Ecrire("\nendstream\nendobj\n");
        }

        int total = 2 + 3 * pages.Count;
        long debutTable = flux.Position;
        Ecrire($"xref\n0 {total + 1}\n0000000000 65535 f \n");
        for (int n = 1; n <= total; n++)
            Ecrire($"{positions[n]:D10} 00000 n \n");
        Ecrire($"trailer\n<< /Size {total + 1} /Root 1 0 R >>\nstartxref\n{debutTable}\n%%EOF\n");

        return flux.ToArray();
    }
}
