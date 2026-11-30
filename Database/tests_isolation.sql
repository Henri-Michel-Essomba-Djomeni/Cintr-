SET ROLE cintre_user;

DO $$
DECLARE
  p2 INT; uid INT; tv INT; sv INT; cl1 INT; cl2 INT; c1 INT; c2 INT; n INT;
BEGIN
  -- Préparation en mode « tous les pressings »
  PERFORM set_config('app.super_admin', 'on', true);
  PERFORM set_config('app.pressing_id', '', true);
  SELECT id INTO uid FROM utilisateur ORDER BY id LIMIT 1;
  SELECT id INTO tv FROM type_vetement ORDER BY id LIMIT 1;
  SELECT id INTO sv FROM service ORDER BY id LIMIT 1;
  INSERT INTO pressing (code, nom) VALUES ('TST', 'Pressing de test') RETURNING id INTO p2;
  INSERT INTO client (pressing_id, nom, telephone) VALUES (1, 'Client test 1', '+237 600 000 001') RETURNING id INTO cl1;
  INSERT INTO client (pressing_id, nom, telephone) VALUES (p2, 'Client test 2', '+237 600 000 002') RETURNING id INTO cl2;
  INSERT INTO commande (numero_ticket, client_id, utilisateur_id, date_prevue, pressing_id)
    VALUES ('TST-ISO-0001', cl1, uid, NOW() + INTERVAL '3 days', 1) RETURNING id INTO c1;
  INSERT INTO commande (numero_ticket, client_id, utilisateur_id, date_prevue, pressing_id)
    VALUES ('TST-ISO-0002', cl2, uid, NOW() + INTERVAL '3 days', p2) RETURNING id INTO c2;
  INSERT INTO ligne_commande (commande_id, type_vetement_id, service_id, quantite, prix_unitaire) VALUES (c1, tv, sv, 1, 500);
  INSERT INTO paiement (commande_id, montant, mode, utilisateur_id) VALUES (c1, 100, 'Especes', uid);

  -- Test 1 : aucun contexte, rien n'est visible
  PERFORM set_config('app.super_admin', 'off', true);
  PERFORM set_config('app.pressing_id', '', true);
  SELECT COUNT(*) INTO n FROM client;
  IF n <> 0 THEN RAISE EXCEPTION 'Test 1 échoué : % clients visibles sans contexte', n; END IF;

  -- Test 2 : pressing 1 voit son client, pas celui du pressing 2
  PERFORM set_config('app.pressing_id', '1', true);
  SELECT COUNT(*) INTO n FROM client WHERE nom = 'Client test 1';
  IF n <> 1 THEN RAISE EXCEPTION 'Test 2 échoué : le pressing 1 ne voit pas son client'; END IF;
  SELECT COUNT(*) INTO n FROM client WHERE nom = 'Client test 2';
  IF n <> 0 THEN RAISE EXCEPTION 'Test 2 échoué : le pressing 1 voit un client du pressing 2'; END IF;

  -- Test 3 : le pressing 2 ne voit pas les clients du pressing 1
  PERFORM set_config('app.pressing_id', p2::text, true);
  SELECT COUNT(*) INTO n FROM client WHERE nom = 'Client test 1';
  IF n <> 0 THEN RAISE EXCEPTION 'Test 3 échoué : le pressing 2 voit un client du pressing 1'; END IF;

  -- Test 4 : le pressing 1 ne peut pas écrire dans le pressing 2
  PERFORM set_config('app.pressing_id', '1', true);
  BEGIN
    INSERT INTO client (pressing_id, nom, telephone) VALUES (p2, 'Intrus', '+237 600 000 009');
    RAISE EXCEPTION 'Test 4 échoué : écriture dans un autre pressing acceptée';
  EXCEPTION WHEN insufficient_privilege THEN
    NULL; -- attendu : refusé par la sécurité par ligne
  END;

  -- Test 5 : SuperAdmin en mode Tous voit les deux
  PERFORM set_config('app.super_admin', 'on', true);
  PERFORM set_config('app.pressing_id', '', true);
  SELECT COUNT(*) INTO n FROM client WHERE nom LIKE 'Client test%';
  IF n <> 2 THEN RAISE EXCEPTION 'Test 5 échoué : le SuperAdmin voit % clients au lieu de 2', n; END IF;

  -- Test 6 : SuperAdmin avec le pressing 2 choisi ne voit que celui-ci
  PERFORM set_config('app.pressing_id', p2::text, true);
  SELECT COUNT(*) INTO n FROM client WHERE nom LIKE 'Client test%';
  IF n <> 1 THEN RAISE EXCEPTION 'Test 6 échoué : % clients visibles au lieu de 1', n; END IF;

  -- Test 7 : lignes et paiements suivent leur commande
  PERFORM set_config('app.super_admin', 'off', true);
  PERFORM set_config('app.pressing_id', p2::text, true);
  SELECT COUNT(*) INTO n FROM ligne_commande WHERE commande_id = c1;
  IF n <> 0 THEN RAISE EXCEPTION 'Test 7 échoué : lignes d''un autre pressing visibles'; END IF;
  SELECT COUNT(*) INTO n FROM paiement WHERE commande_id = c1;
  IF n <> 0 THEN RAISE EXCEPTION 'Test 7 échoué : paiements d''un autre pressing visibles'; END IF;
  PERFORM set_config('app.pressing_id', '1', true);
  SELECT COUNT(*) INTO n FROM ligne_commande WHERE commande_id = c1;
  IF n <> 1 THEN RAISE EXCEPTION 'Test 7 échoué : le pressing 1 ne voit pas sa ligne'; END IF;

  -- Test 8 : sans contexte, on ne peut rien créer
  PERFORM set_config('app.pressing_id', '', true);
  BEGIN
    INSERT INTO client (nom, telephone) VALUES ('Sans pressing', '+237 600 000 008');
    RAISE EXCEPTION 'Test 8 échoué : création acceptée sans pressing';
  EXCEPTION WHEN insufficient_privilege OR not_null_violation THEN
    NULL; -- attendu : pressing_id vide refusé
  END;

  -- Nettoyage (mode Tous)
  PERFORM set_config('app.super_admin', 'on', true);
  PERFORM set_config('app.pressing_id', '', true);
  DELETE FROM paiement WHERE commande_id IN (c1, c2);
  DELETE FROM commande WHERE id IN (c1, c2);
  DELETE FROM client WHERE id IN (cl1, cl2);
  DELETE FROM pressing WHERE id = p2;

  RAISE NOTICE 'Les 8 tests d''isolation passent.';
END $$;

RESET ROLE;