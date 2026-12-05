namespace Cintre.App.Models;

// Rôle d'un employé : il décide des écrans visibles (règle 8.7)
public enum RoleUtilisateur { SuperAdmin, Admin, Caissier, Operateur }

// Cycle de vie d'une commande (règle 8.4), dans l'ordre normal
public enum StatutCommande { Recu, EnTraitement, Pret, Retire, Annule }

public enum ModePaiement { Especes, MobileMoney, Carte }

public enum TypeIncident { Perte, Dommage, Autre }

// ===== Semaine 2 =====

// États de la licence (règles 8.1)
public enum EtatLicence { Valide, EssaiEnCours, Grace, Expiree, Invalide }

// Résultat du contrôle de licence à l'ouverture de la fenêtre principale
public enum ResultatGarde { Autorise, AutoriseAvecBandeau, Bloque }

public enum TypeMessage { Texte, Alerte, Ticket, Action }

public enum TypeConversation { Direct, Canal, Systeme }

//public enum ModeTheme { Clair, Sombre, Systeme }

public enum EtatConnexion { Connecte, Reconnexion, Perdue }