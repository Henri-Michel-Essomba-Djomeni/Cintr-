-- 002 : journal des notifications envoyées aux clients
CREATE TABLE notification (
  id SERIAL PRIMARY KEY,
  pressing_id INT NOT NULL DEFAULT app_pressing_id() REFERENCES pressing(id),
  commande_id INT NOT NULL REFERENCES commande(id) ON DELETE CASCADE,
  evenement VARCHAR(20) NOT NULL CHECK (evenement IN ('Depot', 'Pret', 'Retrait')),
  canal VARCHAR(20) NOT NULL CHECK (canal IN ('WhatsApp', 'Email')),
  statut VARCHAR(20) NOT NULL CHECK (statut IN ('Envoye', 'Echec', 'Ouvert')),
  detail VARCHAR(300),
  date_envoi TIMESTAMP NOT NULL DEFAULT NOW(),
  utilisateur_id INT REFERENCES utilisateur(id)
);
CREATE INDEX ON notification (commande_id);

ALTER TABLE notification ENABLE ROW LEVEL SECURITY;
ALTER TABLE notification FORCE ROW LEVEL SECURITY;
CREATE POLICY isolation_pressing ON notification
  USING (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL))
  WITH CHECK (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL));
