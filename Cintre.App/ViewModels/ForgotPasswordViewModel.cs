using System.Windows.Threading;
using Cintre.App.Helpers;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Propriétaire : Belvian (S2-33)
public class ForgotPasswordViewModel : ViewModelBase
{
    private bool _estEtape1 = true, _estEtape2, _estTerminee;
    private bool _compteurVisible, _compteurUrgent;
    private string _login = "", _messageErreur = "", _messageInfo = "";
    private string _forceTexte = "", _tempsRestant = "";
    private int _force;
    private int _secondesRestantes;

    private readonly DispatcherTimer _minuteur = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _fermeture = new() { Interval = TimeSpan.FromSeconds(2) };

    public bool EstEtape1 { get => _estEtape1; set => SetProperty(ref _estEtape1, value); }
    public bool EstEtape2 { get => _estEtape2; set => SetProperty(ref _estEtape2, value); }
    public bool EstTerminee { get => _estTerminee; set => SetProperty(ref _estTerminee, value); }

    public string Login { get => _login; set => SetProperty(ref _login, value); }
    public string MessageErreur { get => _messageErreur; set => SetProperty(ref _messageErreur, value); }
    public string MessageInfo { get => _messageInfo; set => SetProperty(ref _messageInfo, value); }

    public int Force { get => _force; set => SetProperty(ref _force, value); }
    public string ForceTexte { get => _forceTexte; set => SetProperty(ref _forceTexte, value); }

    public string TempsRestant { get => _tempsRestant; set => SetProperty(ref _tempsRestant, value); }
    public bool CompteurVisible { get => _compteurVisible; set => SetProperty(ref _compteurVisible, value); }
    public bool CompteurUrgent { get => _compteurUrgent; set => SetProperty(ref _compteurUrgent, value); }

    // Recopiés depuis les cases et les PasswordBox par la vue
    public string Code { get; set; } = "";
    public string NouveauMotDePasse { get; set; } = "";
    public string ConfirmationMotDePasse { get; set; } = "";

    public event Action? EtapeChangee;
    public event Action? Termine;

    public RelayCommand DemanderCommand { get; }
    public RelayCommand AllerEtape2Command { get; }
    public RelayCommand ValiderCommand { get; }
    public RelayCommand RetourCommand { get; }

    public ForgotPasswordViewModel(string loginInitial = "")
    {
        Login = loginInitial;

        DemanderCommand = new RelayCommand(_ => Demander());
        AllerEtape2Command = new RelayCommand(_ => AllerEtape2());
        ValiderCommand = new RelayCommand(_ => Valider());
        RetourCommand = new RelayCommand(_ => Retour());

        _minuteur.Tick += (_, _) => Decompter();
        _fermeture.Tick += (_, _) =>
        {
            _fermeture.Stop();
            Termine?.Invoke();
        };
    }

    public void Arreter()
    {
        _minuteur.Stop();
        _fermeture.Stop();
    }

    // ---------- Étape 1 ----------

    private void Demander()
    {
        MessageErreur = "";
        MessageInfo = "";

        if (string.IsNullOrWhiteSpace(Login))
        {
            MessageErreur = "Saisis ton identifiant.";
            return;
        }

        // TODO licence : si l'application est bloquée par la licence, afficher le message de blocage
        // (LicenceGuard.MessagePourRole) au lieu de continuer. À brancher quand LicenceGuard sera dans develop.

        try
        {
            RecuperationService.DemanderRecuperation(Login);
            // Même message que le compte existe ou non
            MessageInfo = RecuperationService.MessageDemandeEnvoyee;
        }
        catch (Exception ex) when (ex is not Npgsql.PostgresException
                            && (ex is Npgsql.NpgsqlException or TimeoutException or System.Net.Sockets.SocketException))
        {
            MessageErreur = "Impossible de joindre la base de données. Vérifie la connexion au serveur.";
        }
        catch (Exception)
        {
            MessageErreur = "Une erreur est survenue. Réessaie dans un instant.";
        }
    }

    private void AllerEtape2()
    {
        MessageErreur = "";
        MessageInfo = "";

        if (string.IsNullOrWhiteSpace(Login))
        {
            MessageErreur = "Saisis ton identifiant.";
            return;
        }

        EstEtape1 = false;
        EstEtape2 = true;
        DemarrerCompteur();
        EtapeChangee?.Invoke();
    }

    // ---------- Étape 2 ----------

    private void Valider()
    {
        MessageErreur = "";

        if (string.IsNullOrWhiteSpace(Login))
        {
            MessageErreur = "Saisis ton identifiant.";
            return;
        }
        if (Code.Length != 6 || !Code.All(char.IsDigit))
        {
            MessageErreur = "Saisis les 6 chiffres du code.";
            return;
        }
        if (NouveauMotDePasse != ConfirmationMotDePasse)
        {
            MessageErreur = "Les deux mots de passe sont différents.";
            return;
        }

        try
        {
            var resultat = RecuperationService.ValiderCode(Login, Code, NouveauMotDePasse);
            if (!resultat.ok)
            {
                MessageErreur = resultat.message;
                return;
            }
        }
        catch (Exception ex) when (ex is not Npgsql.PostgresException
                             && (ex is Npgsql.NpgsqlException or TimeoutException or System.Net.Sockets.SocketException))
        {
            MessageErreur = "Impossible de joindre la base de données. Vérifie la connexion au serveur.";
        }
        catch (Exception)
        {
            MessageErreur = "Une erreur est survenue. Réessaie dans un instant.";
        }

        // Réussi : coche verte, puis la fenêtre se ferme et on revient à la connexion
        _minuteur.Stop();
        EstEtape2 = false;
        EstTerminee = true;
        EtapeChangee?.Invoke();
        _fermeture.Start();
    }

    private void Retour()
    {
        _minuteur.Stop();
        MessageErreur = "";
        MessageInfo = "";
        CompteurVisible = false;
        EstEtape2 = false;
        EstEtape1 = true;
        EtapeChangee?.Invoke();
    }

    // ---------- Compte à rebours ----------

    private void DemarrerCompteur()
    {
        _minuteur.Stop();
        CompteurVisible = false;

        try
        {
            var secondes = RecuperationService.SecondesRestantes(Login);
            if (secondes == null) return;

            _secondesRestantes = secondes.Value;
            AfficherTemps();
            _minuteur.Start();
        }
        catch (Exception)
        {
            // Le compteur est un confort : s'il échoue, on continue sans lui
        }
    }

    private void Decompter()
    {
        _secondesRestantes--;
        if (_secondesRestantes <= 0)
        {
            _minuteur.Stop();
            CompteurVisible = false;
            MessageErreur = "Le code a expiré. Fais une nouvelle demande.";
            return;
        }
        AfficherTemps();
    }

    private void AfficherTemps()
    {
        TempsRestant = $"Valable encore {_secondesRestantes / 60:00}:{_secondesRestantes % 60:00}";
        CompteurUrgent = _secondesRestantes < 60;     // devient rouge sous 1 minute
        CompteurVisible = true;
    }

    // ---------- Force du mot de passe ----------

    public void MettreAJourForce()
    {
        var m = NouveauMotDePasse ?? "";
        var score = 0;
        if (m.Length >= 8) score++;
        if (m.Any(char.IsLower) && m.Any(char.IsUpper)) score++;
        if (m.Any(char.IsDigit)) score++;
        if (m.Any(c => !char.IsLetterOrDigit(c))) score++;
        if (m.Length < 6) score = Math.Min(score, 1);

        Force = m.Length == 0 ? 0 : Math.Max(1, score);
        ForceTexte = Force switch
        {
            0 => "",
            1 => "Faible",
            2 => "Moyen",
            3 => "Bon",
            _ => "Fort"
        };
    }
}