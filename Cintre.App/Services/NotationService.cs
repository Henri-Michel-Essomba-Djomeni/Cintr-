using System.Globalization;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Raïssa (S2-43)
// Score mensuel sur 100 + prime suggérée. C'est une aide à la décision : jamais un calcul de salaire.
public static class NotationService
{
    private const string CleSeuil = "prime_seuil";
    private const string CleMontant = "prime_montant";

    // ---------- Score ----------

    public static ScoreEmploye CalculerScore(int utilisateurId, int annee, int mois)
    {
        VerifierDroitLecture(utilisateurId);
        var cible = EmployeProfilRepository.ObtenirLigne(utilisateurId)
                    ?? throw new InvalidOperationException("Employé introuvable dans ce pressing.");
        if (cible.Role is "Admin" or "SuperAdmin")
            throw new InvalidOperationException("Les administrateurs ne sont pas notés.");

        var debut = new DateTime(annee, mois, 1);
        var fin = debut.AddMonths(1);

        var pointage = PointageService.CalculerMois(utilisateurId, annee, mois);
        var commandes = EvaluationRepository.CompterCommandes(utilisateurId, debut, fin);
        var memeRole = EvaluationRepository.IdsMemeRole(utilisateurId);
        double moyenne = memeRole.Count == 0
            ? 0
            : memeRole.Average(id => id == utilisateurId ? commandes : EvaluationRepository.CompterCommandes(id, debut, fin));
        var incidents = EvaluationRepository.CompterIncidents(utilisateurId, debut, fin);
        var points = EvaluationRepository.SommePoints(utilisateurId, debut);

        return Composer(JoursOuvres(annee, mois), pointage.JoursPresents, pointage.Retards,
                        commandes, moyenne, incidents, points);
    }

    // Partie pure (sans base de données) : la formule, facile à vérifier avec des cas simples
    public static ScoreEmploye Composer(int joursOuvres, int joursPointes, int retards,
                                        int commandes, double moyenneCommandes, int incidents, int pointsManuels)
    {
        double presence = joursOuvres > 0 ? Math.Min(30, 30.0 * joursPointes / joursOuvres) : 0;
        double ponctualite = joursPointes > 0 ? Math.Max(0, 20 * (1 - (double)retards / joursPointes)) : 0;
        double productivite = commandes <= 0 ? 0
            : moyenneCommandes <= 0 ? 30
            : 30 * Math.Min(1, commandes / moyenneCommandes);
        double qualite = Math.Max(0, 10 - 2.0 * incidents);
        int manuels = Math.Clamp(pointsManuels, -10, 10);

        var s = new ScoreEmploye
        {
            Presence = Math.Round(presence, 1),
            Ponctualite = Math.Round(ponctualite, 1),
            Productivite = Math.Round(productivite, 1),
            Qualite = Math.Round(qualite, 1),
            PointsManuels = manuels
        };
        s.Total = Math.Round(Math.Clamp(s.Presence + s.Ponctualite + s.Productivite + s.Qualite + manuels, 0, 100), 1);
        return s;
    }

    // Lundi à vendredi
    public static int JoursOuvres(int annee, int mois)
    {
        int n = 0;
        for (int j = 1; j <= DateTime.DaysInMonth(annee, mois); j++)
        {
            var d = new DateTime(annee, mois, j).DayOfWeek;
            if (d != DayOfWeek.Saturday && d != DayOfWeek.Sunday) n++;
        }
        return n;
    }

    // ---------- Points manuels ----------

    // Pour le mois en cours. Administrateur ou super administrateur seulement ; motif obligatoire.
    public static void AjouterPoints(int utilisateurId, int points, string motif)
    {
        if (!Session.EstSuperAdmin && !Session.EstAdmin)
            throw new UnauthorizedAccessException("Seul un administrateur peut ajouter des points.");
        if (!Session.PeutEcrire)
            throw new InvalidOperationException("Choisis d'abord un pressing.");
        if (points < -10 || points > 10 || points == 0)
            throw new ArgumentException("Les points doivent être compris entre -10 et +10 (et différents de 0).");
        motif = (motif ?? "").Trim();
        if (motif.Length < 10)
            throw new ArgumentException("Le motif est obligatoire (10 caractères au minimum).");
        if (motif.Length > 300)
            throw new ArgumentException("Le motif est trop long (300 caractères au maximum).");

        var cible = EmployeProfilRepository.ObtenirLigne(utilisateurId)
                    ?? throw new InvalidOperationException("Employé introuvable dans ce pressing.");
        if (cible.Role is "Admin" or "SuperAdmin")
            throw new InvalidOperationException("Les administrateurs ne sont pas notés.");

        var maintenant = DateTime.Now;
        var periode = new DateTime(maintenant.Year, maintenant.Month, 1);
        var cumul = EvaluationRepository.SommePoints(utilisateurId, periode) + points;
        if (cumul < -10 || cumul > 10)
            throw new InvalidOperationException($"Le total des points manuels du mois serait {cumul} : il doit rester entre -10 et +10.");

        var auteur = Session.UtilisateurCourant!.Id;
        EvaluationRepository.AjouterPoint(utilisateurId, periode, points, motif, auteur);
        Tracer("NotationPoints", utilisateurId.ToString(CultureInfo.InvariantCulture), new { points, motif, periode });
    }

    // ---------- Primes ----------

    public static (int seuil, decimal montant) LireReglagesPrime()
    {
        int seuil = 85;
        decimal montant = 3000;
        try
        {
            if (int.TryParse(ParametreRepository.Obtenir(CleSeuil), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) && s is > 0 and <= 100)
                seuil = s;
            if (decimal.TryParse(ParametreRepository.Obtenir(CleMontant), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) && m > 0)
                montant = m;
        }
        catch (Exception)
        {
            // Base injoignable : valeurs par défaut (85 et 3 000 FCFA)
        }
        return (seuil, montant);
    }

    // Si le score atteint le seuil : crée (une seule fois par mois) une proposition « à décider ».
    // Retourne null s'il n'y a rien à décider (score trop bas, ou prime déjà validée ou refusée).
    public static PrimeProposee? ProposerPrime(int utilisateurId, int annee, int mois)
    {
        if (!Session.EstSuperAdmin && !Session.EstAdmin) return null;
        if (!Session.PeutEcrire) return null;

        var score = CalculerScore(utilisateurId, annee, mois);
        var (seuil, montant) = LireReglagesPrime();
        if (score.Total < seuil) return null;

        var periode = new DateTime(annee, mois, 1);
        EvaluationRepository.CreerPropositionSiAbsente(utilisateurId, periode, (int)Math.Round(score.Total), montant);
        var prime = EvaluationRepository.ObtenirPrime(utilisateurId, periode);
        if (prime == null || prime.Statut != "Proposee") return null;

        return new PrimeProposee
        {
            PrimeId = prime.Id,
            UtilisateurId = utilisateurId,
            Periode = periode,
            Score = prime.Score,
            Montant = prime.Montant
        };
    }

    // Seule une décision d'un administrateur change l'état d'une prime
    public static void DeciderPrime(int primeId, bool valider, string commentaire)
    {
        if (!Session.EstSuperAdmin && !Session.EstAdmin)
            throw new UnauthorizedAccessException("Seul un administrateur peut décider d'une prime.");
        if (!Session.PeutEcrire)
            throw new InvalidOperationException("Choisis d'abord un pressing.");

        var statut = valider ? "Validee" : "Refusee";
        var texte = string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim();
        var lignes = EvaluationRepository.Decider(primeId, statut, Session.UtilisateurCourant!.Id, texte);
        if (lignes == 0)
            throw new InvalidOperationException("Cette prime n'existe pas ou a déjà été décidée.");
        Tracer("NotationPrime", primeId.ToString(CultureInfo.InvariantCulture), new { statut, commentaire = texte });
    }

    // ---------- Outils ----------

    // Un employé ne lit que son propre score ; un administrateur lit ceux de son pressing
    private static void VerifierDroitLecture(int utilisateurId)
    {
        var moi = Session.UtilisateurCourant?.Id;
        if (moi == null) throw new UnauthorizedAccessException("Accès refusé");
        if (!Session.EstSuperAdmin && !Session.EstAdmin && moi != utilisateurId)
            throw new UnauthorizedAccessException("Accès refusé");
    }

    // Le journal d'audit n'est pas encore écrit : on essaie, sans jamais bloquer l'action
    private static void Tracer(string action, string id, object details)
    {
        try { AuditService.Journaliser(action, "Notation", id, details); }
        catch (Exception) { }
    }
}
