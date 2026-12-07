using System.Diagnostics;
using System.Text.Json;
using Cintre.App.Data;
using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

public static class AuditService
{
    // Journalise une action de l'utilisateur connecté (pressing courant).
    public static void Journaliser(string action, string? entite = null, string? entiteId = null, object? details = null)
    {
        var u = Session.UtilisateurCourant;
        Inserer(Session.PressingCourantId, u?.Id, u?.Nom ?? "Système",
                u?.Role.ToString(), action, entite, entiteId, details);
    }

    // Journalise pour un utilisateur et un pressing donnés (ex. tentative de connexion).
    public static void JournaliserPour(int? pressingId, int? utilisateurId, string nom, string action,
        string? entite = null, string? entiteId = null, object? details = null)
    {
        Inserer(pressingId, utilisateurId, nom, null, action, entite, entiteId, details);
    }

    // Le journal ne doit jamais bloquer l'application : toute erreur est ignorée.
    private static void Inserer(int? pressingId, int? utilisateurId, string nom, string? role,
        string action, string? entite, string? entiteId, object? details)
    {
        try
        {
            using var cx = DbConnectionFactory.Creer();
            cx.Execute(
                @"INSERT INTO journal_audit
                    (pressing_id, utilisateur_id, utilisateur_nom, role, action, entite, entite_id, details, machine)
                  VALUES
                    (@pressingId, @utilisateurId, @nom, @role, @action, @entite, @entiteId, @details, @machine)",
                new
                {
                    pressingId,
                    utilisateurId,
                    nom = Couper(nom, 120),
                    role = Couper(role, 20),
                    action = Couper(action, 40),
                    entite = Couper(entite, 40),
                    entiteId = Couper(entiteId, 40),
                    details = EnTexte(details),
                    machine = Couper(Environment.MachineName, 80)
                });
        }
        catch (Exception ex)
        {
            Debug.WriteLine("Audit : " + ex.Message);
        }
    }

    private static string? EnTexte(object? details) =>
        details is null ? null
        : details is string s ? s
        : JsonSerializer.Serialize(details);

    private static string? Couper(string? texte, int max) =>
        texte is null || texte.Length <= max ? texte : texte[..max];
}