using System.Globalization;
using System.IO;
using ClosedXML.Excel;

namespace Cintre.App.Services;

// Exports Excel (S2-22) : vrais nombres et vraies dates (triables, sommables), filtre automatique, en-tête figé
public static class ExportExcelService
{
    private const string Teal = "#0E7C86";
    private const string Gris = "#6B7A8C";
    private const int LigneEntete = 4;   // lignes 1-2 : titre et sous-titre, ligne 3 vide

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    public static byte[] GenererTableau(string titre, string[] colonnes, IEnumerable<object?[]> lignes)
        => Construire(titre, ParametresService.NomPressing, colonnes, lignes, false);

    // Rapport de caisse d'une journée : totaux par mode de paiement
    public static byte[] GenererRapportCaisse(DateTime jour)
    {
        var resume = CaisseService.ObtenirResumeJournee(jour);
        var lignes = new List<object?[]>
        {
            new object?[] { "Espèces", resume.TotalEspeces },
            new object?[] { "Mobile Money", resume.TotalMobileMoney },
            new object?[] { "Carte", resume.TotalCarte },
            new object?[] { "TOTAL DE LA JOURNÉE", resume.Total }
        };

        return Construire(
            "Rapport de caisse",
            ParametresService.NomPressing + "  ·  " + jour.ToString("dddd d MMMM yyyy", Francais),
            new[] { "Mode de paiement", "Montant" },
            lignes,
            true);
    }

    private static byte[] Construire(string titre, string sousTitre, string[] colonnes,
        IEnumerable<object?[]> lignes, bool derniereLigneEnGras)
    {
        var donnees = lignes.ToList();
        using var classeur = new XLWorkbook();
        var feuille = classeur.Worksheets.Add(NomFeuille(titre));

        // Titre et sous-titre
        feuille.Cell(1, 1).Value = titre;
        feuille.Cell(1, 1).Style.Font.Bold = true;
        feuille.Cell(1, 1).Style.Font.FontSize = 16;
        feuille.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml(Teal);
        feuille.Cell(2, 1).Value = sousTitre;
        feuille.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml(Gris);

        // Une colonne est « numérique » si sa première valeur non vide est un nombre
        var numerique = new bool[colonnes.Length];
        for (int i = 0; i < colonnes.Length; i++)
        {
            var premiere = donnees.Select(l => i < l.Length ? l[i] : null).FirstOrDefault(v => v != null);
            numerique[i] = premiere is decimal or int or long or double;
        }

        // En-tête
        for (int c = 0; c < colonnes.Length; c++)
        {
            var cellule = feuille.Cell(LigneEntete, c + 1);
            cellule.Value = colonnes[c];
            cellule.Style.Font.Bold = true;
            cellule.Style.Font.FontColor = XLColor.White;
            cellule.Style.Fill.BackgroundColor = XLColor.FromHtml(Teal);
            cellule.Style.Alignment.Horizontal = numerique[c] ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
        }

        // Données
        for (int r = 0; r < donnees.Count; r++)
        {
            for (int c = 0; c < colonnes.Length; c++)
            {
                object? valeur = c < donnees[r].Length ? donnees[r][c] : null;
                Ecrire(feuille.Cell(LigneEntete + 1 + r, c + 1), valeur);
            }
        }

        int derniere = LigneEntete + donnees.Count;
        if (derniereLigneEnGras && donnees.Count > 0)
            feuille.Row(derniere).Style.Font.Bold = true;

        // Filtre automatique sur l'en-tête + en-tête figé quand on fait défiler
        feuille.Range(LigneEntete, 1, derniere, colonnes.Length).SetAutoFilter();
        feuille.SheetView.FreezeRows(LigneEntete);

               // Largeur des colonnes d'après le tableau seulement (pas le titre), bornée entre 10 et 60
        for (int c = 1; c <= colonnes.Length; c++)
        {
            var colonne = feuille.Column(c);
            colonne.AdjustToContents(LigneEntete, derniere);
            if (colonne.Width < 10) colonne.Width = 10;
            if (colonne.Width > 60) colonne.Width = 60;
        }

        using var flux = new MemoryStream();
        classeur.SaveAs(flux);
        return flux.ToArray();
    }

    // Écrit un VRAI nombre ou une VRAIE date, avec son format d'affichage
    private static void Ecrire(IXLCell cellule, object? valeur)
    {
        switch (valeur)
        {
            case null:
                break;
            case decimal d:
                cellule.Value = (double)d;
                cellule.Style.NumberFormat.Format = $"#,##0 \"{ParametresService.Devise}\"";
                break;
            case int or long:
                cellule.Value = Convert.ToDouble(valeur);
                cellule.Style.NumberFormat.Format = "#,##0";
                break;
            case double d:
                cellule.Value = d;
                cellule.Style.NumberFormat.Format = "#,##0";
                break;
            case DateTime dt:
                cellule.Value = dt;
                cellule.Style.NumberFormat.Format = "dd/MM/yyyy HH:mm";
                break;
            case bool b:
                cellule.Value = b ? "Oui" : "Non";
                break;
            default:
                cellule.Value = valeur.ToString() ?? "";
                break;
        }
    }

    // Excel limite le nom d'une feuille à 31 caractères et interdit : \ / ? * [ ]
    private static string NomFeuille(string titre)
    {
        var interdits = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        string nom = new string(titre.Where(c => !interdits.Contains(c)).ToArray()).Trim().Trim('\'');
        if (nom.Length == 0) nom = "Export";
        return nom.Length > 31 ? nom[..31] : nom;
    }
}