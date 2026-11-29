-- Essai BR15 (29/11/2026) : fait expirer l'essai du groupe « Essai BR24 (à supprimer) », créé par
-- essai_br24_groupe_en_essai.sql, pour rejouer BR15 sur un groupe RÉELLEMENT expiré (bandeau « Abonnement expiré »).
--
-- À coller dans Supabase › SQL Editor et à exécuter une fois. Ne touche que ce groupe d'essai : sa fin d'essai passe à
-- hier. Sans effet s'il a été abonné entre-temps (statut autre que « essai », ou abonnement Stripe renseigné).

update public.groupes
   set fin_essai = current_date - 1
 where nom = 'Essai BR24 (à supprimer)' and statut = 'essai' and stripe_abonnement is null;

-- Contrôle : une ligne, fin_essai = hier, ecriture_permise = false.
select nom, statut, fin_essai, public.ecriture_permise(id) as ecriture_permise
  from public.groupes
 where nom = 'Essai BR24 (à supprimer)';

-- Pour rendre 14 jours d'essai à ce groupe (seulement si vous voulez rejouer BR24 ou BR25), retirez les deux tirets :
-- update public.groupes set fin_essai = current_date + 14 where nom = 'Essai BR24 (à supprimer)' and statut = 'essai';
