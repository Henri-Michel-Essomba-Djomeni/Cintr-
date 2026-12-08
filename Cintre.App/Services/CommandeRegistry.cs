using System.Globalization;
using System.Text;
using Cintre.App.Models;

namespace Cintre.App.Services;

// Liste des commandes de la palette Ctrl+K et recherche dans cette liste (S2-38)
public static class CommandeRegistry
{
    private static readonly List<CommandePalette> Commandes = new();

    // Écrans proposés : nom d'écran (comme dans NavigationService), libellé, icône, mots-clés
    private static readonly (string Ecran, string Libelle, string Icone, string[] Mots)[] Ecrans =
    {
        ("Dashboard", "Tableau de bord", "IconDashboard", new[] { "accueil", "dashboard" }),
        ("Depot", "Dépôt", "IconDepot", new[] { "deposer", "nouveau" }),
        ("Commandes", "Commandes", "IconCommandes", new[] { "ticket", "liste" }),
        ("Retrait", "Retrait", "IconRetrait", new[] { "retirer", "recuperer", "remise" }),
        ("Caisse", "Caisse", "IconCaisse", new[] { "paiement", "encaisser", "argent" }),
        ("Incidents", "Incidents", "IconIncidents", new[] { "probleme", "casse", "tache" }),
        ("Clients", "Clients", "IconClients", new[] { "fidelite", "telephone" }),
        ("Rappels", "Rappels", "IconIncidents", new[] { "relance", "retard" }),
        ("Employes", "Employés", "IconEmployes", new[] { "personnel", "badge", "photo" }),
        ("Pointage", "Pointage", "IconPointage", new[] { "presence", "heures" }),
        ("Notation", "Notation et primes", "IconNotation", new[] { "prime", "note", "score" }),
        ("Utilisateurs", "Utilisateurs", "IconUtilisateurs", new[] { "comptes", "sanctions", "anonymiser" }),
        ("Recuperations", "Récupérations", "IconUtilisateurs", new[] { "mot de passe", "oubli" }),
        ("Tarifs", "Tarifs", "IconTarifs", new[] { "prix" }),
        ("Statistiques", "Statistiques", "IconStatistiques", new[] { "chiffre", "rapport" }),
        ("Audit", "Journal d'audit", "IconRecherche", new[] { "historique", "traces" }),
        ("Sauvegardes", "Sauvegardes", "IconDepot", new[] { "backup" }),
        ("Machines", "Machines", "IconDashboard", new[] { "ordinateur", "serveur", "replication" }),
        ("ModelesMessages", "Modèles de messages", "IconInfo", new[] { "whatsapp", "sms", "texte" }),
        ("Licence", "Licence", "IconCle", new[] { "activation", "cle" }),
        ("Parametres", "Paramètres", "IconParametres", new[] { "reglages", "configuration", "email" }),
        ("Pressings", "Pressings", "IconPressings", new[] { "agence", "boutique" }),
    };

    // Signature imposée par la fiche
    public static void Enregistrer(string libelle, string[] motsCles, string icone, Action action, Func<bool>? visible = null)
        => Ajouter(libelle, motsCles, icone, action, visible, "Action", "");

    private static void Ajouter(string libelle, string[] motsCles, string icone, Action action,
                                Func<bool>? visible, string categorie, string raccourci)
    {
        Commandes.Add(new CommandePalette
        {
            Libelle = libelle,
            MotsCles = motsCles,
            Icone = icone,
            Action = action,
            Visible = visible,
            Categorie = categorie,
            Raccourci = raccourci
        });
    }

    // Enregistre les commandes de base. On peut l'appeler plusieurs fois : la liste est reconstruite.
    // Le droit d'accès est vérifié à chaque recherche (Visible), donc un changement de rôle est pris en compte.
    public static void Initialiser()
    {
        Commandes.Clear();

        // Tous les écrans : visibles seulement si AuthService.PeutAcceder l'autorise (même règle que le menu)
        foreach (var (ecran, libelle, icone, mots) in Ecrans)
        {
            var e = ecran;
            Ajouter(libelle, mots, icone,
                () => NavigationService.Naviguer(e),
                () => AuthService.PeutAcceder(e),
                "Aller à", "");
        }

        Ajouter("Nouveau dépôt", new[] { "deposer", "creer", "ticket", "vetements" }, "IconPlus",
            () => NavigationService.Naviguer("Depot"),
            () => AuthService.PeutAcceder("Depot"),
            "Action", "");

        // TODO S2-38 : si CommandesView a un champ de recherche, lui donner le focus ici
        Ajouter("Rechercher un ticket", new[] { "ticket", "commande", "numero", "chercher", "trouver" }, "IconRecherche",
            () => NavigationService.Naviguer("Commandes"),
            () => AuthService.PeutAcceder("Commandes"),
            "Action", "");

        Ajouter("Créer une sauvegarde", new[] { "backup", "copie", "securite" }, "IconDepot",
            CreerSauvegarde,
            () => AuthService.PeutAcceder("Sauvegardes"),
            "Action", "");

        // Une seule des deux est visible : celle qui change le thème actuel
        Ajouter("Passer en mode sombre", new[] { "theme", "sombre", "nuit", "noir" }, "IconLune",
            ThemeService.Basculer,
            () => !ThemeService.EstSombre,
            "Action", "");
        Ajouter("Passer en mode clair", new[] { "theme", "clair", "jour", "blanc" }, "IconSoleil",
            ThemeService.Basculer,
            () => ThemeService.EstSombre,
            "Action", "");

        // « Ouvrir la messagerie » : à ajouter quand on saura comment la messagerie s'ouvre
    }

    // Recherche tolérante : sans accents, sans majuscules, mots partiels.
    // Chaque mot tapé doit être le début d'un mot du libellé ou des mots-clés (« cai » trouve « Caisse »).
    public static List<CommandePalette> Rechercher(string texte)
    {
        var visibles = Commandes.Where(EstVisible).ToList();
        var recherche = Decouper(Normaliser(texte));
        if (recherche.Length == 0) return visibles;

        var trouvees = new List<(CommandePalette Commande, int Score)>();

        foreach (var c in visibles)
        {
            var motsLibelle = Decouper(Normaliser(c.Libelle));
            var motsCles = c.MotsCles.SelectMany(m => Decouper(Normaliser(m))).ToArray();

            int score = 0;
            bool tousTrouves = true;

            foreach (var mot in recherche)
            {
                if (motsLibelle.Any(x => x.StartsWith(mot, StringComparison.Ordinal)))
                    continue;                       // dans le libellé : meilleur résultat
                if (motsCles.Any(x => x.StartsWith(mot, StringComparison.Ordinal)))
                {
                    score++;                        // seulement dans les mots-clés
                    continue;
                }
                tousTrouves = false;
                break;
            }

            if (tousTrouves) trouvees.Add((c, score));
        }

        // OrderBy est stable : à score égal, l'ordre d'enregistrement est gardé
        return trouvees.OrderBy(t => t.Score).Select(t => t.Commande).ToList();
    }

    private static bool EstVisible(CommandePalette c)
    {
        try
        {
            return c.Visible?.Invoke() ?? true;
        }
        catch (Exception)
        {
            return false;   // en cas de doute, la commande n'est pas proposée
        }
    }

    private static string[] Decouper(string texte)
        => texte.Split(new[] { ' ', '\'', '’', '-' }, StringSplitOptions.RemoveEmptyEntries);

    // Enlève les accents et les majuscules : « Dépôt » devient « depot »
    private static string Normaliser(string? texte)
    {
        var decompose = (texte ?? "").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decompose.Length);
        foreach (var c in decompose)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    private static async void CreerSauvegarde()
    {
        try
        {
            if (!BackupService.PhraseDefinie())
            {
                MessageService.Info("Définis d'abord la phrase secrète des sauvegardes dans l'écran Sauvegardes.");
                NavigationService.Naviguer("Sauvegardes");
                return;
            }

            if (!MessageService.Confirmer("Créer une sauvegarde maintenant ?", "Créer"))
                return;

            await BackupService.CreerSauvegardeAsync(false);
            ToastService.Succes("Sauvegarde créée.");
        }
        catch (Exception)
        {
            // Aucun détail affiché : il pourrait contenir un chemin ou un nom de compte
            MessageService.Erreur("La sauvegarde a échoué. Vérifie l'écran Sauvegardes.");
        }
    }
}