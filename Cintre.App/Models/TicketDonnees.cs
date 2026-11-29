#nullable disable
using System.Windows.Media;

namespace Cintre.App.Models
{
    // T53 : toutes les données nécessaires pour dessiner un ticket.
    // Partagé par l'impression, l'export PNG et l'export PDF (même mise en page).
    public class TicketDonnees
    {
        public Commande Commande { get; set; }
        public Client Client { get; set; }

        public string NomPressing { get; set; } = "";
        public string Adresse { get; set; } = "";
        public string Telephone { get; set; } = "";
        public string Devise { get; set; } = "FCFA";

        // Facultatifs : si absents, le ticket se dessine sans eux, sans erreur.
        public ImageSource Qr { get; set; }
        public ImageSource Logo { get; set; }
    }
}
