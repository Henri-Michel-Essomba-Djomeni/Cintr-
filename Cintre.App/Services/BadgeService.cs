using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cintre.App.Controls;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Raïssa (S2-40)
// Badge employé en PDF : recto + verso, 85,6 x 54 mm. Le QR contient UNIQUEMENT « CINTRE:B:<jeton> » :
// jamais de nom ni de téléphone (si le badge est perdu, il ne révèle rien).
public static class BadgeService
{
    public const string PrefixeQr = "CINTRE:B:";

    private const int Dpi = 300;
    private const double LargeurMm = 85.6, HauteurMm = 54;
    // Taille du badge en pixels à 300 dpi
    private const int BadgeLargeurPx = 1011, BadgeHauteurPx = 638;

    // PDF de 2 pages : recto puis verso, exactement 85,6 x 54 mm
    public static byte[] GenererBadge(int utilisateurId)
    {
        ExigerAdmin();
        var donnees = ConstruireDonnees(utilisateurId);
        var visuel = new BadgeVisuel();

        var recto = Rendre(visuel, donnees, true);
        var verso = Rendre(visuel, donnees, false);

        EmployeProfilRepository.MarquerBadgeGenere(utilisateurId);
        return PdfMinimal.DepuisJpegs(new[]
        {
            (EnJpeg(recto, 95), recto.PixelWidth, recto.PixelHeight),
            (EnJpeg(verso, 95), verso.PixelWidth, verso.PixelHeight)
        }, LargeurMm, HauteurMm);
    }

    // Planche A4 : 8 badges par page (2 colonnes x 4 lignes). Pour chaque page de recto, une page de verso
    // suit avec les colonnes inversées : en recto-verso (bord long), chaque verso tombe derrière son recto.
    public static byte[] GenererPlanche(IEnumerable<int> utilisateurIds)
    {
        ExigerAdmin();
        var visuel = new BadgeVisuel();
        var badges = new List<(BitmapSource recto, BitmapSource verso)>();
        foreach (var id in utilisateurIds)
        {
            var donnees = ConstruireDonnees(id);
            badges.Add((Rendre(visuel, donnees, true), Rendre(visuel, donnees, false)));
            EmployeProfilRepository.MarquerBadgeGenere(id);
        }
        if (badges.Count == 0)
            throw new InvalidOperationException("Aucun badge à imprimer.");

        var pages = new List<(byte[], int, int)>();
        for (int debut = 0; debut < badges.Count; debut += 8)
        {
            var groupe = badges.Skip(debut).Take(8).ToList();
            pages.Add(PageA4(groupe.Select(b => b.recto).ToList(), inverser: false));
            pages.Add(PageA4(groupe.Select(b => b.verso).ToList(), inverser: true));
        }
        return PdfMinimal.DepuisJpegs(pages, 210, 297);
    }

    // Texte du QR : seulement le préfixe et le jeton aléatoire
    public static string ObtenirContenuQr(int utilisateurId)
    {
        var profil = EmployeProfilRepository.CreerSiAbsent(utilisateurId);
        return PrefixeQr + profil.JetonBadge;
    }

    // Badge perdu : l'ancien QR ne fonctionne plus
    public static void RegenererJeton(int utilisateurId)
    {
        ExigerAdmin();
        EmployeProfilRepository.RegenererJeton(utilisateurId);
    }

    // Rassemble ce qu'affiche le badge (utilisé aussi par l'aperçu à l'écran)
    public static BadgeDonnees ConstruireDonnees(int utilisateurId)
    {
        ExigerAdmin();
        var ligne = EmployeProfilRepository.ObtenirLigne(utilisateurId)
                    ?? throw new UnauthorizedAccessException("Cet employé n'est pas dans votre pressing.");
        var profil = EmployeProfilRepository.CreerSiAbsent(utilisateurId);

        // Le logo enregistré est celui du pressing courant : on ne l'affiche que pour ses employés
        var logo = ligne.PressingId != null && ligne.PressingId == Session.PressingCourantId
            ? ParametresService.Logo
            : null;

        return new BadgeDonnees
        {
            UtilisateurId = utilisateurId,
            Nom = ligne.Nom,
            RoleLibelle = ligne.RoleLibelle,
            Matricule = profil.Matricule,
            PressingNom = ligne.PressingNom ?? ParametresService.NomPressing,
            Telephone = string.IsNullOrWhiteSpace(ligne.PressingTelephone) ? ParametresService.Telephone : ligne.PressingTelephone,
            Photo = AvatarService.ObtenirImage(utilisateurId),
            Logo = logo,
            Qr = QrHelper.GenererQr(PrefixeQr + profil.JetonBadge, 10)
        };
    }

    // Écrit le PDF dans le dossier temporaire et l'ouvre dans le lecteur PDF de Windows (impression à 100 %)
    public static void OuvrirPdfTemporaire(byte[] pdf, string nomFichier)
    {
        var chemin = Path.Combine(Path.GetTempPath(), nomFichier);
        File.WriteAllBytes(chemin, pdf);
        Process.Start(new ProcessStartInfo(chemin) { UseShellExecute = true });
    }

    // ---------- Rendu ----------

    // Dessine une face du badge en image à 300 dpi
    private static BitmapSource Rendre(BadgeVisuel visuel, BadgeDonnees donnees, bool recto)
    {
        visuel.Afficher(donnees, recto);
        var taille = new Size(BadgeVisuel.LargeurLogique, BadgeVisuel.HauteurLogique);
        visuel.Measure(taille);
        visuel.Arrange(new Rect(taille));
        visuel.UpdateLayout();

        int l = (int)Math.Round(BadgeVisuel.LargeurLogique * Dpi / 96.0);
        int h = (int)Math.Round(BadgeVisuel.HauteurLogique * Dpi / 96.0);
        var bitmap = new RenderTargetBitmap(l, h, Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(visuel);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte[] EnJpeg(BitmapSource image, int qualite)
    {
        var encodeur = new JpegBitmapEncoder { QualityLevel = qualite };
        encodeur.Frames.Add(BitmapFrame.Create(image));
        using var flux = new MemoryStream();
        encodeur.Save(flux);
        return flux.ToArray();
    }

    // Une page A4 à 300 dpi (2480 x 3508 px) avec jusqu'à 8 badges et un fin trait de coupe autour de chacun
    private static (byte[], int, int) PageA4(IReadOnlyList<BitmapSource> badges, bool inverser)
    {
        const int pageL = 2480, pageH = 3508;
        int margeX = (pageL - 2 * BadgeLargeurPx) / 2;
        int margeY = (pageH - 4 * BadgeHauteurPx) / 2;
        var trait = new Pen(Brushes.LightGray, 2);
        trait.Freeze();

        var dessin = new DrawingVisual();
        using (var dc = dessin.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, pageL, pageH));
            for (int i = 0; i < badges.Count; i++)
            {
                int colonne = i % 2, ligne = i / 2;
                if (inverser) colonne = 1 - colonne;
                var zone = new Rect(margeX + colonne * BadgeLargeurPx, margeY + ligne * BadgeHauteurPx,
                                    BadgeLargeurPx, BadgeHauteurPx);
                dc.DrawImage(badges[i], zone);
                dc.DrawRectangle(null, trait, zone);
            }
        }

        var page = new RenderTargetBitmap(pageL, pageH, 96, 96, PixelFormats.Pbgra32);
        page.Render(dessin);
        page.Freeze();
        return (EnJpeg(page, 90), pageL, pageH);
    }

    private static void ExigerAdmin()
    {
        if (!Session.EstSuperAdmin && !Session.EstAdmin)
            throw new UnauthorizedAccessException("Seul un administrateur peut gérer les badges.");
    }
}
