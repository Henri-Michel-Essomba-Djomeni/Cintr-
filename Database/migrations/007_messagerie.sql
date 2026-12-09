-- 007 : messagerie interne
CREATE TABLE conversation (
  id SERIAL PRIMARY KEY,
  pressing_id INT DEFAULT app_pressing_id() REFERENCES pressing(id),
  type VARCHAR(10) NOT NULL CHECK (type IN ('Direct','Canal','Systeme')),
  nom VARCHAR(80),
  cree_le TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE TABLE conversation_membre (
  conversation_id INT NOT NULL REFERENCES conversation(id) ON DELETE CASCADE,
  utilisateur_id INT NOT NULL REFERENCES utilisateur(id),
  dernier_lu_id BIGINT NOT NULL DEFAULT 0,
  PRIMARY KEY (conversation_id, utilisateur_id)
);
CREATE TABLE message (
  id BIGSERIAL PRIMARY KEY,
  conversation_id INT NOT NULL REFERENCES conversation(id),
  expediteur_id INT REFERENCES utilisateur(id),   -- vide = message du système
  contenu TEXT NOT NULL CHECK (char_length(contenu) <= 2000),
  type VARCHAR(10) NOT NULL DEFAULT 'Texte' CHECK (type IN ('Texte','Alerte','Ticket','Action')),
  reference_type VARCHAR(20),
  reference_id VARCHAR(40),
  actions TEXT,
  cree_le TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE INDEX ON message (conversation_id, id DESC);
CREATE TABLE presence (
  utilisateur_id INT PRIMARY KEY REFERENCES utilisateur(id),
  machine VARCHAR(80),
  vu_le TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE TRIGGER message_lecture_seule BEFORE UPDATE OR DELETE ON message
  FOR EACH ROW EXECUTE FUNCTION interdire_modification();
CREATE FUNCTION message_notifier() RETURNS TRIGGER LANGUAGE plpgsql AS
$$ BEGIN PERFORM pg_notify('cintre_message', NEW.conversation_id::TEXT || ':' || NEW.id::TEXT);
   RETURN NEW; END $$;
CREATE TRIGGER message_apres_insertion AFTER INSERT ON message
  FOR EACH ROW EXECUTE FUNCTION message_notifier();
ALTER TABLE conversation ENABLE ROW LEVEL SECURITY;
ALTER TABLE conversation FORCE ROW LEVEL SECURITY;
CREATE POLICY isolation_pressing ON conversation
  USING (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL))
  WITH CHECK (pressing_id = app_pressing_id() OR (app_est_super() AND app_pressing_id() IS NULL));
DO $$
DECLARE t TEXT;
BEGIN
  FOREACH t IN ARRAY ARRAY['conversation_membre', 'message'] LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY isolation_pressing ON %I
      USING (EXISTS (SELECT 1 FROM conversation c WHERE c.id = conversation_id))
      WITH CHECK (EXISTS (SELECT 1 FROM conversation c WHERE c.id = conversation_id))', t);
  END LOOP;
END $$;
