using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Cintre.App.Services;

public enum ModeTheme { Clair, Sombre, Systeme }

// Mode clair / sombre.
// Principe : les écrans utilisent des brosses nommées (PrimaireBrush, FondBrush...) définies dans Colors.xaml.
// Les écrans les citent avec DynamicResource : changer de thème = remplacer ces brosses (avec un fondu de 300 ms)
// par celles de ColorsDark.xaml (ou de Colors.xaml). Tous les écrans ouverts changent en même temps.
// RÈGLE POUR LES NOUVEAUX ÉCRANS : toujours {DynamicResource XxxBrush}, jamais StaticResource ni couleur en dur.
public static class ThemeService
{
    private static readonly Uri UriClair = new("pack://application:,,,/Resources/Colors.xaml");
    private static readonly Uri UriSombre = new("pack://application:,,,/Resources/ColorsDark.xaml");
    private static readonly TimeSpan Duree = TimeSpan.FromMilliseconds(300);

    // Fondu de 300 ms. Désactivé le temps de trouver un plantage : mettre true pour le réactiver.
    private const bool AvecFondu = false;

    private static ResourceDictionary? _clair;
    private static ResourceDictionary? _sombre;

    public static ModeTheme ModeCourant { get; private set; } = ModeTheme.Systeme;

    // Vrai si l'écran est réellement affiché en sombre en ce moment
    public static bool EstSombre { get; private set; }

    // Déclenché après chaque changement (sert à mettre à jour l'icône soleil / lune)
    public static event Action<bool>? ThemeChange;

    private static string Fichier => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cintre", "theme.json");

    // Lit le choix enregistré (Système par défaut)
    public static ModeTheme Charger()
    {
        try
        {
            if (File.Exists(Fichier))
            {
                var texte = File.ReadAllText(Fichier);
                var donnees = JsonSerializer.Deserialize<DonneesTheme>(texte);
                if (donnees != null && Enum.TryParse<ModeTheme>(donnees.Mode, out var mode))
                    return mode;
            }
        }
        catch { /* fichier absent ou abîmé : on prend le choix par défaut */ }
        return ModeTheme.Systeme;
    }

    public static void Enregistrer(ModeTheme mode)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Fichier)!);
            File.WriteAllText(Fichier, JsonSerializer.Serialize(new DonneesTheme { Mode = mode.ToString() }));
        }
        catch { /* le choix ne sera simplement pas gardé au prochain lancement */ }
    }

    // À appeler au démarrage (avant d'ouvrir une fenêtre) : applique le choix enregistré sans animation
    public static void Demarrer() => Appliquer(Charger(), animer: false);

    // Applique un mode (avec un fondu de 300 ms) ; ne l'enregistre pas
    public static void Appliquer(ModeTheme mode) => Appliquer(mode, animer: AvecFondu);

    // Appelé par le bouton soleil / lune : bascule clair <-> sombre et enregistre le choix
    public static void Basculer()
    {
        try
        {
            var nouveau = EstSombre ? ModeTheme.Clair : ModeTheme.Sombre;
            Appliquer(nouveau);
            Enregistrer(nouveau);
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Basculer le thème", ex);
            MessageService.Erreur("Impossible de changer de thème :\n" + ex.Message);
        }
    }

    private static void Appliquer(ModeTheme mode, bool animer)
    {
        ModeCourant = mode;
        var sombre = mode == ModeTheme.Sombre || (mode == ModeTheme.Systeme && SystemeEstSombre());
        var cible = Palette(sombre);
        var res = Application.Current.Resources;

        foreach (var cle in cible.Keys)
        {
            if (cible[cle] is not SolidColorBrush voulu || res[cle] is not SolidColorBrush actuel)
                continue;

            if (!animer)
            {
                // Nouvelle brosse non figée : les écrans qui utilisent DynamicResource la prennent aussitôt
                res[cle] = new SolidColorBrush(voulu.Color);
                continue;
            }

            // Fondu : une nouvelle brosse part de la couleur actuelle et glisse vers la couleur voulue
            var brosse = new SolidColorBrush(actuel.Color);
            res[cle] = brosse;
            var anim = new ColorAnimation(voulu.Color, Duree) { EasingFunction = new SineEase() };
            anim.Completed += (_, _) =>
            {
                // On libère l'animation et on fixe la valeur (sinon elle bloquerait le changement suivant)
                brosse.BeginAnimation(SolidColorBrush.ColorProperty, null);
                brosse.Color = voulu.Color;
            };
            brosse.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }

        var change = sombre != EstSombre;
        EstSombre = sombre;
        if (change) ThemeChange?.Invoke(sombre);
    }

    private static ResourceDictionary Palette(bool sombre)
    {
        _clair ??= new ResourceDictionary { Source = UriClair };
        _sombre ??= new ResourceDictionary { Source = UriSombre };

        // Garde-fou : une clé oubliée dans le thème sombre resterait claire
        foreach (var cle in _clair.Keys)
            if (!_sombre.Contains(cle))
                System.Diagnostics.Debug.WriteLine($"[Theme] Clé manquante dans ColorsDark.xaml : {cle}");

        return sombre ? _sombre : _clair;
    }

    // Réglage Windows « Mode des applications » : 0 = sombre, 1 = clair
    private static bool SystemeEstSombre()
    {
        try
        {
            using var cle = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return cle?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    private sealed class DonneesTheme { public string Mode { get; set; } = "Systeme"; }
}
