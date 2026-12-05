-- 004 : réglages système et licence (tables globales, sans pressing)
CREATE TABLE parametre_systeme (
  cle VARCHAR(60) PRIMARY KEY,
  valeur TEXT NOT NULL,
  modifie_le TIMESTAMP NOT NULL DEFAULT NOW()
);
INSERT INTO parametre_systeme (cle, valeur) VALUES
  ('installation_id', gen_random_uuid()::TEXT),
  ('premier_lancement', to_char(NOW(), 'YYYY-MM-DD"T"HH24:MI:SS')),
  ('epoch', '0'), ('sauvegarde_auto_minutes', '60'), ('bascule_auto', 'non')
ON CONFLICT (cle) DO NOTHING;
CREATE TABLE licence (
  id SERIAL PRIMARY KEY,
  contenu TEXT NOT NULL,
  signature TEXT NOT NULL,
  plan VARCHAR(20) NOT NULL CHECK (plan IN ('ESSAI_7J','ESSAI_30J','ANNUELLE','PERMANENTE')),
  expire_le TIMESTAMP NOT NULL,
  active BOOLEAN NOT NULL DEFAULT TRUE,
  installee_le TIMESTAMP NOT NULL DEFAULT NOW(),
  installee_par INT REFERENCES utilisateur(id)
);
