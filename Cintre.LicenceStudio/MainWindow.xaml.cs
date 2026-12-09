using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Cintre.App.Models;
using Microsoft.Win32;

namespace Cintre.LicenceStudio;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<SetupPressing> _pressingsSetup = new();

    public MainWindow()
    {
        InitializeComponent();
        PlanBox.ItemsSource = GenerateurLicence.Plans;
        PlanBox.SelectionChanged += PlanBox_SelectionChanged;
        PlanBox.SelectedItem = "ANNUELLE";
        PressingsSetupListe.ItemsSource = _pressingsSetup;
        ActualiserEtatCle();
    }

    // La date d'expiration se propose toute seule selon le plan (modifiable)
    private void PlanBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var aujourdhui = DateTime.Today;
        ExpirePicker.SelectedDate = PlanBox.SelectedItem switch
        {
            "ESSAI_7J" => aujourdhui.AddDays(7),
            "ESSAI_30J" => aujourdhui.AddDays(30),
            "PERMANENTE" => new DateTime(2099, 12, 31),
            _ => aujourdhui.AddYears(1)
        };
    }

    private void ActualiserEtatCle()
    {
        bool existe = File.Exists(CleurService.CheminCleParDefaut);
        bool ouverte = CleurService.EstDeverrouille;

        BtnGenerer.IsEnabled = !existe;
        ConfirmBox.IsEnabled = !existe;
        BtnDeverrouiller.IsEnabled = existe && !ouverte;
        BtnGenererLicence.IsEnabled = ouverte;
        BtnGenererSetup.IsEnabled = ouverte;

        if (existe)
        {
            try { ClePubliqueBox.Text = CleurService.LireClePublique(CleurService.CheminCleParDefaut); }
            catch (Exception) { ClePubliqueBox.Text = ""; }
        }

        StatutCle.Text = ouverte
            ? "Clé déverrouillée : tu peux générer des licences."
            : existe
                ? "Clé trouvée (" + CleurService.CheminCleParDefaut + "). Entre ta phrase secrète puis clique sur Déverrouiller."
                : "Aucune clé. Choisis une phrase secrète d'au moins 12 caractères, confirme-la, puis génère la paire.";
    }

    private void BtnGenerer_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (PhraseBox.Password != ConfirmBox.Password)
                throw new ArgumentException("Les deux phrases secrètes ne sont pas identiques.");

            var (publique, privee) = CleurService.GenererPaire(PhraseBox.Password);
            CleurService.Enregistrer(CleurService.CheminCleParDefaut, publique, privee);
            CleurService.Deverrouiller(CleurService.CheminCleParDefaut, PhraseBox.Password);

            ClePubliqueBox.Text = publique;
            PhraseBox.Clear();
            ConfirmBox.Clear();
            ActualiserEtatCle();

            MessageBox.Show(
                "Paire de clés créée.\n\n1. Colle la clé publique dans CleLicence.cs de l'application.\n" +
                "2. Sauvegarde le fichier cintre.cle sur une clé USB (il est chiffré) et retiens ta phrase : " +
                "sans elle, aucune licence ne pourra plus être émise.\n\nFichier : " + CleurService.CheminCleParDefaut,
                "Clé générée", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Génération impossible", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnDeverrouiller_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ClePubliqueBox.Text = CleurService.Deverrouiller(CleurService.CheminCleParDefaut, PhraseBox.Password);
            PhraseBox.Clear();
            ActualiserEtatCle();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Déverrouillage impossible", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnCopier_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ClePubliqueBox.Text))
            Clipboard.SetText(ClePubliqueBox.Text);
    }

    private void BtnGenererLicence_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(PressingsBox.Text, out int pressings) || !int.TryParse(MachinesBox.Text, out int machines))
                throw new ArgumentException("Pressings max et Machines max doivent être des nombres.");
            if (ExpirePicker.SelectedDate is not DateTime expire)
                throw new ArgumentException("Choisis une date d'expiration.");
            if (expire.Date < DateTime.Today && ModeTest.IsChecked != true)
                throw new ArgumentException("La date d'expiration est déjà passée.");

            var options = new List<string>();
            if (OptRenommer.IsChecked == true) options.Add("RENOMMER_APP");
            if (OptMarque.IsChecked == true) options.Add("MARQUE_BLANCHE");

            string contenu = GenerateurLicence.Creer(GroupeBox.Text, (string)PlanBox.SelectedItem, expire,
                pressings, machines, options.ToArray(), InstallationBox.Text);

            string nomGroupe = string.Concat(GroupeBox.Text.Where(char.IsLetterOrDigit));
            var dialogue = new SaveFileDialog
            {
                Title = "Enregistrer la licence",
                FileName = $"licence-{nomGroupe}-{DateTime.Today:yyyyMMdd}.cintre-licence",
                DefaultExt = ".cintre-licence",
                Filter = "Licence Cintré (*.cintre-licence)|*.cintre-licence"
            };
            if (dialogue.ShowDialog(this) != true)
            {
                Afficher("Génération annulée : aucun fichier enregistré.", Brushes.DimGray);
                return;
            }

            File.WriteAllText(dialogue.FileName, contenu, new UTF8Encoding(false));
            Afficher("Licence enregistrée : " + dialogue.FileName, Brushes.ForestGreen);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Afficher(ex.Message, Brushes.Crimson);
        }
        catch (Exception ex)
        {
            Afficher("Erreur inattendue : " + ex.Message, Brushes.Crimson);
        }
    }

    private void BtnAjouterPressing_Click(object sender, RoutedEventArgs e)
    {
        _pressingsSetup.Add(new SetupPressing { Admin = new SetupAdmin() });
    }

    private void BtnGenererSetup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(ServeurPortBox.Text, out int port))
                throw new ArgumentException("Le port du serveur doit être un nombre.");

            var config = new SetupConfig
            {
                Version = 1,
                Groupe = GroupeSetupBox.Text.Trim(),
                Serveur = new SetupServeur
                {
                    Port = port,
                    Base = ServeurBaseBox.Text.Trim(),
                    Utilisateur = ServeurUtilisateurBox.Text.Trim(),
                    MotDePasse = ServeurMotDePasseBox.Password
                },
                SuperAdmin = new SetupSuperAdmin
                {
                    Nom = SuperAdminNomBox.Text.Trim(),
                    Login = SuperAdminLoginBox.Text.Trim(),
                    Email = SuperAdminEmailBox.Text.Trim(),
                    Telephone = SuperAdminTelephoneBox.Text.Trim(),
                    MotDePasseTemporaire = SuperAdminMotDePasseBox.Password
                },
                Pressings = _pressingsSetup.ToList()
            };

            byte[] contenu = GenerateurSetup.Creer(config, PhraseSetupBox.Password);

            string nomGroupe = string.Concat(GroupeSetupBox.Text.Where(char.IsLetterOrDigit));
            var dialogue = new SaveFileDialog
            {
                Title = "Générer le fichier .cintre-setup",
                FileName = $"setup-{nomGroupe}-{DateTime.Today:yyyyMMdd}.cintre-setup",
                DefaultExt = ".cintre-setup",
                Filter = "Paramétrage Cintré (*.cintre-setup)|*.cintre-setup"
            };
            if (dialogue.ShowDialog(this) != true)
            {
                ResultatSetup.Text = "Génération annulée : aucun fichier enregistré.";
                return;
            }

            File.WriteAllBytes(dialogue.FileName, contenu);
            ResultatSetup.Text = "Fichier enregistré : " + dialogue.FileName;
        }
        catch (Exception ex)
        {
            ResultatSetup.Text = "Génération impossible : " + ex.Message;
        }
    }

    private void Afficher(string message, Brush couleur)
    {
        ResultatLicence.Text = message;
        ResultatLicence.Foreground = couleur;
    }
}