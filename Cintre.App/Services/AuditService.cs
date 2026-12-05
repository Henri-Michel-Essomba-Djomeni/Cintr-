using Cintre.App.Models;

namespace Cintre.App.Services;

public static class AuditService
{
    public static void Journaliser(string action, string? entite = null, string? entiteId = null, object? details = null) => throw new NotImplementedException();
    public static void JournaliserPour(int? pressingId, int? utilisateurId, string nom, string action,
        string? entite = null, string? entiteId = null, object? details = null) => throw new NotImplementedException();
}