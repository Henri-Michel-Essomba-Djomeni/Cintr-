using System.IO;
using System.Windows;
using System.Windows.Input;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Services;
using Microsoft.Win32;

namespace Cintre.App.ViewModels;

public class LicenceViewModel : ViewModelBase
{
    private string _etat = "";
    private string _plan = "";
    private string _expireLe = "";
    private int _joursRestants;
    private string _pressings = "—";
    private string _machines = "—";
    private bool _peutRenommer;
    private bool _peutMarqueBlanche;
    private string _nomMarque = BrandingService.NomApplicationDefaut;
    private string _signatureMarque = BrandingService.SignatureDefaut;

    public LicenceViewModel()
    {
        InstallerNouvelleLicence = new RelayCommand(_ => InstallerLicence());
        EnregistrerMarque = new RelayCommand(_ => EnregistrerMarquePersonnalisee());

        LicenceService.LicenceChangee += SurLicenceChangee;
        Rafraichir();
    }

    public string Etat
    {
        get => _etat;
        private set => SetProperty(ref _etat, value);
    }

    public string Plan
    {
        get => _plan;
        private set => SetProperty(ref _plan, value);
    }

    public string ExpireLe
    {
        get => _expireLe;
        private set => SetProperty(ref _expireLe, value);
    }

    public int JoursRestants
    {
        get => _joursRestants;
        private set => SetProperty(ref _joursRestants, value);
    }

    public string Pressings
    {
        get => _pressings;
        private set => SetProperty(ref _pressings, value);
    }

    public string Machines
    {
        get => _machines;
        private set => SetProperty(ref _machines, value);
    }

    public bool PeutRenommer
    {
        get => _peutRenommer;
        private set
        {
            if (SetProperty(ref _peutRenommer, value))
            {
                OnPropertyChanged(nameof(RenommerVerrouille));
                OnPropertyChanged(nameof(PeutEnregistrerMarque));
            }
        }
    }

    public bool PeutMarqueBlanche
    {
        get => _peutMarqueBlanche;
        private set
        {
            if (SetProperty(ref _peutMarqueBlanche, value))
            {
                OnPropertyChanged(nameof(MarqueBlancheVerrouille));
                OnPropertyChanged(nameof(PeutEnregistrerMarque));
            }
        }
    }

    public bool RenommerVerrouille => !PeutRenommer;
    public bool MarqueBlancheVerrouille => !PeutMarqueBlanche;
    public bool PeutEnregistrerMarque => PeutRenommer || PeutMarqueBlanche;

    public string NomMarque
    {
        get => _nomMarque;
        set => SetProperty(ref _nomMarque, value);
    }

    public string SignatureMarque
    {
        get => _signatureMarque;
        set => SetProperty(ref _signatureMarque, value);
    }

    public ICommand InstallerNouvelleLicence { get; }
    public ICommand EnregistrerMarque { get; }

    public void Rafraichir()
    {
        try
        {
            Etat = LicenceService.ObtenirEtat().ToString();

            var info = LicenceService.ObtenirInfo();
            Plan = info.Plan;
            ExpireLe = info.ExpireLe.ToString("dd/MM/yyyy");
            JoursRestants = LicenceService.JoursRestants();

            int pressings = PressingRepository.ObtenirTous(false).Count;
            Pressings = pressings + " / " + info.MaxPressings;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Écran Licence : état et pressings", ex);
            Etat = "Indisponible";
            Pressings = "—";
        }

        try
        {
            var info = LicenceService.ObtenirInfo();
            int machines = MachineRepository.ObtenirToutes().Count;   // MachineRepository existe dans develop
            Machines = machines + " / " + info.MaxMachines;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Écran Licence : machines", ex);
            Machines = "—";
        }

        try
        {
            PeutRenommer = BrandingService.PeutPersonnaliser("RENOMMER_APP");
            PeutMarqueBlanche = BrandingService.PeutPersonnaliser("MARQUE_BLANCHE");
            NomMarque = BrandingService.NomApplication;
            SignatureMarque = BrandingService.Signature;
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Écran Licence : marque", ex);
            PeutRenommer = false;
            PeutMarqueBlanche = false;
        }
    }

    private void InstallerLicence()
    {
        try
        {
            var dialogue = new OpenFileDialog
            {
                Title = "Installer une nouvelle licence",
                Filter = "Licence Cintré (*.cintre-licence)|*.cintre-licence|Tous les fichiers (*.*)|*.*",
                DefaultExt = ".cintre-licence"
            };

            if (dialogue.ShowDialog() != true) return;

            string contenu = File.ReadAllText(dialogue.FileName);
            var resultat = LicenceService.Installer(contenu);

            if (resultat.ok) ToastService.Succes(resultat.message);
            else ToastService.Erreur(resultat.message);

            Rafraichir();
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Écran Licence : installation", ex);
            ToastService.Erreur("Impossible de lire ou d'installer la licence.");
        }
    }

    private void EnregistrerMarquePersonnalisee()
    {
        try
        {
            var resultat = BrandingService.Definir(NomMarque, SignatureMarque);
            if (resultat.ok) ToastService.Succes(resultat.message);
            else ToastService.Erreur(resultat.message);
            Rafraichir();
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Écran Licence : enregistrement de la marque", ex);
            ToastService.Erreur("Impossible d'enregistrer la marque.");
        }
    }

    private void SurLicenceChangee()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess()) Rafraichir();
        else dispatcher.Invoke(Rafraichir);
    }
}
