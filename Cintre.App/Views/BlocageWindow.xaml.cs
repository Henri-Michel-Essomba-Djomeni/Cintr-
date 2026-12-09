using System.Windows;
using Cintre.App.Data;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.Views;

// Écran de blocage pour l'Admin et les employés (le SuperAdmin a ActivationWindow)
public partial class BlocageWindow : Window
{
    private string? _telephone;

    public BlocageWindow(RoleUtilisateur role)
    {
        InitializeComponent();
        Title = BrandingService.NomApplication;
        TxtMessage.Text = LicenceGuard.MessagePourRole(role);

        // Seul l'administrateur peut joindre le super administrateur ; l'employé n'a que « Fermer »
        BtnContacter.Visibility = role == RoleUtilisateur.Admin ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Contacter_Click(object sender, RoutedEventArgs e)
    {
        string nom = "Super administrateur";
        try
        {
            var contact = LicenceRepository.ObtenirSuperAdmin();
            if (contact != null)
            {
                nom = contact.Value.nom;
                _telephone = contact.Value.telephone;
            }
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Contact du super administrateur", ex);
        }

        bool aUnNumero = !string.IsNullOrWhiteSpace(_telephone);
        TxtNom.Text = nom;
        TxtTelephone.Text = aUnNumero ? _telephone : "Numéro non renseigné";
        BtnCopier.IsEnabled = aUnNumero;
        BtnWhatsApp.IsEnabled = aUnNumero;

        BtnContacter.Visibility = Visibility.Collapsed;
        PanneauContact.Visibility = Visibility.Visible;
    }

    private void Copier_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_telephone ?? "");
            TxtRetour.Text = "Numéro copié.";
        }
        catch (Exception)
        {
            TxtRetour.Text = "Copie impossible. Réessaie.";
        }
    }

    private void WhatsApp_Click(object sender, RoutedEventArgs e)
    {
        bool ouvert = NotificationService.OuvrirWhatsApp(_telephone ?? "",
            "Bonjour, la licence de Cintré a expiré sur notre installation. Pouvez-vous l'activer ? Merci.");
        TxtRetour.Text = ouvert ? "" : "Ce numéro n'est pas utilisable pour WhatsApp.";
    }
}