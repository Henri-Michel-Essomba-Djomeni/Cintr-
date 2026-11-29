-- 001 : plusieurs pressings dans une seule base, isolés par pressing_id et par RLS
CREATE TABLE pressing (
  id SERIAL PRIMARY KEY,
  code VARCHAR(6) NOT NULL UNIQUE CHECK (code ~ '^[A-Z0-9]{2,6}$'),
  nom VARCHAR(120) NOT NULL,
  adresse VARCHAR(200),
  telephone VARCHAR(30),
  actif BOOLEAN NOT NULL DEFAULT TRUE,
  cree_le TIMESTAMP NOT NULL DEFAULT NOW()
);

-- Le pressing existant devient le pressing numéro 1
INSERT INTO pressing (id, code, nom, adresse, telephone)
VALUES (1, 'CNT',
  COALESCE((SELECT valeur FROM parametre WHERE cle = 'nom_pressing'), 'Cintré'),
  (SELECT valeur FROM parametre WHERE cle = 'adresse'),
  (SELECT valeur FROM parametre WHERE cle = 'telephone'));
SELECT setval(pg_get_serial_sequence('pressing', 'id'), 1);

-- Fonctions lues par les valeurs par défaut et par les politiques RLS
CREATE FUNCTION app_pressing_id() RETURNS INT LANGUAGE SQL STABLE AS
$$ SELECT NULLIF(current_setting('app.pressing_id', true), '')::INT $$;
CREATE FUNCTION app_est_super() RETURNS BOOLEAN LANGUAGE SQL STABLE AS
$$ SELECT COALESCE(current_setting('app.super_admin', true), 'off') = 'on' $$;

-- Utilisateurs : nouveau rôle et rattachement à un pressing
ALTER TABLE utilisateur DROP CONSTRAINT IF EXISTS utilisateur_role_check;
ALTER TABLE utilisateur ADD CONSTRAINT utilisateur_role_check
  CHECK (role IN ('SuperAdmin', 'Admin', 'Caissier', 'Operateur'));
ALTER TABLE utilisateur ADD COLUMN pressing_id INT REFERENCES pressing(id);
UPDATE utilisateur SET pressing_id = 1;
ALTER TABLE utilisateur ADD CONSTRAINT utilisateur_pressing_ck CHECK (
  (role = 'SuperAdmin' AND pressing_id IS NULL) OR (role <> 'SuperAdmin' AND pressing_id IS NOT NULL));

-- Tables métier : pressing_id, rempli par défaut avec le pressing de la session
DO $$
DECLARE t TEXT;
BEGIN
  FOREACH t IN ARRAY ARRAY['client', 'service', 'type_vetement', 'tarif', 'commande', 'parametre'] LOOP
    EXECUTE format('ALTER TABLE %I ADD COLUMN pressing_id INT REFERENCES pressing(id)', t);
    EXECUTE format('UPDATE %I SET pressing_id = 1', t);
    EXECUTE format('ALTER TABLE %I ALTER COLUMN pressing_id SET NOT NULL', t);
    EXECUTE format('ALTER TABLE %I ALTER COLUMN pressing_id SET DEFAULT app_pressing_id()', t);
    EXECUTE format('CREATE INDEX ON %I (pressing_id)', t);
  END LOOP;
END $$;

-- Unicités désormais propres à chaque pressing
ALTER TABLE service DROP CONSTRAINT IF EXISTS service_nom_key;
ALTER TABLE service ADD CONSTRAINT service_pressing_nom_uk UNIQUE (pressing_id, nom);
ALTER TABLE type_vetement DROP CONSTRAINT IF EXISTS type_vetement_nom_key;
ALTER TABLE type_vetement ADD CONSTRAINT type_vetement_pressing_nom_uk UNIQUE (pressing_id, nom);
ALTER TABLE client DROP CONSTRAINT IF EXISTS client_telephone_key;
ALTER TABLE client ADD CONSTRAINT client_pressing_tel_uk UNIQUE (pressing_id, telephone);
ALTER TABLE parametre DROP CONSTRAINT IF EXISTS parametre_pkey;
ALTER TABLE parametre ADD PRIMARY KEY (pressing_id, cle);

-- Sécurité par ligne (RLS), forcée même pour le propriétaire des tables
DO $$
DECLARE t TEXT;
BEGIN
  FOREACH t IN ARRAY ARRAY['client', 'service', 'type_vetement', 'tarif', 'commande', 'parametre'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY isolation_pressing ON %I USING (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL)) WITH CHECK (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL))', t);
  END LOOP;
  FOREACH t IN ARRAY ARRAY['ligne_commande', 'paiement', 'incident', 'historique_statut'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY isolation_pressing ON %I USING (EXISTS (SELECT 1 FROM commande c WHERE c.id = commande_id)) WITH CHECK (EXISTS (SELECT 1 FROM commande c WHERE c.id = commande_id))', t);
  END LOOP;
END $$;