-- Ménage après les essais BR du 29/11/2026 (BR4, BR9, BR10, BR15, BR18, BR19, BR23, BR24, BR25).
--
-- Trois blocs, à exécuter L'UN APRÈS L'AUTRE dans Supabase › SQL Editor : sélectionnez un bloc à la souris, puis « Run »
-- (l'éditeur n'exécute alors que la sélection). Ne lancez pas tout le fichier d'un coup : si un bloc échouait, les
-- autres seraient annulés avec lui.
--
-- Ne touche ni à « Démo CIPL », ni à son groupe, ni au compte d'essai « Odile » (il perd seulement ses accès aux
-- entreprises d'essai, supprimées avec elles).
--
-- À savoir : le groupe « Essai BR24 (à supprimer) » porte un abonnement Stripe de TEST, déjà résilié (il s'éteint tout
-- seul le 14/12/2026). Vous pouvez l'annuler tout de suite dans Stripe (mode test › Clients › ce client › Abonnement ›
-- Annuler immédiatement), avant ou après ce script : cela ne change rien pour CIPL une fois le groupe supprimé.

-- ── Bloc 1 : ce qui va être supprimé (lecture seule) ───────────────────────────────────────────────────────────
-- Attendu : trois lignes (deux entreprises dans « Essai BR24 (à supprimer) », une dans « Essai BR10 (à supprimer) »).
select gr.nom as groupe, gr.statut, gr.fin_essai, gr.resilie, gr.stripe_client, gr.stripe_abonnement,
       e.nom as entreprise,
       (select count(*) from public.batiments b where b.entreprise_id = e.id) as batiments,
       (select count(*) from public.acces a where a.entreprise_id = e.id) as acces
  from public.groupes gr left join public.entreprises e on e.groupe_id = gr.id
 where gr.nom in ('Essai BR24 (à supprimer)', 'Essai BR10 (à supprimer)')
 order by gr.nom, e.nom;

-- ── Bloc 2 : suppression des deux groupes d'essai ──────────────────────────────────────────────────────────────
-- Leurs entreprises, accès, membres, réglages, bâtiments, locataires, documents, invitations et compteurs du jour
-- partent avec eux (suppressions en cascade). Le groupe abonné est supprimé aussi : son abonnement est un abonnement
-- de test, d'où l'absence de la garde « stripe_abonnement is null » des scripts précédents.
do $$
declare n int;
begin
  select count(*) into n from public.groupes where nom in ('Essai BR24 (à supprimer)', 'Essai BR10 (à supprimer)');
  if n = 0 then raise exception 'aucun groupe d''essai à supprimer (déjà fait ?)'; end if;
  if n > 2 then raise exception 'attendu : deux groupes d''essai au plus, trouvé % : rien n''est supprimé', n; end if;
  -- Garde : jamais le groupe de « Démo CIPL ».
  if exists (select 1 from public.entreprises e join public.groupes gr on gr.id = e.groupe_id
              where e.nom = 'Démo CIPL' and gr.nom in ('Essai BR24 (à supprimer)', 'Essai BR10 (à supprimer)')) then
    raise exception '« Démo CIPL » est dans un de ces groupes : rien n''est supprimé';
  end if;
  delete from public.groupes where nom in ('Essai BR24 (à supprimer)', 'Essai BR10 (à supprimer)');
  raise notice '% groupe(s) d''essai supprimé(s)', n;
end $$;

-- ── Bloc 3 : les deux comptes de test créés pour BR23 (à exécuter après le bloc 2) ─────────────────────────────
-- Les comptes dont l'adresse finit par « +faux23@gmail.com » ou « +br23@gmail.com ». Refusé s'il y en a plus de deux,
-- ou si l'un d'eux est encore membre d'un groupe (le bloc 2 n'a alors pas été exécuté).
-- Si Supabase refuse ce bloc, supprimez-les à la main : Authentication › Users › « … » › Delete user.
do $$
declare n int;
begin
  select count(*) into n from auth.users u
   where u.email like '%+faux23@gmail.com' or u.email like '%+br23@gmail.com';
  if n = 0 then raise exception 'aucun compte de test à supprimer (déjà fait ?)'; end if;
  if n > 2 then raise exception 'attendu : deux comptes de test au plus, trouvé % : rien n''est supprimé', n; end if;
  if exists (select 1 from auth.users u
              where (u.email like '%+faux23@gmail.com' or u.email like '%+br23@gmail.com')
                and (exists (select 1 from public.membres m where m.user_id = u.id)
                     or exists (select 1 from public.groupes gr where gr.titulaire = u.id))) then
    raise exception 'un compte de test est encore membre ou titulaire d''un groupe : exécutez d''abord le bloc 2';
  end if;
  delete from auth.users u
   where u.email like '%+faux23@gmail.com' or u.email like '%+br23@gmail.com';
  raise notice '% compte(s) de test supprimé(s)', n;
end $$;

-- Contrôle final (lecture seule) : zéro ligne attendue.
select 'groupe' as quoi, nom from public.groupes where nom in ('Essai BR24 (à supprimer)', 'Essai BR10 (à supprimer)')
union all
select 'compte', email from auth.users where email like '%+faux23@gmail.com' or email like '%+br23@gmail.com';
