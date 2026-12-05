-- 008 : machines du cluster, sauvegardes, événements (tables globales)
CREATE TABLE machine (
  id SERIAL PRIMARY KEY,
  nom VARCHAR(80) NOT NULL,
  adresse VARCHAR(60) NOT NULL UNIQUE,
  pressing_id INT REFERENCES pressing(id),
  role_actuel VARCHAR(10) NOT NULL DEFAULT 'Client'
    CHECK (role_actuel IN ('Principale','Secours','Client')),
  eligible_hote BOOLEAN NOT NULL DEFAULT FALSE,
  priorite INT NOT NULL DEFAULT 100,
  derniere_vue TIMESTAMP,
  lsn VARCHAR(40),
  retard_octets BIGINT,
  dernier_backup TIMESTAMP,
  version_app VARCHAR(20),
  maintenance_jusqua TIMESTAMP
);
CREATE TABLE sauvegarde (
  id SERIAL PRIMARY KEY,
  fichier VARCHAR(200) NOT NULL,
  taille_octets BIGINT,
  type VARCHAR(10) NOT NULL CHECK (type IN ('Auto','Manuelle')),
  cree_le TIMESTAMP NOT NULL DEFAULT NOW(),
  cree_par INT REFERENCES utilisateur(id),
  machine VARCHAR(80),
  copies_vers TEXT,
  statut VARCHAR(10) NOT NULL DEFAULT 'Ok' CHECK (statut IN ('Ok','Echec')),
  detail VARCHAR(300)
);
CREATE TABLE evenement_cluster (
  id SERIAL PRIMARY KEY,
  type VARCHAR(30) NOT NULL,
  machine VARCHAR(80),
  detail TEXT,
  epoch INT,
  cree_le TIMESTAMP NOT NULL DEFAULT NOW()
);
