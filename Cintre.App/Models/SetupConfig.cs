namespace Cintre.App.Models;

public class SetupConfig
{
    public int Version { get; set; } = 1;
    public string Groupe { get; set; } = "";
    public SetupServeur Serveur { get; set; } = new();
    public SetupSuperAdmin SuperAdmin { get; set; } = new();
    public List<SetupPressing> Pressings { get; set; } = new();
}
public class SetupServeur
{
    public int Port { get; set; } = 5432;
    public string Base { get; set; } = "cintre_db";
    public string Utilisateur { get; set; } = "cintre_user";
    public string MotDePasse { get; set; } = "";
}
public class SetupSuperAdmin
{
    public string Nom { get; set; } = "";
    public string Login { get; set; } = "";
    public string Email { get; set; } = "";
    public string Telephone { get; set; } = "";
    public string MotDePasseTemporaire { get; set; } = "";
}
public class SetupPressing
{
    public string Code { get; set; } = "";
    public string Nom { get; set; } = "";
    public string Adresse { get; set; } = "";
    public string Telephone { get; set; } = "";
    public SetupAdmin Admin { get; set; } = new();
}
public class SetupAdmin
{
    public string Nom { get; set; } = "";
    public string Login { get; set; } = "";
    public string Telephone { get; set; } = "";
    public string MotDePasseTemporaire { get; set; } = "";
}
public class Prerequis
{
    public string Nom { get; set; } = "";
    public bool Present { get; set; }
    public string Detail { get; set; } = "";
}