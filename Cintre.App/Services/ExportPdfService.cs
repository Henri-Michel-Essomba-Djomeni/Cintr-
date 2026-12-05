using Cintre.App.Models;

namespace Cintre.App.Services;

public static class ExportPdfService
{
    public static byte[] GenererTableau(string titre, string sousTitre, string[] colonnes, IEnumerable<object?[]> lignes, string? pied = null) => throw new NotImplementedException();
    public static byte[] GenererRapportCaisse(DateTime jour) => throw new NotImplementedException();
    public static byte[] GenererRapportCommandes(DateTime debut, DateTime fin) => throw new NotImplementedException();
}