namespace Cintre.App.Models;

// Un point manuel (de -10 à +10) donné par un administrateur, avec son motif
public class PointManuel
{
    public int Id { get; set; }
    public int Points { get; set; }
    public string Motif { get; set; } = "";
    public string AuteurNom { get; set; } = "";
    public DateTime CreeLe { get; set; }

    public string PointsTexte => Points > 0 ? $"+{Points}" : Points.ToString();
    public string Detail => $"« {Motif} » ({AuteurNom}, {CreeLe:dd/MM})";
}

// Une prime suggérée : l'administrateur la valide ou la refuse (rien n'est versé automatiquement)
public class PrimeADecider
{
    public int Id { get; set; }
    public int UtilisateurId { get; set; }
    public string Nom { get; set; } = "";
    public DateTime Periode { get; set; }
    public int Score { get; set; }
    public decimal Montant { get; set; }
    public string Statut { get; set; } = "Proposee";

    public string Texte => $"{Nom} : {Montant.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ')} FCFA (score {Score}/100, {Periode:MM/yyyy})";
}
