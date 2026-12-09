using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Services;

namespace Cintre.App.Views;

// Propriétaire : Valdez (S2-20)
// Affiche et permet de copier les scripts de configuration PostgreSQL principale / secours
public partial class ScriptsSecoursWindow : Window
{
    private const string MessageIndisponible = "Scripts disponibles après la livraison de S2-11";
    private bool _initialise;

    public ScriptsSecoursWindow(string? adressePrincipaleParDefaut = null)
    {
        InitializeComponent();

        if (Application.Current?.MainWindow is { IsLoaded: true, IsVisible: true } principale
            && principale != this)
            Owner = principale;
        else
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

        TxtReseau.Text = DeterminerReseauParDefaut();
        TxtAdressePrincipale.Text = (adressePrincipaleParDefaut ?? "").Trim();
        TxtNomMachine.Text = Environment.MachineName;

        _initialise = true;
        ActualiserScriptPrincipal();
        ActualiserScriptSecours();
    }

    // Déplace la fenêtre sans barre de titre en glissant la carte
    private void Fond_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Principal_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_initialise)
            ActualiserScriptPrincipal();
    }

    private void Secours_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_initialise)
            ActualiserScriptSecours();
    }

    private void CopierPrincipal_Click(object sender, RoutedEventArgs e) => CopierScript(TxtScriptPrincipal);
    private void CopierSecours_Click(object sender, RoutedEventArgs e) => CopierScript(TxtScriptSecours);

    private void ActualiserScriptPrincipal()
    {
        var reseau = TxtReseau.Text.Trim();
        string? erreur = ValiderCidr(reseau);
        AfficherErreur(ErrReseau, erreur);

        if (erreur != null)
        {
            TxtScriptPrincipal.Text = "";
            BtnCopierPrincipal.IsEnabled = false;
            return;
        }

        GenererDansZone(
            () => ReplicationService.GenererScriptPrincipal(reseau),
            TxtScriptPrincipal, BtnCopierPrincipal, ErrReseau);
    }

    private void ActualiserScriptSecours()
    {
        var adresse = TxtAdressePrincipale.Text.Trim();
        var nom = TxtNomMachine.Text.Trim();

        string? erreurAdresse = ValiderAdresseIp(adresse);
        string? erreurNom = string.IsNullOrWhiteSpace(nom) ? "Saisis le nom de cette machine." : null;
        AfficherErreur(ErrAdressePrincipale, erreurAdresse);
        AfficherErreur(ErrNomMachine, erreurNom);

        if (erreurAdresse != null || erreurNom != null)
        {
            TxtScriptSecours.Text = "";
            BtnCopierSecours.IsEnabled = false;
            return;
        }

        GenererDansZone(
            () => ReplicationService.GenererScriptSecours(adresse, nom),
            TxtScriptSecours, BtnCopierSecours, ErrAdressePrincipale);
    }

    private static void GenererDansZone(
        Func<string> generer, TextBox zoneScript, Button btnCopier, TextBlock zoneErreur)
    {
        try
        {
            zoneScript.Text = generer();
            btnCopier.IsEnabled = !string.IsNullOrEmpty(zoneScript.Text);
        }
        catch (NotImplementedException)
        {
            zoneScript.Text = MessageIndisponible;
            btnCopier.IsEnabled = true;
        }
        catch (Exception ex)
        {
            AfficherErreur(zoneErreur, "Génération impossible : " + ex.Message);
            zoneScript.Text = "";
            btnCopier.IsEnabled = false;
        }
    }

    private static void CopierScript(TextBox zone)
    {
        if (string.IsNullOrEmpty(zone.Text))
            return;

        try
        {
            Clipboard.SetText(zone.Text);
            ToastService.Succes("Script copié");
        }
        catch
        {
            // Le presse-papiers Windows peut être occupé par une autre application
            ToastService.Erreur("Copie impossible, réessaie");
        }
    }

    private static void AfficherErreur(TextBlock bloc, string? message)
    {
        bloc.Text = message ?? "";
        bloc.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    // Tailscale utilise la plage 100.64.0.0/10 ; sinon on propose le sous-réseau /24 de la première IP locale
    private static string DeterminerReseauParDefaut()
    {
        var adresses = ReseauHelper.ObtenirAdressesIp();
        if (adresses.Count == 0)
            return "";

        var premiere = adresses[0];
        if (ReseauHelper.EstAdresseTailscale(premiere))
            return "100.64.0.0/10";

        var octets = premiere.Split('.');
        return octets.Length == 4
            ? $"{octets[0]}.{octets[1]}.{octets[2]}.0/24"
            : "";
    }

    private static string? ValiderCidr(string reseau)
    {
        if (string.IsNullOrWhiteSpace(reseau))
            return "Saisis un réseau autorisé (ex. 100.64.0.0/10).";

        var morceaux = reseau.Split('/');
        if (morceaux.Length != 2
            || !EstIpv4Valide(morceaux[0])
            || !int.TryParse(morceaux[1], out int masque)
            || masque < 0 || masque > 32)
        {
            return "Format CIDR invalide (ex. 100.64.0.0/10 ou 192.168.1.0/24).";
        }
        return null;
    }

    private static string? ValiderAdresseIp(string adresse)
    {
        if (string.IsNullOrWhiteSpace(adresse))
            return "Saisis l'adresse IP de la machine principale.";

        return EstIpv4Valide(adresse)
            ? null
            : "Adresse IPv4 invalide (ex. 100.64.0.10).";
    }

    // Exige exactement 4 octets séparés par des points pour éviter qu'un entier seul soit accepté par IPAddress.TryParse
    private static bool EstIpv4Valide(string texte) =>
        texte.Split('.').Length == 4
        && IPAddress.TryParse(texte, out var ip)
        && ip.AddressFamily == AddressFamily.InterNetwork;
}
