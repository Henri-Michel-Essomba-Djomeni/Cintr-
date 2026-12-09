-- 006 : journal d'audit, impossible à modifier ou supprimer
CREATE TABLE journal_audit (
  id BIGSERIAL PRIMARY KEY,
  pressing_id INT REFERENCES pressing(id),
  utilisateur_id INT REFERENCES utilisateur(id),
  utilisateur_nom VARCHAR(120),
  role VARCHAR(20),
  action VARCHAR(40) NOT NULL,
  entite VARCHAR(40),
  entite_id VARCHAR(40),
  details TEXT,
  machine VARCHAR(80),
  cree_le TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE INDEX ON journal_audit (pressing_id, cree_le DESC);
CREATE INDEX ON journal_audit (utilisateur_id, cree_le DESC);
CREATE INDEX ON journal_audit (action);
CREATE FUNCTION interdire_modification() RETURNS TRIGGER LANGUAGE plpgsql AS
$$ BEGIN RAISE EXCEPTION 'Cette table est en lecture seule (traçabilité)'; END $$;
CREATE TRIGGER audit_lecture_seule BEFORE UPDATE OR DELETE ON journal_audit
  FOR EACH ROW EXECUTE FUNCTION interdire_modification();
ALTER TABLE journal_audit ENABLE ROW LEVEL SECURITY;
ALTER TABLE journal_audit FORCE ROW LEVEL SECURITY;
CREATE POLICY isolation_pressing ON journal_audit
  USING (pressing_id = app_pressing_id() OR app_est_super())
  WITH CHECK (true);
