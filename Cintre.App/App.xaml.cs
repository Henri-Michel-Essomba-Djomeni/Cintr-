using System.IO;
using System.Windows;
using Cintre.App.Services;
using Cintre.App.Views;
using Cintre.App.Models;

namespace Cintre.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Toute erreur non gérée est écrite dans %AppData%\Cintre\erreur.log
        DispatcherUnhandledException += (_, args) => Journal.Ecrire("Erreur interface", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Journal.Ecrire("Erreur fatale", args.ExceptionObject as Exception ?? new Exception(args.ExceptionObject?.ToString()));

        // Thème choisi la dernière fois (clair, sombre ou celui de Windows), avant d'ouvrir une fenêtre
        ThemeService.Demarrer();

        // Pendant le démarrage, fermer une fenêtre ne doit pas arrêter l'application
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        if (!EtablirConnexionBase())
        {
            Shutdown();
            return;
        }

        // Déclare cette machine dans le registre du cluster et signale qu'elle est vivante (S2-19)
        MachineRegistryService.Demarrer();

        AgentHaService.Demarrer();
        Exit += (_, _) => AgentHaService.Arreter();

        // À partir d'ici, plus aucun accès sans utilisateur connecté
        Session.ConnexionObligatoire = true;

        if (!SeConnecter())
        {
            Shutdown();
            return;
        }

        OuvrirFenetrePrincipale();
    }

    // Teste la base ; si elle ne répond pas, ouvre l'écran de configuration du serveur.
    private static bool EtablirConnexionBase()
    {
        // Premier lancement : assistant d'installation sur le terrain avant « Connexion à la base ».
        string cheminAppSettings = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(cheminAppSettings))
        {
            try
            {
                var assistant = new SetupWizardWindow();
                _ = assistant.ShowDialog();   // annulé : on reprend le comportement habituel
            }
            catch (Exception ex)
            {
                // Seul le type d'erreur est journalisé : jamais de secret ni de contenu du fichier.
                Journal.Ecrire("Assistant d'installation", new InvalidOperationException(ex.GetType().Name));
            }
        }

        var test = DbConnectionFactory.Tester(ConfigService.Obtenir());

        // L'hôte habituel est peut-être tombé : on essaie les autres machines de la carte du cluster
        if (!test.ok)
            test = DbConnectionFactory.TesterCluster();

        if (!test.ok)
        {
            var configuration = new ConnexionBaseWindow();
            if (configuration.ShowDialog() != true)
                return false; // fenêtre fermée sans connexion valide
        }

        try
        {
            DatabaseInitializer.Initialiser();
            return true;
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Impossible d'initialiser la base :\n" + ex.Message);
            return false;
        }
    }

    // Affiche la connexion ; vrai si l'utilisateur s'est connecté
    private static bool SeConnecter()
    {
        var connexion = new LoginWindow();
        return connexion.ShowDialog() == true;
    }

        private static void OuvrirFenetrePrincipale()
    {
        // Contrôle de licence à l'ouverture de la fenêtre principale, jamais pendant le travail
        if (!LicenceAutorisee())
        {
            // Bloqué : retour à la connexion (le super administrateur pourra se connecter pour activer)
            AuthService.Deconnecter();
            if (SeConnecter())
                OuvrirFenetrePrincipale();
            else
                Current.Shutdown();
            return;
        }

        var fenetre = new MainWindow();
        Current.MainWindow = fenetre;
        Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
        fenetre.Show();
    }

    // Vrai si l'application peut s'ouvrir pour l'utilisateur connecté
    private static bool LicenceAutorisee()
    {
        if (LicenceGuard.Controler() != ResultatGarde.Bloque)
            return true;

        // Sans rôle connu, on traite comme un employé : il ne voit jamais l'écran d'activation
        var role = Session.UtilisateurCourant?.Role ?? RoleUtilisateur.Caissier;

        if (role == RoleUtilisateur.SuperAdmin)
        {
            new ActivationWindow().ShowDialog();
            return LicenceGuard.Controler() != ResultatGarde.Bloque;   // débloqué sans redémarrer
        }

        new BlocageWindow(role).ShowDialog();
        return false;
    }

    // Bouton Déconnexion : on ferme la fenêtre, on rouvre la connexion, et une connexion réussie
    // reconstruit la fenêtre (le menu se recalcule pour le rôle du nouvel utilisateur)
    public static void Deconnecter()
    {
        Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Current.MainWindow?.Close();
        AuthService.Deconnecter();

        if (SeConnecter())
            OuvrirFenetrePrincipale();
        else
            Current.Shutdown();
    }
}