-- 005 : récupération de mot de passe, sécurité des comptes, sanctions
ALTER TABLE utilisateur
  ADD COLUMN telephone VARCHAR(30),
  ADD COLUMN email VARCHAR(120),
  ADD COLUMN tentatives_echec INT NOT NULL DEFAULT 0,
  ADD COLUMN verrouille_jusqua TIMESTAMP,
  ADD COLUMN doit_changer_mdp BOOLEAN NOT NULL DEFAULT FALSE;
-- Pas de RLS ici : ces tables sont lues avant la connexion (le code filtre par pressing)
CREATE TABLE demande_recuperation (
  id SERIAL PRIMARY KEY,
  pressing_id INT REFERENCES pressing(id),
  utilisateur_id INT NOT NULL REFERENCES utilisateur(id),
  demandee_le TIMESTAMP NOT NULL DEFAULT NOW(),
  statut VARCHAR(20) NOT NULL DEFAULT 'Ouverte'
    CHECK (statut IN ('Ouverte','CodeGenere','Utilisee','Expiree','Refusee','Annulee')),
  code_hash VARCHAR(100),
  code_genere_le TIMESTAMP,
  code_expire_le TIMESTAMP,
  genere_par INT REFERENCES utilisateur(id),
  identite_verifiee BOOLEAN NOT NULL DEFAULT FALSE,
  essais INT NOT NULL DEFAULT 0,
  utilisee_le TIMESTAMP
);
CREATE INDEX ON demande_recuperation (utilisateur_id, demandee_le DESC);
CREATE INDEX ON demande_recuperation (pressing_id, statut);
CREATE TABLE code_secours (
  id SERIAL PRIMARY KEY,
  utilisateur_id INT NOT NULL REFERENCES utilisateur(id),
  code_hash VARCHAR(100) NOT NULL,
  cree_le TIMESTAMP NOT NULL DEFAULT NOW(),
  utilise_le TIMESTAMP
);
CREATE TABLE sanction (
  id SERIAL PRIMARY KEY,
  pressing_id INT NOT NULL DEFAULT app_pressing_id() REFERENCES pressing(id),
  utilisateur_id INT NOT NULL REFERENCES utilisateur(id),
  motif VARCHAR(40) NOT NULL CHECK (motif IN ('MotDePasseOublie3Fois','Autre')),
  montant NUMERIC(10,0) NOT NULL DEFAULT 0,
  statut VARCHAR(10) NOT NULL DEFAULT 'Proposee' CHECK (statut IN ('Proposee','Validee','Annulee')),
  creee_le TIMESTAMP NOT NULL DEFAULT NOW(),
  decidee_par INT REFERENCES utilisateur(id),
  decidee_le TIMESTAMP,
  commentaire VARCHAR(300)
);
ALTER TABLE sanction ENABLE ROW LEVEL SECURITY;
ALTER TABLE sanction FORCE ROW LEVEL SECURITY;
CREATE POLICY isolation_pressing ON sanction
  USING (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL))
  WITH CHECK (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL));
