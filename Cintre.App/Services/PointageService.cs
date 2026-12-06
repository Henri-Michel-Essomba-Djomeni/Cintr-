using System.Globalization;
using Cintre.App.Data;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Propriétaire : Raïssa (S2-42)
// Arrivée / départ des employés (badge ou à la main), retards et heures supplémentaires.
public static class PointageService
{
    private const string CleDebut = "pointage_heure_debut";
    private const string CleTolerance = "pointage_tolerance_min";
    private const string CleHeuresJour = "pointage_heures_jour";

    // Deux pointages à moins de 5 secondes : on refuse (un badge scanné deux fois par la caméra)
    private static readonly TimeSpan GardeDoubleScan = TimeSpan.FromSeconds(5);

    // ---------- Réglages ----------

    public static ReglagesPointage LireReglages()
    {
        var r = new ReglagesPointage();
        try
        {
            if (TimeSpan.TryParseExact(ParametreRepository.Obtenir(CleDebut), @"h\:mm", CultureInfo.InvariantCulture, out var h)
                && h < TimeSpan.FromDays(1))
                r.HeureDebut = h;
            if (int.TryParse(ParametreRepository.Obtenir(CleTolerance), NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) && t >= 0)
                r.ToleranceMinutes = t;
            if (double.TryParse(ParametreRepository.Obtenir(CleHeuresJour), NumberStyles.Float, CultureInfo.InvariantCulture, out var j) && j > 0)
                r.HeuresParJour = j;
        }
        catch (Exception)
        {
            // Base injoignable : valeurs par défaut (8 h, 10 min, 8 h par jour)
        }
        return r;
    }

    // Réservé au SuperAdmin
    public static void EnregistrerReglages(ReglagesPointage r)
    {
        if (!Session.EstSuperAdmin)
            throw new UnauthorizedAccessException("Seul le super administrateur peut changer ces réglages.");
        if (!Session.PeutEcrire)
            throw new InvalidOperationException("Choisis d'abord un pressing");

        ParametreRepository.Definir(CleDebut, r.HeureDebut.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
        ParametreRepository.Definir(CleTolerance, r.ToleranceMinutes.ToString(CultureInfo.InvariantCulture));
        ParametreRepository.Definir(CleHeuresJour, r.HeuresParJour.ToString(CultureInfo.InvariantCulture));
    }

    // ---------- Pointer ----------

    // Pas de ligne ouverte aujourd'hui : on enregistre l'arrivée ; sinon, le départ. mode = Badge ou Manuel.
    public static (bool ok, string message) Pointer(int utilisateurId, string mode)
    {
        if (mode != "Badge" && mode != "Manuel")
            return (false, "Mode de pointage inconnu.");
        if (!Session.PeutEcrire)
            return (false, "Choisis d'abord un pressing");

        // Un employé pointe pour lui-même ; un administrateur pointe pour les employés de son pressing
        var moi = Session.UtilisateurCourant?.Id;
        if (!Session.EstSuperAdmin && !Session.EstAdmin && moi != utilisateurId)
            return (false, "Accès refusé");

        try
        {
            var employe = EmployeProfilRepository.ObtenirLigne(utilisateurId);
            if (employe == null)
                return (false, "Employé introuvable dans ce pressing.");
            if (!employe.Actif)
                return (false, $"Le compte de {employe.Nom} est désactivé.");

            var maintenant = DateTime.Now;
            var reglages = LireReglages();
            var ouvert = PointageRepository.ObtenirOuvert(utilisateurId, maintenant);

            if (ouvert == null)
            {
                var dernier = PointageRepository.ObtenirDernier(utilisateurId);
                if (dernier?.Depart != null && maintenant - dernier.Depart.Value < GardeDoubleScan)
                    return (false, $"{employe.Nom} vient de pointer : attendez quelques secondes.");

                PointageRepository.AjouterArrivee(utilisateurId, maintenant, mode);
                var jour = Resumer(new[] { new PointageLigne { Arrivee = maintenant } }, reglages, maintenant);
                var texte = $"Arrivée de {employe.Nom} à {maintenant:HH:mm}";
                return (true, jour.Retard > TimeSpan.Zero
                    ? $"{texte} : retard de {(int)Math.Round(jour.Retard.TotalMinutes)} min."
                    : $"{texte} : à l'heure.");
            }

            if (maintenant - ouvert.Arrivee < GardeDoubleScan)
                return (false, $"{employe.Nom} vient de pointer : attendez quelques secondes.");

            PointageRepository.MarquerDepart(ouvert.Id, maintenant);
            var lignes = PointageRepository.Lister(maintenant.Date, maintenant.Date.AddDays(1), utilisateurId);
            var resume = Resumer(lignes, reglages, maintenant);
            var message = $"Départ de {employe.Nom} à {maintenant:HH:mm} : durée {FormaterDuree(resume.Duree)}";
            if (resume.HeuresSup > TimeSpan.Zero)
                message += $", dont {FormaterDuree(resume.HeuresSup)} d'heures supplémentaires";
            return (true, message + ".");
        }
        catch (Exception ex)
        {
            return (false, "Pointage impossible : " + ex.Message);
        }
    }

    // ---------- Calculs ----------

    // Durée, retard et heures sup. d'un jour
    public static ResumePointage CalculerJour(int utilisateurId, DateTime jour)
    {
        var lignes = PointageRepository.Lister(jour.Date, jour.Date.AddDays(1), utilisateurId);
        return Resumer(lignes, LireReglages(), DateTime.Now);
    }

    // Totaux d'un mois : jours présents, retards, heures, heures supplémentaires
    public static ResumePointageMois CalculerMois(int utilisateurId, int annee, int mois)
        => DetailMois(utilisateurId, annee, mois).resume;

    // Totaux + une case par jour du mois (pour le calendrier)
    public static (ResumePointageMois resume, List<JourCalendrier> jours) DetailMois(int utilisateurId, int annee, int mois)
    {
        var premier = new DateTime(annee, mois, 1);
        var fin = premier.AddMonths(1);
        var lignes = PointageRepository.Lister(premier, fin, utilisateurId);
        return ConstruireMois(lignes, premier, LireReglages(), DateTime.Now);
    }

    // Partie pure (sans base de données) : facile à vérifier avec des cas simples
    public static (ResumePointageMois resume, List<JourCalendrier> jours) ConstruireMois(
        IEnumerable<PointageLigne> lignes, DateTime premierDuMois, ReglagesPointage r, DateTime maintenant)
    {
        var parJour = lignes.GroupBy(l => l.Arrivee.Date).ToDictionary(g => g.Key, g => g.ToList());
        var resume = new ResumePointageMois();
        var jours = new List<JourCalendrier>();

        // Calendrier commençant le lundi : cases vides avant le 1er
        int decalage = ((int)premierDuMois.DayOfWeek + 6) % 7;
        for (int i = 0; i < decalage; i++) jours.Add(new JourCalendrier());

        int nbJours = DateTime.DaysInMonth(premierDuMois.Year, premierDuMois.Month);
        double totalHeures = 0, totalSup = 0;
        for (int n = 1; n <= nbJours; n++)
        {
            var date = new DateTime(premierDuMois.Year, premierDuMois.Month, n);
            var case_ = new JourCalendrier { Numero = n.ToString(CultureInfo.InvariantCulture), Etat = "Neutre" };

            if (parJour.TryGetValue(date, out var duJour))
            {
                var j = Resumer(duJour, r, maintenant);
                resume.JoursPresents++;
                totalHeures += j.Duree.TotalHours;
                totalSup += j.HeuresSup.TotalHours;
                if (j.Retard > TimeSpan.Zero)
                {
                    resume.Retards++;
                    case_.Etat = "Retard";
                    case_.Infobulle = $"Retard de {(int)Math.Round(j.Retard.TotalMinutes)} min · {FormaterDuree(j.Duree)}";
                }
                else
                {
                    case_.Etat = "Present";
                    case_.Infobulle = $"À l'heure · {FormaterDuree(j.Duree)}";
                }
            }
            else if (date < maintenant.Date && date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday)
            {
                case_.Etat = "Absent";
                case_.Infobulle = "Absent";
            }
            jours.Add(case_);
        }

        resume.TotalHeures = Math.Round(totalHeures, 2);
        resume.TotalHeuresSup = Math.Round(totalSup, 2);
        return (resume, jours);
    }

    // Les pointages d'un seul jour -> durée, retard, heures sup.
    // Retard : si la 1re arrivée dépasse (heure de début + tolérance), on compte depuis l'heure de début
    // (08:24 avec début 08:00 et tolérance 10 min = 24 min de retard).
    public static ResumePointage Resumer(IEnumerable<PointageLigne> lignesDuJour, ReglagesPointage r, DateTime maintenant)
    {
        var lignes = lignesDuJour.OrderBy(l => l.Arrivee).ToList();
        if (lignes.Count == 0) return new ResumePointage();

        var duree = TimeSpan.Zero;
        foreach (var l in lignes)
        {
            // Une ligne encore ouverte compte jusqu'à maintenant si c'est aujourd'hui, sinon 0 (départ oublié)
            var fin = l.Depart ?? (l.Arrivee.Date == maintenant.Date ? maintenant : l.Arrivee);
            if (fin > l.Arrivee) duree += fin - l.Arrivee;
        }

        var premiere = lignes[0].Arrivee;
        var debut = premiere.Date + r.HeureDebut;
        var limite = debut + TimeSpan.FromMinutes(r.ToleranceMinutes);
        var retard = premiere > limite ? premiere - debut : TimeSpan.Zero;

        var sup = duree - TimeSpan.FromHours(r.HeuresParJour);
        return new ResumePointage
        {
            Duree = duree,
            Retard = retard,
            HeuresSup = sup > TimeSpan.Zero ? sup : TimeSpan.Zero
        };
    }

    // 10 h 02, 45 min
    public static string FormaterDuree(TimeSpan d)
    {
        int minutes = (int)Math.Round(d.TotalMinutes);
        if (minutes < 60) return $"{minutes} min";
        return $"{minutes / 60} h {minutes % 60:00}";
    }
}
