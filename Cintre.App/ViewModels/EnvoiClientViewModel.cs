#nullable disable
using System;
using System.Globalization;
using System.Threading.Tasks;
using Cintre.App.Helpers;
using Cintre.App.Models;
using Cintre.App.Services;

namespace Cintre.App.ViewModels
{
    // T54 : fenêtre « Envoyer au client » (dépôt, prêt, retrait)
    public class EnvoiClientViewModel : ViewModelBase
    {
        private readonly EvenementNotification _evenement;
        private readonly Commande _commande;
        private readonly Client _client;

        private bool _imprimer, _emailCoche, _whatsAppCoche, _enCours;
        private string _etatImpression = "", _etatEmail = "", _etatWhatsApp = "";

        public event Action Termine;

        public string Titre { get; }
        public string Resume { get; }
        public bool ImpressionVisible { get; }
        public bool EmailDisponible { get; }
        public bool WhatsAppDisponible { get; }
        public string EmailInfo { get; } = "";
        public string WhatsAppInfo { get; } = "";

        public RelayCommand EnvoyerCommand { get; }
        public RelayCommand PasserCommand { get; }

        public bool Imprimer { get => _imprimer; set => SetProperty(ref _imprimer, value); }
        public bool EmailCoche { get => _emailCoche; set => SetProperty(ref _emailCoche, value); }
        public bool WhatsAppCoche { get => _whatsAppCoche; set => SetProperty(ref _whatsAppCoche, value); }
        public bool EnCours { get => _enCours; set => SetProperty(ref _enCours, value); }
        public string EtatImpression { get => _etatImpression; set => SetProperty(ref _etatImpression, value); }
        public string EtatEmail { get => _etatEmail; set => SetProperty(ref _etatEmail, value); }
        public string EtatWhatsApp { get => _etatWhatsApp; set => SetProperty(ref _etatWhatsApp, value); }

        public EnvoiClientViewModel(EvenementNotification evenement, Commande c, Client client)
        {
            _evenement = evenement;
            _commande = c;
            _client = client;

            Titre = evenement switch
            {
                EvenementNotification.Depot => "Dépôt enregistré",
                EvenementNotification.Pret => "Commande prête",
                _ => "Commande retirée"
            };

            string devise = "FCFA";
            try { devise = ParametresService.Devise; } catch { }
            Resume = c.NumeroTicket + " - " + c.ClientNom + " - "
                     + c.MontantTotal.ToString("N0", new CultureInfo("fr-FR")) + " " + devise;

            // Impression : seulement pour un dépôt, cochée par défaut
            ImpressionVisible = evenement == EvenementNotification.Depot;
            Imprimer = ImpressionVisible;

            // Email
            if (string.IsNullOrWhiteSpace(client?.Email))
                EmailInfo = "Ce client n'a pas d'email";
            else if (!EmailService.EstConfigure())
                EmailInfo = "Email non configuré (voir Paramètres)";
            else if (DejaEnvoye(CanalNotification.Email))
                EmailInfo = "Déjà envoyé";
            else
                EmailDisponible = true;
            EmailCoche = EmailDisponible;

            // WhatsApp
            if (string.IsNullOrEmpty(NotificationService.NormaliserTelephone(client?.Telephone)))
                WhatsAppInfo = "Numéro de téléphone invalide";
            else if (DejaEnvoye(CanalNotification.WhatsApp))
                WhatsAppInfo = "Déjà envoyé";
            else
                WhatsAppDisponible = true;
            WhatsAppCoche = WhatsAppDisponible;

            EnvoyerCommand = new RelayCommand(async _ => await EnvoyerAsync(), _ => !EnCours);
            PasserCommand = new RelayCommand(_ => Termine?.Invoke());
        }

        private bool DejaEnvoye(CanalNotification canal)
        {
            try { return NotificationService.ADejaEteEnvoyee(_commande.Id, _evenement, canal); }
            catch { return false; }
        }

        private async Task EnvoyerAsync()
        {
            if (EnCours) return;
            EnCours = true;
            bool echec = false;
            try
            {
                // 1. Impression
                if (Imprimer)
                {
                    try
                    {
                        TicketService.Imprimer(_commande, _client);
                        EtatImpression = "Imprimé";
                    }
                    catch (Exception ex)
                    {
                        EtatImpression = "Échec";
                        echec = true;
                        ToastService.Erreur("Impression impossible : " + ex.Message);
                    }
                }

                // 2. Email (PDF + image)
                byte[] png = null;
                if (EmailCoche || WhatsAppCoche)
                    png = TicketService.GenererImagePng(_commande, _client);

                if (EmailCoche)
                {
                    EtatEmail = "Envoi en cours...";
                    byte[] pdf = TicketService.GenererPdf(_commande, _client);
                    bool ok = await NotificationService.EnvoyerEmailAsync(_evenement, _commande, _client, pdf, png);
                    EtatEmail = ok ? "Envoyé" : "Échec";
                    if (!ok)
                    {
                        echec = true;
                        ToastService.Info("L'email n'a pas pu être envoyé.");
                    }
                }

                // 3. WhatsApp en dernier : il ouvre une application externe
                if (WhatsAppCoche)
                {
                    bool ok = NotificationService.PreparerWhatsApp(_evenement, _commande, _client, png);
                    EtatWhatsApp = ok ? "Conversation ouverte" : "Échec";
                    if (!ok) echec = true;
                }
            }
            catch (Exception ex)
            {
                echec = true;
                ToastService.Erreur("Envoi impossible : " + ex.Message);
            }
            finally
            {
                EnCours = false;
            }

            // 4. Tout est traité : on ferme (sauf en cas d'échec, pour lire les états)
            if (!echec) Termine?.Invoke();
        }
    }
}