-- 009 : employés, badge, pointage, notation, primes
CREATE SEQUENCE matricule_seq;
CREATE TABLE employe_profil (
  utilisateur_id INT PRIMARY KEY REFERENCES utilisateur(id),
  matricule VARCHAR(20) NOT NULL UNIQUE
    DEFAULT ('E-' || lpad(nextval('matricule_seq')::TEXT, 4, '0')),
  jeton_badge VARCHAR(64) NOT NULL UNIQUE,
  photo BYTEA,
  poste VARCHAR(60),
  date_embauche DATE,
  badge_genere_le TIMESTAMP
);
CREATE TABLE pointage (
  id BIGSERIAL PRIMARY KEY,
  pressing_id INT NOT NULL DEFAULT app_pressing_id() REFERENCES pressing(id),
  utilisateur_id INT NOT NULL REFERENCES utilisateur(id),
  arrivee TIMESTAMP NOT NULL DEFAULT NOW(),
  depart TIMESTAMP,
  mode VARCHAR(10) NOT NULL DEFAULT 'Manuel' CHECK (mode IN ('Badge','Manuel')),
  corrige_par INT REFERENCES utilisateur(id),
  CHECK (depart IS NULL OR depart > arrivee)
);
CREATE INDEX ON pointage (utilisateur_id, arrivee DESC);
CREATE TABLE evaluation_point (
  id SERIAL PRIMARY KEY,
  pressing_id INT NOT NULL DEFAULT app_pressing_id() REFERENCES pressing(id),
  utilisateur_id INT NOT NULL REFERENCES utilisateur(id),
  periode DATE NOT NULL,          -- premier jour du mois
  points INT NOT NULL CHECK (points BETWEEN -10 AND 10),
  motif VARCHAR(300) NOT NULL CHECK (char_length(motif) >= 10),
  auteur_id INT NOT NULL REFERENCES utilisateur(id),
  cree_le TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE TABLE prime (
  id SERIAL PRIMARY KEY,
  pressing_id INT NOT NULL DEFAULT app_pressing_id() REFERENCES pressing(id),
  utilisateur_id INT NOT NULL REFERENCES utilisateur(id),
  periode DATE NOT NULL,
  score INT NOT NULL,
  montant NUMERIC(10,0) NOT NULL,
  statut VARCHAR(10) NOT NULL DEFAULT 'Proposee' CHECK (statut IN ('Proposee','Validee','Refusee')),
  decidee_par INT REFERENCES utilisateur(id),
  decidee_le TIMESTAMP,
  commentaire VARCHAR(300),
  UNIQUE (utilisateur_id, periode)
);
DO $$
DECLARE t TEXT;
BEGIN
  FOREACH t IN ARRAY ARRAY['pointage', 'evaluation_point', 'prime'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY isolation_pressing ON %I
      USING (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL))
      WITH CHECK (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL))', t);
  END LOOP;
END $$;
