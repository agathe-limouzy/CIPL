-- Étape 17 (décision du 03/12/2026 : « Une fenêtre à l'ouverture ») : l'accord de chaque personne aux conditions générales et à la
-- politique de confidentialité, gardé par VERSION des textes, avec sa date.
--
-- À exécuter UNE fois dans Supabase › SQL Editor, en une fois. Relançable sans risque (rien n'est effacé).
-- Rien ne change pour la version en service : l'application n'appelle ces deux fonctions que le jour où les textes sont publiés
-- (Marque.VersionConditions, AdresseConditions et AdresseConfidentialite renseignés dans Assets/Script/General/Marque.cs).
-- Tant que ce script n'est pas passé, l'application ne bloque personne : elle note un avertissement et continue.
--
-- Ce qu'il crée :
--   1. la table acceptations (une ligne par personne et par version ; la première date est gardée) ;
--   2. conditions_acceptees(p_version) : la personne connectée a-t-elle accepté cette version ? → { ok, acceptee } ;
--   3. accepter_conditions(p_version) : enregistre son accord → { ok } ;
--   4. les droits : comptes connectés seulement, jamais « anon ».
--
-- Changer de version dans l'application redemande l'accord à tout le monde à la connexion suivante : rien à faire ici.
-- Supprimer un compte supprime ses lignes (on delete cascade).
--
-- Vérification :
--   select to_regclass('public.acceptations');                                             → acceptations
--   select has_function_privilege('authenticated', 'public.accepter_conditions(text)', 'execute');   → true
--   select has_function_privilege('anon', 'public.accepter_conditions(text)', 'execute');            → false
--   select has_table_privilege('authenticated', 'public.acceptations', 'select');                    → false

-- ── 1. La table ───────────────────────────────────────────────────────────────────────────────────────────────
create table if not exists public.acceptations (
  user_id     uuid        not null references auth.users (id) on delete cascade,
  version     text        not null check (version <> ''),
  acceptee_le timestamptz not null default now(),
  primary key (user_id, version)
);
alter table public.acceptations enable row level security;   -- aucune politique : seules les deux fonctions y touchent
revoke all on public.acceptations from anon, authenticated;

-- ── 2. A-t-elle accepté cette version ? ───────────────────────────────────────────────────────────────────────
create or replace function public.conditions_acceptees(p_version text)
returns json language plpgsql security definer set search_path = public stable as $$
begin
  if auth.uid() is null then raise exception 'non connecté'; end if;
  return json_build_object('ok', true, 'acceptee', exists (
    select 1 from public.acceptations where user_id = auth.uid() and version = trim(coalesce(p_version, ''))));
end $$;

-- ── 3. Elle accepte ───────────────────────────────────────────────────────────────────────────────────────────
create or replace function public.accepter_conditions(p_version text)
returns json language plpgsql security definer set search_path = public as $$
declare v text := trim(coalesce(p_version, ''));
begin
  if auth.uid() is null then raise exception 'non connecté'; end if;
  if v = '' then return json_build_object('ok', false, 'refus', 'version'); end if;
  insert into public.acceptations (user_id, version) values (auth.uid(), v)
    on conflict (user_id, version) do nothing;   -- la première date est la bonne
  return json_build_object('ok', true);
end $$;

-- ── 4. Droits ─────────────────────────────────────────────────────────────────────────────────────────────────
do $$ declare f text; begin
  foreach f in array array['conditions_acceptees(text)', 'accepter_conditions(text)'] loop
    execute format('revoke all on function public.%s from public, anon', f);
    execute format('grant execute on function public.%s to authenticated', f);
  end loop;
end $$;

notify pgrst, 'reload schema';
