-- Essais BR9, BR10, BR18 et BR19 (29/11/2026) : la préparation, en une fois.
--
-- À coller dans Supabase › SQL Editor et à exécuter UNE fois (partie 1). Ne touche que des groupes d'essai nommés
-- « … (à supprimer) ». Dans le groupe de « Démo CIPL », le script lit seulement : le titulaire, l'autre membre (le compte
-- d'essai « Odile ») et les réglages à recopier. Aucun compte n'est créé, aucune fonction ni table n'est modifiée.
--
-- Ce qu'il prépare :
--   BR9  : dans le groupe « Essai BR24 (à supprimer) » (remis en essai pour 14 jours), une seconde entreprise
--          « Essai BR9 bis (à supprimer) » ; « Odile » y devient admin avec accès aux deux entreprises ; vous restez admin
--          avec accès à la première seulement. Vous jouez donc « Paul », et Odile « Agathe ».
--   BR10 : un second groupe d'essai « Essai BR10 (à supprimer) », dont Odile est admin et où vous êtes « utilisateur ».
--   BR18 : le compteur Pappers du jour de « Essai BR24 (à supprimer) » à 49 (plafond 50) : une seule lecture payante
--          passera, la suivante sera refusée.
--   BR19 : son compteur de cartes du jour à 499 (plafond 500) : une seule image passera, la suivante sera refusée.
--
-- Après les essais : la partie 2, en bas du fichier.

-- ── 1. Préparation ─────────────────────────────────────────────────────────────────────────────────────────────
do $$
declare gdemo uuid; src uuid; moi uuid; odile uuid; mon_nom text; n int;
        g1 uuid; e1 uuid; e2 uuid; g2 uuid; e3 uuid;
begin
  select count(*) into n from public.entreprises where nom = 'Démo CIPL';
  if n <> 1 then raise exception 'attendu : une seule entreprise « Démo CIPL », trouvé %', n; end if;
  select e.id, e.groupe_id, gr.titulaire into src, gdemo, moi
    from public.entreprises e join public.groupes gr on gr.id = e.groupe_id
   where e.nom = 'Démo CIPL';
  if moi is null then raise exception 'le groupe de « Démo CIPL » n''a pas de titulaire'; end if;
  select count(*) into n from public.membres where groupe_id = gdemo and user_id <> moi;
  if n <> 1 then
    raise exception 'attendu : un seul autre membre (le compte d''essai « Odile ») dans le groupe de « Démo CIPL », trouvé %', n;
  end if;
  select user_id into odile from public.membres where groupe_id = gdemo and user_id <> moi;
  select nom_affiche into mon_nom from public.membres where groupe_id = gdemo and user_id = moi;

  select id into g1 from public.groupes where nom = 'Essai BR24 (à supprimer)';
  if g1 is null then
    raise exception 'le groupe « Essai BR24 (à supprimer) » n''existe pas : lancez d''abord essai_br24_groupe_en_essai.sql';
  end if;
  select id into e1 from public.entreprises where groupe_id = g1 and nom = 'Essai BR24 (à supprimer)';
  if e1 is null then raise exception 'l''entreprise « Essai BR24 (à supprimer) » est introuvable dans son groupe'; end if;
  if exists (select 1 from public.groupes where nom = 'Essai BR10 (à supprimer)')
     or exists (select 1 from public.entreprises where groupe_id = g1 and nom = 'Essai BR9 bis (à supprimer)') then
    raise exception 'déjà préparé : rien n''est refait';
  end if;

  -- Le groupe d'essai, expiré pour BR15, retrouve 14 jours d'essai (sinon rien ne peut y être écrit).
  update public.groupes set fin_essai = current_date + 14 where id = g1 and statut = 'essai';

  -- BR9 : la seconde entreprise, et Odile admin des deux.
  insert into public.entreprises (groupe_id, nom, type, licences_max)
  values (g1, 'Essai BR9 bis (à supprimer)', 'societe', 2) returning id into e2;
  insert into public.reglages (entreprise_id, data, version, maj_par, modele)
  select e2, r.data, 1, 'essai BR9', r.modele from public.reglages r where r.entreprise_id = src;
  insert into public.membres (groupe_id, user_id, role, nom_affiche) values (g1, odile, 'admin', 'Odile (essai BR9)');
  insert into public.acces (entreprise_id, user_id) values (e1, odile), (e2, odile);

  -- BR18 et BR19 : les compteurs du jour de la première entreprise, à une unité du plafond.
  insert into public.pappers_journal (entreprise_id, jour, n) values (e1, current_date, 49)
  on conflict (entreprise_id, jour) do update set n = 49;
  insert into public.cartes_journal (entreprise_id, jour, n) values (e1, current_date, 499)
  on conflict (entreprise_id, jour) do update set n = 499;

  -- BR10 : le second groupe d'essai, où vous n'êtes qu'« utilisateur ».
  insert into public.groupes (nom, titulaire) values ('Essai BR10 (à supprimer)', odile) returning id into g2;
  insert into public.membres (groupe_id, user_id, role, nom_affiche)
  values (g2, odile, 'admin', 'Odile (essai BR10)'), (g2, moi, 'utilisateur', mon_nom);
  insert into public.entreprises (groupe_id, nom, type, licences_max)
  values (g2, 'Essai BR10 (à supprimer)', 'societe', 2) returning id into e3;
  insert into public.acces (entreprise_id, user_id) values (e3, odile), (e3, moi);
  insert into public.reglages (entreprise_id, data, version, maj_par, modele)
  select e3, r.data, 1, 'essai BR10', r.modele from public.reglages r where r.entreprise_id = src;

  raise notice 'Préparation faite (groupes % et %)', g1, g2;
end $$;

-- Contrôle : trois lignes. Attendu :
--   Essai BR24 (à supprimer) | essai | fin dans 14 jours | 2 membres admin | pappers 49 | cartes 499
--   Essai BR9 bis (à supprimer) | même groupe | 1 accès (Odile)
--   Essai BR10 (à supprimer) | essai | 1 admin et 1 utilisateur
select e.nom as entreprise, gr.nom as groupe, gr.statut, gr.fin_essai,
       (select string_agg(coalesce(m.nom_affiche, '?') || ' : ' || m.role, ', ' order by m.role)
          from public.membres m join public.acces a on a.user_id = m.user_id and a.entreprise_id = e.id
         where m.groupe_id = gr.id) as membres_ayant_acces,
       (select n from public.pappers_journal p where p.entreprise_id = e.id and p.jour = current_date) as pappers_du_jour,
       (select n from public.cartes_journal c where c.entreprise_id = e.id and c.jour = current_date) as cartes_du_jour
  from public.entreprises e join public.groupes gr on gr.id = e.groupe_id
 where gr.nom in ('Essai BR24 (à supprimer)', 'Essai BR10 (à supprimer)')
 order by gr.nom, e.nom;

-- ── 2. Après les essais : suppression des deux groupes d'essai (à exécuter seule, en retirant les deux tirets) ───
-- Supprime les deux groupes, leurs entreprises, accès, réglages, bâtiments et compteurs (suppressions en cascade).
-- Sans effet sur « Démo CIPL » ni sur le compte « Odile ». Refusée pour un groupe abonné entre-temps.
-- delete from public.groupes where nom in ('Essai BR24 (à supprimer)', 'Essai BR10 (à supprimer)') and stripe_abonnement is null;
