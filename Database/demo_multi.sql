-- Données de démonstration pour 5 pressings (CNT existant + BST, MVN, ESS, BYM)
-- Comptes créés : admin.xxx, caissier.xxx, operateur.xxx avec le mot de passe demo123
CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- 1. Les pressings
INSERT INTO pressing (code, nom, adresse, telephone) VALUES
  ('BST', 'Pressing Bastos',      'Bastos, Yaoundé',      '+237 600 100 001'),
  ('MVN', 'Pressing Mvan',        'Mvan, Yaoundé',        '+237 600 100 002'),
  ('ESS', 'Pressing Essos',       'Essos, Yaoundé',       '+237 600 100 003'),
  ('BYM', 'Pressing Biyem-Assi',  'Biyem-Assi, Yaoundé',  '+237 600 100 004')
ON CONFLICT (code) DO NOTHING;

-- 2. Catalogue (services, types, tarifs, paramètres) copié du pressing 1 pour les pressings qui n'en ont pas
DO $$
DECLARE pr RECORD;
BEGIN
  FOR pr IN SELECT p.id FROM pressing p
            WHERE p.id <> 1 AND NOT EXISTS (SELECT 1 FROM service s WHERE s.pressing_id = p.id) LOOP
    INSERT INTO service (pressing_id, nom, description, actif)
      SELECT pr.id, nom, description, actif FROM service WHERE pressing_id = 1;
    INSERT INTO type_vetement (pressing_id, nom)
      SELECT pr.id, nom FROM type_vetement WHERE pressing_id = 1;
    INSERT INTO tarif (pressing_id, service_id, type_vetement_id, prix)
      SELECT pr.id, sn.id, tn.id, t.prix FROM tarif t
      JOIN service so ON so.id = t.service_id
      JOIN type_vetement vo ON vo.id = t.type_vetement_id
      JOIN service sn ON sn.nom = so.nom AND sn.pressing_id = pr.id
      JOIN type_vetement tn ON tn.nom = vo.nom AND tn.pressing_id = pr.id
      WHERE t.pressing_id = 1;
    INSERT INTO parametre (pressing_id, cle, valeur)
      SELECT pr.id, cle, valeur FROM parametre WHERE pressing_id = 1;
    UPDATE parametre SET valeur = (SELECT nom FROM pressing WHERE id = pr.id)
      WHERE pressing_id = pr.id AND cle = 'nom_pressing';
    UPDATE parametre SET valeur = (SELECT adresse FROM pressing WHERE id = pr.id)
      WHERE pressing_id = pr.id AND cle = 'adresse';
    UPDATE parametre SET valeur = (SELECT telephone FROM pressing WHERE id = pr.id)
      WHERE pressing_id = pr.id AND cle = 'telephone';
  END LOOP;
END $$;

-- 3. Comptes (mot de passe demo123, au format bcrypt compatible avec l'application)
INSERT INTO utilisateur (nom, login, mot_de_passe_hash, role, pressing_id)
  SELECT 'Admin ' || p.nom, 'admin.' || lower(p.code), crypt('demo123', gen_salt('bf', 11)), 'Admin', p.id
  FROM pressing p WHERE p.id <> 1
ON CONFLICT (login) DO NOTHING;
INSERT INTO utilisateur (nom, login, mot_de_passe_hash, role, pressing_id)
  SELECT 'Caissier ' || p.nom, 'caissier.' || lower(p.code), crypt('demo123', gen_salt('bf', 11)), 'Caissier', p.id
  FROM pressing p
ON CONFLICT (login) DO NOTHING;
INSERT INTO utilisateur (nom, login, mot_de_passe_hash, role, pressing_id)
  SELECT 'Operateur ' || p.nom, 'operateur.' || lower(p.code), crypt('demo123', gen_salt('bf', 11)), 'Operateur', p.id
  FROM pressing p
ON CONFLICT (login) DO NOTHING;

-- 4. Clients, commandes, lignes, paiements, historique et incident, pressing par pressing
DO $$
DECLARE
  pr RECORD; uid INT; nt INT; cid INT; cmd INT; t RECORD; i INT; k INT;
  dj INT; st TEXT; urg BOOLEAN; tot NUMERIC; depot TIMESTAMP; rt TIMESTAMP;
  prenoms TEXT[] := ARRAY['Amina','Jean-Paul','Sandrine','Paul','Carine','Boris','Marie','Hervé'];
  noms TEXT[] := ARRAY['Nkoulou','Mbarga','Fotso','Etoundi','Tchoumi','Kamga','Ngo Bayiha','Ndongo'];
  statuts TEXT[] := ARRAY['Recu','EnTraitement','Pret','Retire','Retire','EnTraitement','Pret','Recu','Retire','Annule'];
  couleurs TEXT[] := ARRAY['Blanc','Noir','Bleu','Gris','Beige','Rouge'];
  modes TEXT[] := ARRAY['Especes','MobileMoney','Carte'];
BEGIN
  FOR pr IN SELECT id, code FROM pressing WHERE actif ORDER BY id LOOP
    IF EXISTS (SELECT 1 FROM commande WHERE pressing_id = pr.id AND remarque = '[DEMO5]') THEN
      CONTINUE;  -- déjà rempli
    END IF;
    SELECT id INTO uid FROM utilisateur WHERE pressing_id = pr.id AND role = 'Admin' ORDER BY id LIMIT 1;
    SELECT COUNT(*) INTO nt FROM tarif WHERE pressing_id = pr.id;
    IF uid IS NULL OR nt = 0 THEN
      RAISE NOTICE 'Pressing % ignoré : pas d''administrateur ou pas de tarifs', pr.code;
      CONTINUE;
    END IF;

    FOR i IN 1..6 LOOP
      INSERT INTO client (pressing_id, nom, telephone, email, adresse, points_fidelite)
      VALUES (pr.id,
              prenoms[((i + pr.id) % 8) + 1] || ' ' || noms[((i * 3 + pr.id) % 8) + 1],
              '+237 6' || lpad((pr.id * 10 + i)::text, 2, '0') || ' ' || lpad((i * 7)::text, 2, '0') || ' '
                || lpad((pr.id * 3 + i)::text, 2, '0') || ' ' || lpad((i + pr.id)::text, 2, '0'),
              CASE WHEN i % 2 = 1 THEN 'client' || i || '.' || lower(pr.code) || '@example.com' END,
              'Yaoundé', (i * 9 + pr.id * 4) % 70)
      ON CONFLICT (pressing_id, telephone) DO NOTHING;
    END LOOP;

    FOR i IN 1..10 LOOP
      SELECT id INTO cid FROM client WHERE pressing_id = pr.id ORDER BY id OFFSET ((i - 1) % 6) LIMIT 1;
      st := statuts[i];
      dj := CASE WHEN i IN (6, 7) THEN 0 ELSE (i * 2) % 11 END;   -- deux dépôts aujourd'hui
      urg := (i % 5 = 0);
      depot := NOW() - make_interval(days => dj);
      rt := CASE WHEN i = 9 THEN NOW() ELSE depot + INTERVAL '2 days' END;  -- un retrait aujourd'hui

      INSERT INTO commande (numero_ticket, client_id, utilisateur_id, date_depot, date_prevue, date_retrait,
                            statut, urgent, remarque, pressing_id)
      VALUES (pr.code || '-' || to_char(depot, 'YYYYMMDD') || '-' || lpad((9000 + i)::text, 4, '0'),
              cid, uid, depot, depot + INTERVAL '3 days',
              CASE WHEN st = 'Retire' THEN rt END,
              st, urg, '[DEMO5]', pr.id)
      RETURNING id INTO cmd;

      FOR k IN 0..1 LOOP
        SELECT service_id, type_vetement_id, prix INTO t FROM tarif
          WHERE pressing_id = pr.id ORDER BY id OFFSET ((i * 3 + k * 5) % nt) LIMIT 1;
        INSERT INTO ligne_commande (commande_id, type_vetement_id, service_id, quantite, prix_unitaire, couleur)
        VALUES (cmd, t.type_vetement_id, t.service_id, 1 + (i + k) % 3, t.prix, couleurs[((i + k) % 6) + 1]);
      END LOOP;

      SELECT ROUND(SUM(quantite * prix_unitaire) * CASE WHEN urg THEN 1.30 ELSE 1 END) INTO tot
        FROM ligne_commande WHERE commande_id = cmd;
      UPDATE commande SET montant_total = tot WHERE id = cmd;

      IF tot > 0 AND (st = 'Retire' OR (st = 'Pret' AND i % 2 = 1)) THEN
        INSERT INTO paiement (commande_id, montant, mode, date_paiement, utilisateur_id)
        VALUES (cmd, CASE WHEN st = 'Retire' THEN tot ELSE ROUND(tot / 2) END, modes[(i % 3) + 1],
                CASE WHEN st = 'Retire' THEN rt ELSE depot END, uid);
        UPDATE commande SET montant_paye = (SELECT SUM(montant) FROM paiement WHERE commande_id = cmd)
          WHERE id = cmd;
      END IF;

      INSERT INTO historique_statut (commande_id, ancien_statut, nouveau_statut, date_changement, utilisateur_id)
      VALUES (cmd, NULL, 'Recu', depot, uid);
      IF st <> 'Recu' THEN
        INSERT INTO historique_statut (commande_id, ancien_statut, nouveau_statut, date_changement, utilisateur_id)
        VALUES (cmd, 'Recu', st, LEAST(depot + INTERVAL '1 day', NOW()), uid);
      END IF;
    END LOOP;

    SELECT id INTO cmd FROM commande WHERE pressing_id = pr.id AND remarque = '[DEMO5]' ORDER BY id LIMIT 1;
    INSERT INTO incident (commande_id, type, description, resolu)
    VALUES (cmd, 'Dommage', 'Bouton arraché au repassage.', FALSE);
  END LOOP;
END $$;

-- Résumé : une ligne par pressing
SELECT p.code, p.nom,
  (SELECT COUNT(*) FROM client c WHERE c.pressing_id = p.id) AS clients,
  (SELECT COUNT(*) FROM commande c WHERE c.pressing_id = p.id) AS commandes,
  (SELECT COUNT(*) FROM utilisateur u WHERE u.pressing_id = p.id) AS comptes
FROM pressing p ORDER BY p.id;