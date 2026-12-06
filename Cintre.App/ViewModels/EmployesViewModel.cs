using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Cintre.App.Data;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels;

// Une carte de l'écran : l'employé, son rôle et sa photo (ou ses initiales)
public class EmployeCarte : ViewModelBase
{
    private BitmapSource? _photo;
    private string? _matricule;

    public int Id { get; set; }
    public string Nom { get; set; } = "";
    public string Role { get; set; } = "";
    public string RoleLibelle => Role switch
    {
        "Admin" => "Administrateur",
        "Operateur" => "Opérateur",
        _ => Role
    };
    public string PressingNom { get; set; } = "";   // rempli seulement en mode Tous
    public string? Matricule { get => _matricule; set => SetProperty(ref _matricule, value); }
    public BitmapSource? Photo { get => _photo; set => SetProperty(ref _photo, value); }
}

// Propriétaire : Raïssa (S2-39 à S2-41). Photo, badge, fiche employé
public class EmployesViewModel : ViewModelBase
{
    private const long PoidsMaxImage = 25L * 1024 * 1024;   // une photo de téléphone fait quelques Mo

    public ObservableCollection<EmployeCarte> Employes { get; } = new();

    public ICommand ImporterPhotoCommand { get; }

    public EmployesViewModel()
    {
        ImporterPhotoCommand = new RelayCommand(p => ImporterPhoto(p as EmployeCarte));
        Charger();
    }

    public bool ModeTous => Session.EstSuperAdmin && Session.PressingCourantId is null;
    public bool EstVide => Employes.Count == 0;
    public string SousTitre => $"Photo, badge et fiche de chaque employé · {Session.LibelleContexte}";

    // Appelée par l'écran à chaque changement de pressing
    public void Recharger()
    {
        Charger();
        OnPropertyChanged(nameof(ModeTous));
        OnPropertyChanged(nameof(SousTitre));
    }

    private void Charger()
    {
        Employes.Clear();
        try
        {
            foreach (var l in EmployeProfilRepository.ListerEmployes())
            {
                var carte = new EmployeCarte
                {
                    Id = l.Id,
                    Nom = l.Nom,
                    Role = l.Role,
                    PressingNom = ModeTous ? l.PressingNom ?? "" : "",
                    Matricule = l.Matricule
                };

                // Premier passage : le profil (matricule, jeton de badge) est créé à la volée
                if (carte.Matricule == null)
                {
                    try { carte.Matricule = EmployeProfilRepository.CreerSiAbsent(l.Id).Matricule; }
                    catch (UnauthorizedAccessException) { /* hors de portée : pas de matricule */ }
                }

                carte.Photo = AvatarService.ObtenirImage(l.Id);
                Employes.Add(carte);
            }
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Impossible de charger les employés : " + ex.Message);
        }
        OnPropertyChanged(nameof(EstVide));
    }

    private void ImporterPhoto(EmployeCarte? e)
    {
        if (e == null) return;

        var boite = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"Photo de {e.Nom}",
            Filter = "Images (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
        };
        if (boite.ShowDialog() != true) return;

        try
        {
            if (new FileInfo(boite.FileName).Length > PoidsMaxImage)
            {
                MessageService.Erreur("Cette image est trop lourde (25 Mo maximum).");
                return;
            }

            // Réduite à 400 px puis stockée dans la base ; l'avatar en mémoire est renouvelé
            var octets = ImageHelper.Redimensionner(boite.FileName, 400);
            EmployeProfilRepository.DefinirPhoto(e.Id, octets);
            AvatarService.Invalider(e.Id);
            e.Photo = AvatarService.ObtenirImage(e.Id);
            MessageService.Succes($"Photo de {e.Nom} enregistrée.");
        }
        catch (UnauthorizedAccessException ex)
        {
            MessageService.Erreur(ex.Message);
        }
        catch (Exception)
        {
            // Message volontairement sans détail : on ne recopie jamais le contenu d'une photo
            MessageService.Erreur("Impossible d'importer cette image. Choisissez un fichier JPG, PNG ou BMP valide.");
        }
    }
}
