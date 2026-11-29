-- Essai BR24 / BR25 (29/11/2026) : un second groupe, EN ESSAI, pour la personne qui administre « Démo CIPL ».
--
-- À coller dans Supabase › SQL Editor et à exécuter UNE fois (partie 1). Aucun compte n'est créé : le groupe est rattaché
-- à la personne déjà titulaire du groupe de « Démo CIPL ».
--
-- Pourquoi par SQL : l'application refuse à un membre d'un groupe d'en créer un second (inscrire → « deja_membre »),
-- alors que BR24 demande un admin de deux groupes, dont un en essai. Ce script ne change aucune fonction, aucune table,
-- et ne touche pas au groupe de « Démo CIPL » (il y lit seulement le titulaire et les réglages).
--
-- Après les essais : la partie 2, en bas du fichier.

-- ── 1. Création ────────────────────────────────────────────────────────────────────────────────────────────────
do $$
declare u uuid; g uuid; e uuid; src uuid; n int;
        nom_essai constant text := 'Essai BR24 (à supprimer)';
begin
  select count(*) into n from public.entreprises where nom = 'Démo CIPL';
  if n <> 1 then raise exception 'attendu : une seule entreprise « Démo CIPL », trouvé %', n; end if;
  select e2.id, gr.titulaire into src, u
    from public.entreprises e2 join public.groupes gr on gr.id = e2.groupe_id
   where e2.nom = 'Démo CIPL';
  if u is null then raise exception 'le groupe de « Démo CIPL » n''a pas de titulaire'; end if;
  if exists (select 1 from public.groupes where nom = nom_essai) then
    raise exception 'le groupe « % » existe déjà : rien n''est créé', nom_essai;
  end if;

  -- Les valeurs par défaut de la table font l'essai : statut « essai », fin_essai dans 14 jours.
  insert into public.groupes (nom, titulaire) values (nom_essai, u) returning id into g;
  insert into public.membres (groupe_id, user_id, role, nom_affiche)
  select g, u, 'admin',
         (select m.nom_affiche from public.membres m join public.entreprises e3 on e3.groupe_id = m.groupe_id
           where e3.id = src and m.user_id = u);
  -- Une seule entreprise, 2 licences : ce que l'essai comprend (décision du 22/11).
  insert into public.entreprises (groupe_id, nom, type, licences_max) values (g, nom_essai, 'societe', 2) returning id into e;
  insert into public.acces (entreprise_id, user_id) values (e, u);
  -- Les réglages de « Démo CIPL », pour que la première ouverture n'y dépose pas les réglages d'usine.
  insert into public.reglages (entreprise_id, data, version, maj_par, modele)
  select e, r.data, 1, 'essai BR24', r.modele from public.reglages r where r.entreprise_id = src;

  raise notice 'Groupe « % » créé (groupe %, entreprise %)', nom_essai, g, e;
end $$;

-- Contrôle : une ligne, statut « essai », fin d'essai dans 14 jours, 1 entreprise, et VOTRE adresse comme titulaire.
select gr.nom, gr.statut, gr.fin_essai,
       (select count(*) from public.entreprises x where x.groupe_id = gr.id) as entreprises,
       (select email from auth.users where id = gr.titulaire) as titulaire
  from public.groupes gr
 where gr.nom = 'Essai BR24 (à supprimer)';

-- ── 2. Après les essais : suppression du groupe d'essai (à exécuter seule, en retirant les deux tirets) ───────────
-- Supprime le groupe, son entreprise, ses accès et ses réglages (suppressions en cascade). Sans effet sur « Démo CIPL ».
-- Refusée si le groupe a été abonné entre-temps (stripe_abonnement renseigné) : on ne supprime pas un groupe payant.
-- delete from public.groupes where nom = 'Essai BR24 (à supprimer)' and stripe_abonnement is null;
