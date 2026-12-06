using Cintre.App.Models;
using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using Cintre.App.Data;

namespace Cintre.App.Services;

// Propriétaire : Belvian. Valeurs par défaut utilisées tant que la base n'est pas lue
// (ou quand le pressing courant n'a pas défini une valeur).
public static class ParametresService
{
    public static string NomPressing { get; private set; } = "Cintré";
    public static string Adresse { get; private set; } = "Yaoundé, Cameroun";
    public static string Telephone { get; private set; } = "+237 600 000 000";
    public static string Devise { get; private set; } = "FCFA";

    public static int DelaiStandardJours { get; private set; } = 3;
    public static decimal SupplementUrgencePourcent { get; private set; } = 30;
    public static int SeuilPointsRemise { get; private set; } = 50;
    public static decimal RemiseFideliteMax { get; private set; } = 10;
    public static int JoursAbandon { get; private set; } = 30;
    public static bool WhatsAppAutoDepot { get; private set; } = true;
    public static bool WhatsAppAutoPret { get; private set; } = true;
    public static bool WhatsAppAutoRetrait { get; private set; } = false;

    // Logo du pressing courant, prêt à afficher (image figée) ; vide s'il n'y en a pas
    public static BitmapImage? Logo { get; private set; }

    // Déclenché après l'enregistrement ou la suppression du logo
    public static event Action? LogoChange;

    // Relit les paramètres et le logo du pressing courant.
    // On repart des valeurs par défaut : sinon les valeurs d'un autre pressing resteraient affichées.
    public static void Recharger()
    {
        NomPressing = Texte("nom_pressing", "Cintré");
        Adresse = Texte("adresse", "Yaoundé, Cameroun");
        Telephone = Texte("telephone", "+237 600 000 000");
        Devise = Texte("devise", "FCFA");

        DelaiStandardJours = Entier("delai_standard_jours", 3);
        SupplementUrgencePourcent = Nombre("supplement_urgence_pourcent", 30);
        SeuilPointsRemise = Entier("seuil_points_remise", 50);
        RemiseFideliteMax = Nombre("remise_fidelite_pourcent", 10);
        JoursAbandon = Entier("jours_abandon", 30);
        WhatsAppAutoDepot = Booleen("whatsapp_auto_depot", true);
        WhatsAppAutoPret = Booleen("whatsapp_auto_pret", true);
        WhatsAppAutoRetrait = Booleen("whatsapp_auto_retrait", false);

        ChargerLogo();
    }

    // ---------- Logo ----------

    private static void ChargerLogo()
    {
        try
        {
            Logo = VersImage(ParametreRepository.ObtenirLogo());
        }
        catch (Exception)
        {
            Logo = null;   // pas de logo : tout le reste de l'application fonctionne sans
        }
        LogoChange?.Invoke();
    }

    public static void DefinirLogo(byte[] image)
    {
        ParametreRepository.DefinirLogo(image);
        Logo = VersImage(image);
        LogoChange?.Invoke();
    }

    public static void SupprimerLogo()
    {
        ParametreRepository.SupprimerLogo();
        Logo = null;
        LogoChange?.Invoke();
    }

    private static BitmapImage? VersImage(byte[]? octets)
    {
        if (octets == null || octets.Length == 0) return null;
        try
        {
            var image = new BitmapImage();
            using var flux = new MemoryStream(octets);
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;   // l'image ne dépend plus du flux
            image.StreamSource = flux;
            image.EndInit();
            image.Freeze();                                  // utilisable depuis n'importe quel thread
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ---------- Lecture des valeurs ----------

    private static string Texte(string cle, string defaut)
    {
        var valeur = ParametreRepository.Obtenir(cle);
        return string.IsNullOrWhiteSpace(valeur) ? defaut : valeur;
    }

    private static int Entier(string cle, int defaut)
        => int.TryParse(ParametreRepository.Obtenir(cle), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out var n) ? n : defaut;

    private static decimal Nombre(string cle, decimal defaut)
        => decimal.TryParse(ParametreRepository.Obtenir(cle), NumberStyles.Number,
                            CultureInfo.InvariantCulture, out var n) ? n : defaut;

    private static bool Booleen(string cle, bool defaut)
    {
        var valeur = ParametreRepository.Obtenir(cle);
        if (string.IsNullOrWhiteSpace(valeur)) return defaut;
        return valeur == "1"
            || valeur.Equals("true", StringComparison.OrdinalIgnoreCase)
            || valeur.Equals("oui", StringComparison.OrdinalIgnoreCase);
    }

    public static void DefinirWhatsAppAutoDepot(bool actif)
    {
        ParametreRepository.Definir("whatsapp_auto_depot", actif ? "1" : "0");
        WhatsAppAutoDepot = actif;
    }
    public static void DefinirWhatsAppAutoPret(bool actif)
    {
        ParametreRepository.Definir("whatsapp_auto_pret", actif ? "1" : "0");
        WhatsAppAutoPret = actif;
    }

    public static void DefinirWhatsAppAutoRetrait(bool actif)
    {
        ParametreRepository.Definir("whatsapp_auto_retrait", actif ? "1" : "0");
        WhatsAppAutoRetrait = actif;
    }

    // ---------- Modèles de messages (variables : {client} {pressing} {ticket}
    // {total} {reste} {date_prevue} {jours}) ----------

    public const string ModeleRappelParDefaut =
        "Bonjour {client}, votre linge (ticket {ticket}) vous attend depuis {jours} jours chez {pressing}. Pensez à passer le récupérer. Merci !";

    public static string ModeleParDefaut(EvenementNotification e) => e switch
    {
        EvenementNotification.Depot =>
            "Bonjour {client}, merci d'avoir confié votre linge à {pressing}. Ticket : {ticket}. Total : {total}. Retrait prévu le {date_prevue}. À bientôt !",
        EvenementNotification.Pret =>
            "Bonjour {client}, votre linge (ticket {ticket}) est prêt chez {pressing}. Reste à payer : {reste}. Nous vous attendons !",
        _ =>
            "Merci {client} ! Votre linge (ticket {ticket}) a bien été retiré. À très bientôt chez {pressing}."
    };

    private static string CleModele(EvenementNotification e) => e switch
    {
        EvenementNotification.Depot => "msg_depot",
        EvenementNotification.Pret => "msg_pret",
        _ => "msg_retrait"
    };

    public static string ObtenirModele(EvenementNotification e)
        => Texte(CleModele(e), ModeleParDefaut(e));

    public static void DefinirModele(EvenementNotification e, string texte)
        => ParametreRepository.Definir(CleModele(e), (texte ?? "").Trim());

    public static string ObtenirModeleRappel()
        => Texte("msg_rappel", ModeleRappelParDefaut);

    public static void DefinirModeleRappel(string texte)
        => ParametreRepository.Definir("msg_rappel", (texte ?? "").Trim());
}