-- Étape 17 (passage en réel), point 3 : etape17c_supabase.sql et etape17d_supabase.sql sont-ils passés sur ce serveur ?
--
-- LECTURE SEULE : ce script ne modifie rien. À exécuter dans Supabase › SQL Editor, en une fois (« Run »).
-- Résultat : une ligne par contrôle. Attendu : « OK » partout.
--   « À PASSER » sur une ligne 17c → repasser Serveur/etape17c_supabase.sql (relançable sans risque), puis 17d.
--   « À PASSER » sur une ligne 17d → repasser Serveur/etape17d_supabase.sql (toujours APRÈS 17c).
-- Chaque contrôle cherche, dans la définition en service, le texte que le script y a mis (les mêmes repères que les
-- « Vérification » en tête de chaque script). Une fonction absente donne « À PASSER », jamais une erreur.
--
-- Ce que ce script ne voit pas : les fonctions Deno « pappers » et « cartes », à redéployer après 17c (elles appellent
-- prendre_lecture_pappers et prendre_lecture_cartes). Elles se contrôlent dans Supabase › Edge Functions (date du dernier
-- déploiement, postérieure au passage de 17c).

with c(ordre, script, controle, ok) as (values
  (1,  '17c', 'detenteur_autre : fermée aux comptes connectés',
       coalesce(not has_function_privilege('authenticated', to_regprocedure('public.detenteur_autre(uuid, text, text, text)')::oid, 'execute'), false)),
  (2,  '17c', 'documenter : empreinte contrôlée',
       coalesce(pg_get_functiondef(to_regprocedure('public.documenter(uuid, text, bigint, text, text)')) like '%empreinte refusée%', false)),
  (3,  '17c', 'supprimer_document : Logo réservé à l''admin',
       coalesce(pg_get_functiondef(to_regprocedure('public.supprimer_document(uuid, text, text)')) like '%admin seulement%', false)),
  (4,  '17c', 'enregistrer_reglages : version contrôlée d''abord',
       coalesce(pg_get_functiondef(to_regprocedure('public.enregistrer_reglages(uuid, int, jsonb, text, int)')) like '%is distinct from p_version%', false)),
  (5,  '17c', 'changer_acces : refus « membre »',
       coalesce(pg_get_functiondef(to_regprocedure('public.changer_acces(uuid, uuid, uuid[])')) like '%''refus'', ''membre''%', false)),
  (6,  '17c', 'creer_entreprise_import : groupe choisi dans l''ordre',
       coalesce(pg_get_functiondef(to_regprocedure('public.creer_entreprise_import(text)')) like '%order by (m.role%', false)),
  (7,  '17c', 'prendre_lecture_pappers : présente',
       to_regprocedure('public.prendre_lecture_pappers(uuid, int)') is not null),
  (8,  '17c', 'cartes_journal : table présente',
       to_regclass('public.cartes_journal') is not null),
  (9,  '17c', 'prendre_lecture_cartes : présente',
       to_regprocedure('public.prendre_lecture_cartes(uuid, int)') is not null),
  (10, '17c', 'supprimer_fiche : verrou des locataires',
       coalesce(pg_get_functiondef(to_regprocedure('public.supprimer_fiche(uuid, text, text, text)')) like '%lo.batiment_id = p_id%', false)),
  (11, '17c', 'enregistrer_batiment : refus « version » complet',
       coalesce(pg_get_functiondef(to_regprocedure('public.enregistrer_batiment(uuid, text, int, jsonb, text, int)')) like '%''maj_session'',%', false)),
  (12, '17c', 'enregistrer_locataire : refus « version » complet',
       coalesce(pg_get_functiondef(to_regprocedure('public.enregistrer_locataire(uuid, text, text, int, int, jsonb, text, int)')) like '%''maj_session'',%', false)),
  (13, '17c', 'transferer_fiches : verrou de la destination',
       coalesce(pg_get_functiondef(to_regprocedure('public.transferer_fiches(uuid, uuid, jsonb, jsonb, boolean, jsonb, text, jsonb, int, int)')) like '%detenteur_autre(p_vers%', false)),
  (14, '17c', 'enregistrer_fiches : présente (tout ou rien)',
       to_regprocedure('public.enregistrer_fiches(uuid, jsonb, text, int)') is not null),
  (15, '17c', 'enregistrer_fiches : ouverte aux comptes connectés, fermée aux anonymes',
       coalesce(has_function_privilege('authenticated', to_regprocedure('public.enregistrer_fiches(uuid, jsonb, text, int)')::oid, 'execute')
                and not has_function_privilege('anon', to_regprocedure('public.enregistrer_fiches(uuid, jsonb, text, int)')::oid, 'execute'), false)),
  (16, '17d', 'entreprises.licences_max : 2 par défaut',
       coalesce((select column_default from information_schema.columns
                  where table_schema = 'public' and table_name = 'entreprises' and column_name = 'licences_max') = '2', false)),
  (17, '17d', 'ajouter_entreprise : refus pendant l''essai',
       coalesce(pg_get_functiondef(to_regprocedure('public.ajouter_entreprise(uuid, text, text, text, jsonb)')) like '%''refus'', ''essai''%', false)),
  (18, '17d', 'creer_entreprise_import : une seule entreprise en essai',
       coalesce(pg_get_functiondef(to_regprocedure('public.creer_entreprise_import(text)')) like '%une seule entreprise%', false))
)
select script, controle, case when ok then 'OK' else 'À PASSER' end as resultat
  from c
 order by ordre;
