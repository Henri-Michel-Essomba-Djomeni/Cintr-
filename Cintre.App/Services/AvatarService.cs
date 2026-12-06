using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cintre.App.Data;

namespace Cintre.App.Services;

// Propriétaire : Raïssa (S2-39)
// Image ronde d'un employé : sa photo, ou un rond coloré avec ses initiales s'il n'en a pas.
// Les images sont gardées en mémoire (une seule lecture en base par employé).
public static class AvatarService
{
    private static readonly Dictionary<int, BitmapSource> Cache = new();
    private static readonly object Verrou = new();

    public static BitmapSource ObtenirImage(int utilisateurId)
    {
        lock (Verrou)
        {
            if (Cache.TryGetValue(utilisateurId, out var deja)) return deja;
        }

        BitmapSource? image = null;
        string nom = "?";
        try
        {
            var octets = EmployeProfilRepository.ObtenirPhoto(utilisateurId);
            if (octets is { Length: > 0 })
                image = Decoder(octets);
            if (image == null)
                nom = EmployeProfilRepository.ObtenirNomUtilisateur(utilisateurId) ?? "?";
        }
        catch
        {
            // Base injoignable ou photo abîmée : on affiche les initiales, sans rien écrire dans un journal
        }

        image ??= DessinerInitiales(nom);
        lock (Verrou) { Cache[utilisateurId] = image; }
        return image;
    }

    // À appeler après un changement de photo
    public static void Invalider(int utilisateurId)
    {
        lock (Verrou) { Cache.Remove(utilisateurId); }
    }

    private static BitmapSource Decoder(byte[] octets)
    {
        using var flux = new MemoryStream(octets);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;   // lit tout de suite : on peut fermer le flux
        image.StreamSource = flux;
        image.EndInit();
        image.Freeze();
        return image;
    }

    // « Awa Tchoumi » -> « AT » ; un seul mot -> sa première lettre
    public static string Initiales(string nom)
    {
        var mots = nom.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (mots.Length == 0) return "?";
        if (mots.Length == 1) return char.ToUpperInvariant(mots[0][0]).ToString();
        return string.Concat(char.ToUpperInvariant(mots[0][0]), char.ToUpperInvariant(mots[^1][0]));
    }

    private static BitmapSource DessinerInitiales(string nom)
    {
        const int taille = 200;
        var fond = Application.Current?.TryFindResource("PrimaireFonceBrush") as Brush ?? Brushes.DarkCyan;

        var visuel = new DrawingVisual();
        using (var dc = visuel.RenderOpen())
        {
            dc.DrawEllipse(fond, null, new Point(taille / 2.0, taille / 2.0), taille / 2.0, taille / 2.0);
            var texte = new FormattedText(Initiales(nom), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                76, Brushes.White, 1.0);
            dc.DrawText(texte, new Point((taille - texte.Width) / 2, (taille - texte.Height) / 2));
        }

        var bitmap = new RenderTargetBitmap(taille, taille, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visuel);
        bitmap.Freeze();
        return bitmap;
    }
}
