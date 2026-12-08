using System.Security.Cryptography;
using Cintre.App.Models;
using Dapper;

namespace Cintre.App.Services;

public static class ReplicationService
{
    private static readonly object _verrouReplication = new();
    private static string? _motDePasseReplicatorDerniereGeneration;

    // Script PowerShell administrateur pour la machine principale ; jamais exécuté par Cintré
    public static string GenererScriptPrincipal(string reseauAutorise)
    {
        if (string.IsNullOrWhiteSpace(reseauAutorise))
            throw new ArgumentException("Réseau autorisé vide.", nameof(reseauAutorise));

        string reseau = reseauAutorise.Trim();
        if (reseau.Any(char.IsWhiteSpace)
            || reseau.Contains('#') || reseau.Contains('\r') || reseau.Contains('\n')
            || reseau.Contains('$') || reseau.Contains('"') || reseau.Contains('\'') || reseau.Contains('`'))
            throw new ArgumentException("Réseau autorisé invalide.", nameof(reseauAutorise));

        string motDePasseReplicator;
        lock (_verrouReplication)
        {
            motDePasseReplicator = NouveauMotDePasseReplicator();   // aléatoire à chaque génération, jamais journalisé
            _motDePasseReplicatorDerniereGeneration = motDePasseReplicator;
        }

        return $$"""
#Requires -RunAsAdministrator
$ErrorActionPreference = "Stop"

# Cintré haute disponibilité : réplication PostgreSQL de la machine principale
$service = "postgresql-x64-16"
$bin     = "C:\Program Files\PostgreSQL\16\bin"
$data    = "C:\Program Files\PostgreSQL\16\data"
$conf    = Join-Path $data "postgresql.conf"
$pgHba   = Join-Path $data "pg_hba.conf"

$motDePasseReplicator = '{{motDePasseReplicator}}'

# Réglages de réplication : ajoutés à la fin, les dernières valeurs gagnent
Add-Content -Path $conf -Value @(
    "",
    "# Cintré haute disponibilité",
    "listen_addresses = '*'",
    "wal_level = replica",
    "max_wal_senders = 10",
    "max_replication_slots = 10",
    "hot_standby = on",
    "wal_keep_size = 512MB"
)

$ligneHba = "host    replication    replicator    {{reseau}}    scram-sha-256"
$contenuHba = Get-Content -Path $pgHba -Raw
if ($contenuHba -notmatch [regex]::Escape($ligneHba)) {
    Add-Content -Path $pgHba -Value $ligneHba
}

# Rôle replicator : créé ou remis à jour, sans afficher le mot de passe
$psql = Join-Path $bin "psql.exe"
$roleExiste = & $psql -U postgres -d postgres -tAc "SELECT 1 FROM pg_roles WHERE rolname = 'replicator'"
if ($LASTEXITCODE -ne 0) { throw "Connexion psql impossible." }

if ($roleExiste -match "1") {
    & $psql -U postgres -d postgres -c "ALTER ROLE replicator WITH REPLICATION LOGIN PASSWORD '$motDePasseReplicator'"
} else {
    & $psql -U postgres -d postgres -c "CREATE ROLE replicator WITH REPLICATION LOGIN PASSWORD '$motDePasseReplicator'"
}
if ($LASTEXITCODE -ne 0) { throw "Création du rôle replicator impossible." }

& $psql -U postgres -d postgres -c "GRANT EXECUTE ON FUNCTION pg_promote(boolean, integer) TO cintre_user"
if ($LASTEXITCODE -ne 0) { throw "Droit pg_promote impossible." }

Restart-Service -Name $service -Force
""";
    }

    // Script PowerShell administrateur pour une machine de secours ; jamais exécuté par Cintré
    public static string GenererScriptSecours(string adressePrincipale, string nomMachine)
    {
        if (string.IsNullOrWhiteSpace(adressePrincipale))
            throw new ArgumentException("Adresse principale vide.", nameof(adressePrincipale));
        if (string.IsNullOrWhiteSpace(nomMachine))
            throw new ArgumentException("Nom de machine vide.", nameof(nomMachine));

        string adresse = adressePrincipale.Trim();
        string machine = nomMachine.Trim();
        string slot = NomSlotReplication(machine);

        string motDePasseReplicator;
        lock (_verrouReplication)
        {
            // Si la machine principale vient d'être préparée, le secours reprend le mot de passe du rôle replicator
            motDePasseReplicator = _motDePasseReplicatorDerniereGeneration ?? NouveauMotDePasseReplicator();
            _motDePasseReplicatorDerniereGeneration = null;   // ne pas conserver le secret inutilement
        }

        return $$"""
#Requires -RunAsAdministrator
$ErrorActionPreference = "Stop"

# Cintré haute disponibilité : copie initiale puis suivi en lecture seule
$service = "postgresql-x64-16"
$bin     = "C:\Program Files\PostgreSQL\16\bin"
$data    = "C:\Program Files\PostgreSQL\16\data"

# ATTENTION : vide le dossier de données de cette machine de secours
Stop-Service -Name $service -ErrorAction SilentlyContinue

if (Test-Path $data) {
    Remove-Item "$data\*" -Recurse -Force
} else {
    New-Item -ItemType Directory -Path $data | Out-Null
}

$env:PGPASSWORD = '{{motDePasseReplicator}}'

try {
    & "$bin\pg_basebackup.exe" -h {{EchapperChainePowerShell(adresse)}} -p 5432 -U replicator `
        -D $data -R -X stream -C -S slot_{{slot}} -P
    if ($LASTEXITCODE -ne 0) { throw "pg_basebackup a échoué." }

    icacls $data /grant "NT AUTHORITY\NetworkService:(OI)(CI)F" /T
    if ($LASTEXITCODE -ne 0) { throw "Remise des droits icacls impossible." }

    Start-Service -Name $service
} finally {
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}
""";
    }

    // État de réplication de la base locale
    public static EtatReplication ObtenirEtat()
    {
        var etat = new EtatReplication();

        try
        {
            using var cx = DbConnectionFactory.CreerLocale();
            bool enRecuperation = cx.ExecuteScalar<bool>("SELECT pg_is_in_recovery()");
            etat.EnRecuperation = enRecuperation;

            if (enRecuperation)
            {
                etat.RetardOctets = cx.ExecuteScalar<long?>(
                    "SELECT pg_wal_lsn_diff(w.latest_end_lsn, pg_last_wal_replay_lsn())::bigint FROM pg_stat_wal_receiver w");

                string? statut = cx.ExecuteScalar<string?>("SELECT status FROM pg_stat_wal_receiver");
                string? expediteur = cx.ExecuteScalar<string?>("SELECT sender_host FROM pg_stat_wal_receiver");
                etat.Detail = statut == null
                    ? "Machine de secours sans flux reçu"
                    : "Flux : " + statut + (string.IsNullOrWhiteSpace(expediteur) ? "" : " depuis " + expediteur);
            }
            else
            {
                etat.NombreSecours = cx.ExecuteScalar<int>("SELECT COUNT(*)::int FROM pg_stat_replication");
                etat.RetardOctets = cx.ExecuteScalar<long?>(
                    "SELECT COALESCE(MAX(pg_wal_lsn_diff(pg_current_wal_lsn(), replay_lsn)), 0)::bigint FROM pg_stat_replication");
                etat.Detail = etat.NombreSecours == 0
                    ? "Aucun secours connecté"
                    : etat.NombreSecours + " machine(s) de secours connectée(s)";
            }
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Réplication : lecture de l'état", ex);
            etat.RetardOctets = null;
            etat.Detail = "Base injoignable";
        }

        return etat;
    }

    public static bool EstEnRecuperation()
    {
        try
        {
            using var cx = DbConnectionFactory.CreerLocale();
            return cx.ExecuteScalar<bool>("SELECT pg_is_in_recovery()");
        }
        catch (Exception ex)
        {
            Journal.Ecrire("Réplication : pg_is_in_recovery", ex);
            return false;
        }
    }

    // ---------- Outils internes ----------

    private static string NouveauMotDePasseReplicator()
        => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    private static string NomSlotReplication(string nomMachine)
    {
        var lettres = nomMachine.Trim().ToLowerInvariant().Select(c =>
            c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' ? c : '_').ToArray();
        string noyau = new(lettres);
        if (noyau.Length == 0) noyau = "machine";
        noyau = noyau.Trim('_');
        if (noyau.Length == 0) noyau = "machine";

        const int maxNoyau = 58;   // limite PostgreSQL : slot_ + nom, 63 caractères
        if (noyau.Length > maxNoyau) noyau = noyau[..maxNoyau];
        return noyau;
    }

    private static string EchapperChainePowerShell(string valeur)
        => "'" + valeur.Replace("'", "''") + "'";
}