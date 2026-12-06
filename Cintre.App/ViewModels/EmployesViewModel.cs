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

// Ce que montre la fiche employé (ouverte par un scan de badge ou un clic)
public class FicheEmploye
{
    public int Id { get; set; }
    public string Nom { get; set; } = "";
    public string Role { get; set; } = "";
    public string RoleLibelle { get; set; } = "";
    public string Pressing { get; set; } = "";
    public string Matricule { get; set; } = "";
    public string Statut { get; set; } = "";
    public string DernierPointage { get; set; } = "";
    public string ScoreMois { get; set; } = "";
    public BitmapSource? Photo { get; set; }
}

// Propriétaire : Raïssa (S2-39 à S2-41). Photo, badge, fiche employé
public class EmployesViewModel : ViewModelBase
{
    private const long PoidsMaxImage = 25L * 1024 * 1024;   // une photo de téléphone fait quelques Mo

    public ObservableCollection<EmployeCarte> Employes { get; } = new();

    public ICommand ImporterPhotoCommand { get; }
    public ICommand FermerFicheCommand { get; }

    private FicheEmploye? _fiche;
    private bool _scanVisible, _telephoneVisible;
    private string _texteScan = "", _urlJumelage = "";
    private BitmapSource? _qrJumelage;

    // Fiche ouverte (vide = fermée)
    public FicheEmploye? Fiche
    {
        get => _fiche;
        private set { if (SetProperty(ref _fiche, value)) OnPropertyChanged(nameof(FicheVisible)); }
    }
    public bool FicheVisible => _fiche != null;

    // Zone « Scanner un badge » : champ pour la douchette USB + jumelage d'un téléphone
    public bool ScanVisible { get => _scanVisible; set => SetProperty(ref _scanVisible, value); }
    public string TexteScan
    {
        get => _texteScan;
        set { if (SetProperty(ref _texteScan, value)) OnPropertyChanged(nameof(IndiceScanVisible)); }
    }
    public bool IndiceScanVisible => string.IsNullOrEmpty(_texteScan);
    public bool TelephoneVisible { get => _telephoneVisible; private set => SetProperty(ref _telephoneVisible, value); }
    public BitmapSource? QrJumelage { get => _qrJumelage; private set => SetProperty(ref _qrJumelage, value); }
    public string UrlJumelage { get => _urlJumelage; private set => SetProperty(ref _urlJumelage, value); }

    public EmployesViewModel()
    {
        ImporterPhotoCommand = new RelayCommand(p => ImporterPhoto(p as EmployeCarte));
        FermerFicheCommand = new RelayCommand(_ => Fiche = null);
        Charger();

        // Arrivé ici par un scan de badge depuis un autre écran : on ouvre directement la fiche
        var attente = BadgeScanService.PrendreFicheEnAttente();
        if (attente != null) OuvrirFiche(attente.Value);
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

    // ---------- Scan de badge et fiche ----------

    // Appelée à Entrée dans le champ (la douchette USB tape le texte puis Entrée)
    public void ValiderScan()
    {
        var texte = TexteScan;
        TexteScan = "";
        if (!string.IsNullOrWhiteSpace(texte))
            BadgeScanService.Scanner(texte);
    }

    // Ouvre la page de scan dans le navigateur de CET ordinateur : la webcam de l'ordinateur sert de lecteur.
    // Aucun réseau entre appareils : c'est la solution la plus sûre pour une démonstration.
    public void OuvrirScanWebcam()
    {
        if (!ScanServeurService.EstDemarre && !ScanServeurService.Demarrer())
            return;

        try
        {
            var url = $"https://localhost:{ScanServeurService.Port}/scan?t={ScanServeurService.Jeton}";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            MessageService.Info("Page de scan ouverte dans le navigateur. Si Chrome affiche un avertissement : Paramètres avancés, puis Continuer.");
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Impossible d'ouvrir le navigateur : " + ex.Message);
        }
    }

    // Démarre le serveur de scan (s'il ne l'est pas) et prépare le QR à scanner avec le téléphone
    public void PreparerTelephone()
    {
        if (!ScanServeurService.EstDemarre && !ScanServeurService.Demarrer())
            return;

        // Un téléphone sur le même Wi-Fi joint l'ordinateur par son adresse du réseau local (192.168.x.x, 10.x.x.x,
        // 172.16 à 31.x.x), pas par l'adresse Tailscale (100.x.x.x) que l'ordre par défaut place en premier.
        var lan = ReseauHelper.ObtenirAdressesIp().FirstOrDefault(EstAdresseLocale);
        var url = lan != null
            ? $"https://{lan}:{ScanServeurService.Port}/scan?t={ScanServeurService.Jeton}"
            : ScanServeurService.ObtenirUrlJumelage();
        if (url == null)
        {
            MessageService.Erreur("Aucune adresse réseau disponible : branchez l'ordinateur au Wi-Fi.");
            return;
        }
        QrJumelage = QrHelper.GenererQr(url, 6);
        UrlJumelage = url;
        TelephoneVisible = true;
    }

    // Adresse d'un réseau local privé (box, routeur, Wi-Fi d'une école)
    private static bool EstAdresseLocale(string ip)
    {
        var o = ip.Split('.');
        if (o.Length != 4 || !int.TryParse(o[0], out var a) || !int.TryParse(o[1], out var b)) return false;
        return a == 192 && b == 168 || a == 10 || a == 172 && b >= 16 && b <= 31;
    }

    // Ouvre la fiche d'un employé : identité, statut du compte, dernier pointage, score du mois
    public void OuvrirFiche(int utilisateurId)
    {
        try
        {
            var ligne = EmployeProfilRepository.ObtenirLigne(utilisateurId);
            if (ligne == null)
            {
                MessageService.Erreur("Badge inconnu");
                return;
            }
            var profil = EmployeProfilRepository.CreerSiAbsent(utilisateurId);

            Fiche = new FicheEmploye
            {
                Id = ligne.Id,
                Nom = ligne.Nom,
                Role = ligne.Role,
                RoleLibelle = ligne.RoleLibelle,
                Pressing = ligne.PressingNom ?? "Tous les pressings",
                Matricule = profil.Matricule,
                Statut = ligne.Actif ? "Compte actif" : "Compte désactivé",
                DernierPointage = TexteDernierPointage(utilisateurId),
                ScoreMois = TexteScoreMois(utilisateurId),
                Photo = AvatarService.ObtenirImage(utilisateurId)
            };
        }
        catch (UnauthorizedAccessException)
        {
            MessageService.Erreur("Accès refusé");
        }
        catch (Exception ex)
        {
            MessageService.Erreur("Impossible d'ouvrir la fiche : " + ex.Message);
        }
    }

    private static string TexteDernierPointage(int utilisateurId)
    {
        var p = PointageRepository.ObtenirDernier(utilisateurId);
        if (p == null) return "Aucun pointage";
        return p.Depart == null
            ? $"Arrivée le {p.Arrivee:dd/MM/yyyy à HH:mm} (toujours présent)"
            : $"{p.Arrivee:dd/MM/yyyy} : {p.Arrivee:HH:mm} à {p.Depart:HH:mm}";
    }

    // Le calcul du score arrive avec la tâche S2-43 : d'ici là, la fiche indique « Pas encore calculé »
    private static string TexteScoreMois(int utilisateurId)
    {
        try
        {
            var maintenant = DateTime.Now;
            var score = NotationService.CalculerScore(utilisateurId, maintenant.Year, maintenant.Month);
            return $"{score.Total:0} / 100";
        }
        catch (NotImplementedException)
        {
            return "Pas encore calculé";
        }
        catch (Exception)
        {
            return "Indisponible";
        }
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
