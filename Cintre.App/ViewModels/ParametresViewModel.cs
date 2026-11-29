using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;
using Cintre.App.Views;
using Microsoft.Win32;

namespace Cintre.App.ViewModels;

// Propriétaire : Belvian
public class ParametresViewModel : ViewModelBase
{
    private const long TailleMaxLogo = 2 * 1024 * 1024;   // 2 Mo
    private const int CoteMaxLogo = 256;                  // pixels

    private string _nomPressing = "", _adresse = "", _telephone = "", _devise = "";
    private string _delai = "", _supplement = "", _seuil = "", _remise = "", _jours = "";
    private string _messageErreur = "";
    private ImageSource? _logoApercu;

    // Carte Email (configuration propre à ce PC, section "Email" de appsettings.json)
    private string _emailServeur = "", _emailPort = "587", _emailUtilisateur = "";
    private string _emailExpediteur = "", _emailNomExpediteur = "Cintré", _adresseTest = "";
    private bool _testEnCours;

    public string NomPressing { get => _nomPressing; set => SetProperty(ref _nomPressing, value); }
    public string Adresse { get => _adresse; set => SetProperty(ref _adresse, value); }
    public string Telephone { get => _telephone; set => SetProperty(ref _telephone, value); }
    public string Devise { get => _devise; set => SetProperty(ref _devise, value); }

    public string DelaiStandardJours { get => _delai; set => SetProperty(ref _delai, value); }
    public string SupplementUrgencePourcent { get => _supplement; set => SetProperty(ref _supplement, value); }
    public string SeuilPointsRemise { get => _seuil; set => SetProperty(ref _seuil, value); }
    public string RemiseFidelitePourcent { get => _remise; set => SetProperty(ref _remise, value); }
    public string JoursAbandon { get => _jours; set => SetProperty(ref _jours, value); }

    public string MessageErreur { get => _messageErreur; set => SetProperty(ref _messageErreur, value); }

    // ----- Carte Email -----
    public string EmailServeur { get => _emailServeur; set => SetProperty(ref _emailServeur, value); }
    public string EmailPort { get => _emailPort; set => SetProperty(ref _emailPort, value); }
    public string EmailUtilisateur { get => _emailUtilisateur; set => SetProperty(ref _emailUtilisateur, value); }
    public string EmailExpediteur { get => _emailExpediteur; set => SetProperty(ref _emailExpediteur, value); }
    public string EmailNomExpediteur { get => _emailNomExpediteur; set => SetProperty(ref _emailNomExpediteur, value); }
    public string AdresseTest { get => _adresseTest; set => SetProperty(ref _adresseTest, value); }

    // Recopié depuis le PasswordBox par la vue ; vide = on garde le mot de passe déjà enregistré
    public string MotDePasseEmail { get; set; } = "";

    // La vue vide le PasswordBox quand ce signal arrive
    public event Action? EffacerMotDePasseEmail;

    public bool PeutTester => !_testEnCours;
    public string TexteTest => _testEnCours ? "Envoi en cours…" : "Envoyer un email de test";

    // Aperçu du logo (vide s'il n'y en a pas)
    public ImageSource? LogoApercu
    {
        get => _logoApercu;
        private set
        {
            if (SetProperty(ref _logoApercu, value))
                OnPropertyChanged(nameof(ALogo));
        }
    }
    public bool ALogo => LogoApercu != null;

    // SuperAdmin en mode « Tous » : pas de pressing, donc pas de formulaire.
    // L'écran est recréé à chaque changement de pressing (NavigationService.Rafraichir).
    public bool AfficherFormulaire { get; } = Session.PeutEcrire;
    public bool AfficherVide => !AfficherFormulaire;

    public RelayCommand EnregistrerCommand { get; }
    public RelayCommand OuvrirServeurCommand { get; }
    public RelayCommand ChoisirLogoCommand { get; }
    public RelayCommand SupprimerLogoCommand { get; }
    public RelayCommand TesterEmailCommand { get; }

    public ParametresViewModel()
    {
        EnregistrerCommand = new RelayCommand(_ => Enregistrer());
        OuvrirServeurCommand = new RelayCommand(_ => OuvrirServeur());
        ChoisirLogoCommand = new RelayCommand(_ => ChoisirLogo());
        SupprimerLogoCommand = new RelayCommand(_ => SupprimerLogo());
        TesterEmailCommand = new RelayCommand(async _ => await TesterEmailAsync());
        Charger();
    }

    private void Charger()
    {
        MessageErreur = "";

        try
        {
            ParametresService.Recharger();
        }
        catch (Exception)
        {
            MessageErreur = "Impossible de lire les paramètres dans la base : valeurs par défaut affichées.";
        }

        NomPressing = ParametresService.NomPressing;
        Adresse = ParametresService.Adresse;
        Telephone = ParametresService.Telephone;
        Devise = ParametresService.Devise;

        DelaiStandardJours = ParametresService.DelaiStandardJours.ToString(CultureInfo.InvariantCulture);
        SupplementUrgencePourcent = ParametresService.SupplementUrgencePourcent.ToString(CultureInfo.InvariantCulture);
        SeuilPointsRemise = ParametresService.SeuilPointsRemise.ToString(CultureInfo.InvariantCulture);
        RemiseFidelitePourcent = ParametresService.RemiseFideliteMax.ToString(CultureInfo.InvariantCulture);
        JoursAbandon = ParametresService.JoursAbandon.ToString(CultureInfo.InvariantCulture);

        LogoApercu = ParametresService.Logo;

        ChargerEmail();
    }

    // Le mot de passe n'est jamais réaffiché
    private void ChargerEmail()
    {
        var c = ConfigService.ObtenirEmail();
        EmailServeur = c.Serveur;
        EmailPort = c.Port.ToString(CultureInfo.InvariantCulture);
        EmailUtilisateur = c.Utilisateur;
        EmailExpediteur = c.Expediteur;
        EmailNomExpediteur = c.NomExpediteur;
        AdresseTest = c.Expediteur;
    }

    private void OuvrirServeur()
    {
        var fenetre = new ConnexionBaseWindow();

        // On cherche la vraie fenêtre principale : Application.Current.MainWindow
        // peut être vide ou pointer sur la fenêtre qu'on vient de créer
        var principale = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
        if (principale != null)
            fenetre.Owner = principale;

        if (fenetre.ShowDialog() == true)
        {
            Charger();   // relit les paramètres depuis le serveur choisi
            ToastService.Succes("Connexion à la base enregistrée.");
        }
    }

    // ---------- Email ----------

    // Construit la configuration d'après les champs de la carte ; false (avec message) si le port est invalide
    private bool ConstruireConfigEmail(out ConfigEmail config)
    {
        var actuelle = ConfigService.ObtenirEmail();
        var utilisateur = EmailUtilisateur.Trim();

        config = new ConfigEmail
        {
            Serveur = EmailServeur.Trim(),
            Utilisateur = utilisateur,
            // Google affiche le mot de passe d'application en groupes séparés par des espaces
            MotDePasse = MotDePasseEmail.Length > 0 ? MotDePasseEmail.Replace(" ", "") : actuelle.MotDePasse,
            Expediteur = string.IsNullOrWhiteSpace(EmailExpediteur) ? utilisateur : EmailExpediteur.Trim(),
            NomExpediteur = string.IsNullOrWhiteSpace(EmailNomExpediteur) ? "Cintré" : EmailNomExpediteur.Trim(),
            ActiverSsl = actuelle.ActiverSsl
        };

        if (!LireEntier(EmailPort, 1, 65535, out var port))
        {
            MessageErreur = "Le port email doit être un nombre entre 1 et 65535 (587 recommandé).";
            return false;
        }
        config.Port = port;
        return true;
    }

    private void DefinirTestEnCours(bool valeur)
    {
        _testEnCours = valeur;
        OnPropertyChanged(nameof(PeutTester));
        OnPropertyChanged(nameof(TexteTest));
    }

    private async Task TesterEmailAsync()
    {
        MessageErreur = "";
        if (_testEnCours) return;

        if (!ConstruireConfigEmail(out var config)) return;

        var destinataire = AdresseTest.Trim();
        if (destinataire.Length == 0)
        {
            MessageErreur = "Saisis l'adresse qui recevra l'email de test.";
            return;
        }

        DefinirTestEnCours(true);
        try
        {
            var (ok, message) = await EmailService.TesterAsync(config, destinataire);
            if (ok)
                ToastService.Succes("Email de test envoyé à " + destinataire + ".");
            else
                MessageErreur = message;
        }
        finally
        {
            DefinirTestEnCours(false);
        }
    }

    // ---------- Logo ----------

    private void ChoisirLogo()
    {
        MessageErreur = "";
        if (!Session.PeutEcrire)
        {
            MessageErreur = "Choisis d'abord un pressing.";
            return;
        }

        var dialogue = new OpenFileDialog
        {
            Title = "Choisir le logo du pressing",
            Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
        };
        if (dialogue.ShowDialog() != true) return;

        try
        {
            if (new FileInfo(dialogue.FileName).Length > TailleMaxLogo)
            {
                MessageErreur = "Le logo est trop lourd (2 Mo au maximum).";
                return;
            }

            var octets = Redimensionner(File.ReadAllBytes(dialogue.FileName), CoteMaxLogo);
            ParametresService.DefinirLogo(octets);
            LogoApercu = ParametresService.Logo;
            ToastService.Succes("Logo enregistré.");
        }
        catch (NotSupportedException)
        {
            MessageErreur = "Ce fichier n'est pas une image lisible.";
        }
        catch (FileFormatException)
        {
            MessageErreur = "Ce fichier n'est pas une image lisible.";
        }
        catch (InvalidOperationException)
        {
            MessageErreur = "Choisis d'abord un pressing.";
        }
        catch (Exception)
        {
            MessageErreur = "Impossible d'enregistrer le logo.";
        }
    }

    private void SupprimerLogo()
    {
        MessageErreur = "";
        if (!Session.PeutEcrire)
        {
            MessageErreur = "Choisis d'abord un pressing.";
            return;
        }

        try
        {
            ParametresService.SupprimerLogo();
            LogoApercu = null;
            ToastService.Succes("Logo supprimé.");
        }
        catch (Exception)
        {
            MessageErreur = "Impossible de supprimer le logo.";
        }
    }

    // Réduit l'image à 256 pixels au plus (côté le plus long) et la renvoie en PNG
    private static byte[] Redimensionner(byte[] source, int coteMax)
    {
        var image = new BitmapImage();
        using (var flux = new MemoryStream(source))
        {
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = flux;
            image.EndInit();
        }

        BitmapSource final = image;
        var echelle = Math.Min(1.0, (double)coteMax / Math.Max(image.PixelWidth, image.PixelHeight));
        if (echelle < 1.0)
            final = new TransformedBitmap(image, new ScaleTransform(echelle, echelle));

        var encodeur = new PngBitmapEncoder();
        encodeur.Frames.Add(BitmapFrame.Create(final));
        using var sortie = new MemoryStream();
        encodeur.Save(sortie);
        return sortie.ToArray();
    }

    // ---------- Enregistrement ----------

    private void Enregistrer()
    {
        MessageErreur = "";

        if (!Session.PeutEcrire)
        {
            MessageErreur = "Choisis d'abord un pressing.";
            return;
        }
        if (string.IsNullOrWhiteSpace(NomPressing))
        {
            MessageErreur = "Le nom du pressing est obligatoire.";
            return;
        }
        if (string.IsNullOrWhiteSpace(Devise))
        {
            MessageErreur = "La devise est obligatoire.";
            return;
        }
        if (!LireEntier(DelaiStandardJours, 1, 365, out var delai))
        {
            MessageErreur = "Le délai standard doit être un nombre entier de jours (1 à 365).";
            return;
        }
        if (!LireNombre(SupplementUrgencePourcent, 0, 100, out var supplement))
        {
            MessageErreur = "Le supplément d'urgence doit être un pourcentage entre 0 et 100.";
            return;
        }
        if (!LireEntier(SeuilPointsRemise, 1, 100000, out var seuil))
        {
            MessageErreur = "Le seuil de points doit être un nombre entier positif.";
            return;
        }
        if (!LireNombre(RemiseFidelitePourcent, 0, 100, out var remise))
        {
            MessageErreur = "La remise de fidélité doit être un pourcentage entre 0 et 100.";
            return;
        }
        if (!LireEntier(JoursAbandon, 1, 3650, out var jours))
        {
            MessageErreur = "Le nombre de jours d'abandon doit être un entier positif.";
            return;
        }

        // Carte Email : validée avant d'écrire quoi que ce soit, enregistrée seulement si elle est remplie
        ConfigEmail? configEmail = null;
        if (!string.IsNullOrWhiteSpace(EmailServeur) || !string.IsNullOrWhiteSpace(EmailUtilisateur))
        {
            if (!ConstruireConfigEmail(out var c)) return;
            configEmail = c;
        }

        try
        {
            ParametreRepository.Definir("nom_pressing", NomPressing.Trim());
            ParametreRepository.Definir("adresse", Adresse?.Trim() ?? "");
            ParametreRepository.Definir("telephone", Telephone?.Trim() ?? "");
            ParametreRepository.Definir("devise", Devise.Trim());
            ParametreRepository.Definir("delai_standard_jours", delai.ToString(CultureInfo.InvariantCulture));
            ParametreRepository.Definir("supplement_urgence_pourcent", supplement.ToString(CultureInfo.InvariantCulture));
            ParametreRepository.Definir("seuil_points_remise", seuil.ToString(CultureInfo.InvariantCulture));
            ParametreRepository.Definir("remise_fidelite_pourcent", remise.ToString(CultureInfo.InvariantCulture));
            ParametreRepository.Definir("jours_abandon", jours.ToString(CultureInfo.InvariantCulture));

            // À ajouter quand T42 (Valdez) sera fusionnée : la table pressing garde aussi l'identité
            // PressingRepository.ModifierIdentite(Session.PressingCourantId!.Value,
            //     NomPressing.Trim(), Adresse?.Trim() ?? "", Telephone?.Trim() ?? "");

            ParametresService.Recharger();   // les autres modules voient les nouvelles valeurs
        }
        catch (InvalidOperationException)
        {
            MessageErreur = "Choisis d'abord un pressing.";
            return;
        }
        catch (Exception)
        {
            MessageErreur = "Enregistrement impossible : la base ne répond pas.";
            return;
        }

        if (configEmail != null)
        {
            try
            {
                ConfigService.EnregistrerEmail(configEmail);
                MotDePasseEmail = "";
                EffacerMotDePasseEmail?.Invoke();
            }
            catch (Exception)
            {
                MessageErreur = "Paramètres enregistrés, mais la configuration email n'a pas pu être écrite dans appsettings.json.";
                return;
            }
        }

        ToastService.Succes("Paramètres enregistrés.");
    }

    private static bool LireEntier(string texte, int min, int max, out int valeur)
        => int.TryParse(texte?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out valeur)
           && valeur >= min && valeur <= max;

    // Accepte "12.5" et "12,5"
    private static bool LireNombre(string texte, decimal min, decimal max, out decimal valeur)
        => decimal.TryParse(texte?.Trim().Replace(',', '.'), NumberStyles.Number,
                            CultureInfo.InvariantCulture, out valeur)
           && valeur >= min && valeur <= max;
}