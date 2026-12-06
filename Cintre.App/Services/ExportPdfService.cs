using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using Cintre.App.Data;
using Cintre.App.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Cintre.App.Services;

// Exports PDF (S2-21) : tableaux et rapports, avec le logo et les couleurs du pressing
public static class ExportPdfService
{
    private const string Teal = "#0E7C86";
    private const string TealClair = "#EEF6F7";
    private const string Gris = "#6B7A8C";
    private const string Bordure = "#D5DEE5";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    static ExportPdfService()
    {
        // Licence gratuite QuestPDF Community (entreprise sous le seuil de chiffre d'affaires)
        QuestPDF.Settings.License = LicenseType.Community;
    }

    // Tableau générique : colonnes + lignes. Les nombres sont alignés à droite,
    // les montants (decimal) s'affichent « 12 500 FCFA ».
    public static byte[] GenererTableau(string titre, string sousTitre, string[] colonnes,
        IEnumerable<object?[]> lignes, string? pied = null)
    {
        var donnees = lignes.ToList();
        byte[]? logo = LogoEnPng();

        // Une colonne est « numérique » si sa première valeur non vide est un nombre
        var numerique = new bool[colonnes.Length];
        for (int i = 0; i < colonnes.Length; i++)
        {
            var premiere = donnees.Select(l => i < l.Length ? l[i] : null).FirstOrDefault(v => v != null);
            numerique[i] = premiere is decimal or int or long or double;
        }

        return QuestPDF.Fluent.Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(10));

                // En-tête : logo, nom du pressing, coordonnées, date de génération
                page.Header().PaddingBottom(14).Row(row =>
                {
                    if (logo != null)
                        row.ConstantItem(56).Height(56).Image(logo).FitArea();

                    row.RelativeItem().PaddingLeft(logo != null ? 12 : 0).Column(col =>
                    {
                        col.Item().Text(ParametresService.NomPressing).FontSize(16).Bold().FontColor(Teal);
                        col.Item().Text($"{ParametresService.Adresse}  ·  {ParametresService.Telephone}")
                            .FontSize(9).FontColor(Gris);
                    });

                    row.ConstantItem(150).AlignRight()
                        .Text("Généré le " + DateTime.Now.ToString("dd/MM/yyyy HH:mm", Francais))
                        .FontSize(9).FontColor(Gris);
                });

                page.Content().Column(col =>
                {
                    col.Item().Text(titre).FontSize(18).SemiBold();
                    if (!string.IsNullOrWhiteSpace(sousTitre))
                        col.Item().PaddingTop(2).Text(sousTitre).FontColor(Gris);

                    col.Item().PaddingTop(14).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            foreach (var _ in colonnes) cols.RelativeColumn();
                        });

                        table.Header(entete =>
                        {
                            for (int i = 0; i < colonnes.Length; i++)
                            {
                                var cellule = entete.Cell().Background(Teal).PaddingVertical(6).PaddingHorizontal(8);
                                if (numerique[i]) cellule.AlignRight().Text(colonnes[i]).FontColor("#FFFFFF").SemiBold();
                                else cellule.Text(colonnes[i]).FontColor("#FFFFFF").SemiBold();
                            }
                        });

                        for (int r = 0; r < donnees.Count; r++)
                        {
                            string fond = r % 2 == 1 ? TealClair : "#FFFFFF";
                            for (int i = 0; i < colonnes.Length; i++)
                            {
                                object? valeur = i < donnees[r].Length ? donnees[r][i] : null;
                                var cellule = table.Cell().Background(fond).BorderBottom(0.5f).BorderColor(Bordure)
                                    .PaddingVertical(5).PaddingHorizontal(8);
                                if (numerique[i]) cellule.AlignRight().Text(Formater(valeur));
                                else cellule.Text(Formater(valeur));
                            }
                        }
                    });

                    if (donnees.Count == 0)
                        col.Item().PaddingTop(16).Text("Aucune donnée pour cette période.").FontColor(Gris);
                });

                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text(pied ?? "").FontSize(9).FontColor(Gris);
                    row.ConstantItem(100).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(9).FontColor(Gris));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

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

        return GenererTableau(
            "Rapport de caisse",
            jour.ToString("dddd d MMMM yyyy", Francais),
            new[] { "Mode de paiement", "Montant" },
            lignes,
            $"{resume.NbPaiements} paiement(s) enregistré(s)");
    }

       // Rapport des commandes déposées entre deux dates (bornes incluses)
    public static byte[] GenererRapportCommandes(DateTime debut, DateTime fin)
    {
        if (fin < debut) (debut, fin) = (fin, debut);
        DateTime de = debut.Date;
        DateTime jusque = fin.Date.AddDays(1);

        var commandes = CommandeRepository.Rechercher("", null)
            .Where(c => c.DateDepot >= de && c.DateDepot < jusque)
            .OrderBy(c => c.DateDepot)
            .ToList();

        var lignes = commandes.Select(c => new object?[]
        {
            c.NumeroTicket,
            c.ClientNom,
            c.DateDepot.ToString("dd/MM/yyyy", Francais),
            LibelleStatut(c.Statut),
            c.MontantTotal,
            c.MontantPaye,
            c.Reste
        }).ToList();

        string pied = $"{commandes.Count} commande(s)  ·  Total {Formater(commandes.Sum(c => c.MontantTotal))}" +
                      $"  ·  Payé {Formater(commandes.Sum(c => c.MontantPaye))}" +
                      $"  ·  Reste {Formater(commandes.Sum(c => c.Reste))}";

        return GenererTableau(
            "Rapport des commandes",
            $"Du {de.ToString("dd/MM/yyyy", Francais)} au {fin.Date.ToString("dd/MM/yyyy", Francais)}",
            new[] { "Ticket", "Client", "Dépôt", "Statut", "Total", "Payé", "Reste" },
            lignes,
            pied);
    }

    private static string LibelleStatut(StatutCommande statut) => statut.ToString() switch
    {
        "Recu" => "Reçu",
        "EnTraitement" => "En traitement",
        "Pret" => "Prêt",
        "Retire" => "Retiré",
        "Annule" => "Annulé",
        var autre => autre
    };

    // Montant (decimal) : « 12 500 FCFA » ; entier : tel quel ; date : jj/mm/aaaa hh:mm
    private static string Formater(object? valeur) => valeur switch
    {
        null => "",
        decimal d => Espaces(d.ToString("N0", Francais)) + " " + ParametresService.Devise,
        int or long => Espaces(Convert.ToInt64(valeur).ToString("N0", Francais)),
        double d => Espaces(d.ToString("N0", Francais)),
        DateTime dt => dt.ToString("dd/MM/yyyy HH:mm", Francais),
        bool b => b ? "Oui" : "Non",
        _ => valeur.ToString() ?? ""
    };

    // Le séparateur de milliers français est une espace insécable fine : on la remplace par une espace normale
    private static string Espaces(string texte) => texte.Replace('\u202f', ' ').Replace('\u00a0', ' ');

    private static byte[]? LogoEnPng()
    {
        var logo = ParametresService.Logo;
        if (logo == null) return null;
        try
        {
            var encodeur = new PngBitmapEncoder();
            encodeur.Frames.Add(BitmapFrame.Create(logo));
            using var flux = new MemoryStream();
            encodeur.Save(flux);
            return flux.ToArray();
        }
        catch (Exception)
        {
            return null;   // un logo illisible ne doit jamais empêcher l'export
        }
    }
}