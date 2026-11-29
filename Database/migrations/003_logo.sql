-- 003 : un logo par pressing
CREATE TABLE logo (
  pressing_id INT PRIMARY KEY DEFAULT app_pressing_id() REFERENCES pressing(id),
  image BYTEA NOT NULL,
  modifie_le TIMESTAMP NOT NULL DEFAULT NOW()
);
ALTER TABLE logo ENABLE ROW LEVEL SECURITY;
ALTER TABLE logo FORCE ROW LEVEL SECURITY;
CREATE POLICY isolation_pressing ON logo
  USING (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL))
  WITH CHECK (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL));