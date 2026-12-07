using System.IO;
using System.Windows;
using System.Windows.Input;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;
using Microsoft.Win32;

namespace Cintre.App.ViewModels;

// Propriétaire : Essomba (S2-04)
public class ActivationViewModel : ViewModelBase
{
    private string _contenu = "";
    private string _message = "";
    private bool _messageEstErreur;

    public string TexteBlocage { get; } = LicenceGuard.MessagePourRole(RoleUtilisateur.SuperAdmin);
    public string InstallationId { get; }

    // Le texte de la licence : chargé depuis un fichier ou collé
    public string Contenu { get => _contenu; set => SetProperty(ref _contenu, value); }
    public string Message { get => _message; private set => SetProperty(ref _message, value); }
    public bool MessageEstErreur { get => _messageEstErreur; private set => SetProperty(ref _messageEstErreur, value); }

    public ICommand InstallerCommand { get; set; } = null!;
    public ICommand ChoisirFichierCommand { get; }
    public ICommand CollerCommand { get; }
    public ICommand CopierIdentifiantCommand { get; }
    public ICommand ExporterCommand { get; }

    // La fenêtre se ferme quand la licence est installée : l'application se débloque sans redémarrer
    public event Action? ActivationReussie;

    public ActivationViewModel()
    {
        try { InstallationId = LicenceService.ObtenirInstallationId(); }
        catch (Exception ex)
        {
            Journal.Ecrire("Lecture de l'identifiant d'installation", ex);
            InstallationId = "";
        }

        InstallerCommand = new RelayCommand(_ => Installer(), _ => !string.IsNullOrWhiteSpace(Contenu));
        ChoisirFichierCommand = new RelayCommand(_ => ChoisirFichier());
        CollerCommand = new RelayCommand(_ => Coller());
        CopierIdentifiantCommand = new RelayCommand(_ => CopierIdentifiant(), _ => !string.IsNullOrEmpty(InstallationId));
        ExporterCommand = new RelayCommand(_ => Exporter());
    }

    private void Installer()
    {
        var (ok, message) = LicenceService.Installer(Contenu);
        Afficher(message, !ok);
        if (ok) ActivationReussie?.Invoke();
    }

    private void ChoisirFichier()
    {
        var dialogue = new OpenFileDialog
        {
            Title = "Choisir le fichier de licence",
            Filter = "Licence Cintré (*.cintre-licence)|*.cintre-licence|Tous les fichiers (*.*)|*.*"
        };
        if (dialogue.ShowDialog() != true) return;

        try
        {
            Contenu = File.ReadAllText(dialogue.FileName);
            Afficher("Fichier chargé. Clique sur « Installer ».", false);
        }
        catch (Exception ex)
        {
            Afficher("Impossible de lire le fichier : " + ex.Message, true);
        }
    }

    private void Coller()
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                Contenu = Clipboard.GetText();
                Afficher("Clé collée. Clique sur « Installer ».", false);
            }
            else
            {
                Afficher("Le presse-papiers ne contient pas de texte.", true);
            }
        }
        catch (Exception)
        {
            Afficher("Impossible de lire le presse-papiers. Réessaie.", true);
        }
    }

    private void CopierIdentifiant()
    {
        try
        {
            Clipboard.SetText(InstallationId);
            Afficher("Identifiant copié.", false);
        }
        catch (Exception)
        {
            Afficher("Copie impossible. Réessaie.", true);
        }
    }

    private void Exporter()
    {
        try
        {
            LicenceGuard.ExportUrgence();
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Export d'urgence", ex);
            Afficher("L'export a échoué : " + ex.Message, true);
        }
    }

    private void Afficher(string message, bool erreur)
    {
        Message = message;
        MessageEstErreur = erreur;
    }
}