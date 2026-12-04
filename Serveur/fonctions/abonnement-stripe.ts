// ════════════════════════════════════════════════════════════════════════════
// CIPL — étape 9c2 : fonction serveur « abonnement-stripe » (Supabase › Edge Functions).
// Appelée par CIPL avec le jeton de l'admin connecté : « Verify JWT » reste ACTIVÉ.
// Actions :
//   choisir  → page de paiement Stripe (carte ou SEPA), premier prélèvement à la fin de l'essai ;
//   portail  → « Paiement et factures » (portail client Stripe : moyen de paiement, factures, résiliation) ;
//   ajuster  → nombre de licences, et d'entreprises après « Ajouter une entreprise », au prorata ;
//   resilier / reprendre → résiliation à l'échéance, et retour en arrière jusque-là.
// Secret à ranger dans Supabase › Edge Functions › Secrets : STRIPE_SECRET_KEY (sk_test_… en test).
// La clé ne quitte jamais le serveur : CIPL ne voit ni elle, ni aucun numéro de carte.
// ════════════════════════════════════════════════════════════════════════════
import Stripe from "npm:stripe@17";
import { createClient } from "npm:@supabase/supabase-js@2";

const stripe = new Stripe(Deno.env.get("STRIPE_SECRET_KEY")!, { httpClient: Stripe.createFetchHttpClient() });
const URL_PROJET = Deno.env.get("SUPABASE_URL")!;
const service = createClient(URL_PROJET, Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!);
const RETOUR = `${URL_PROJET}/functions/v1/stripe-webhook?retour=`;

// Prix HT par mois, en centimes (décisions du 19/10 et du 22/10) ; l'annuel vaut 10 mois.
// Mêmes valeurs que RegleAbonnement côté CIPL. TVA 20 % en plus.
// ponytail: un prix est créé dans Stripe à sa première utilisation ; pour le changer, archiver
// l'ancien dans Stripe (il disparaît des recherches) : le nouveau est créé au prochain paiement.
const PRIX: Record<string, number> = { entreprise: 4000, entreprise_suivante: 2800, licence: 1500 };
const NOMS: Record<string, string> = {
  entreprise: "Cilapp — entreprise",
  entreprise_suivante: "Cilapp — entreprise supplémentaire (-30 %)",
  licence: "Cilapp — licence utilisateur",
};

const json = (corps: unknown, status = 200) =>
  new Response(JSON.stringify(corps), { status, headers: { "Content-Type": "application/json" } });

/** Le prix Stripe d'une ligne, retrouvé par sa clé (cipl_<ligne>_<formule>), sinon créé. */
async function prix(ligne: string, formule: string): Promise<string> {
  const cle = `cipl_${ligne}_${formule}`;
  const trouves = await stripe.prices.list({ lookup_keys: [cle], active: true, limit: 1 });
  if (trouves.data.length) return trouves.data[0].id;
  const p = await stripe.prices.create({
    currency: "eur",
    unit_amount: PRIX[ligne] * (formule === "annuel" ? 10 : 1),
    recurring: { interval: formule === "annuel" ? "year" : "month" },
    lookup_key: cle,
    product_data: { name: NOMS[ligne] },
  });
  return p.id;
}

/** La TVA française de 20 %, ajoutée au prix HT (créée à la première utilisation). */
async function tva(): Promise<string> {
  const taux = await stripe.taxRates.list({ active: true, limit: 100 });
  const t = taux.data.find((x) => x.display_name === "TVA" && x.percentage === 20 && !x.inclusive);
  if (t) return t.id;
  const cree = await stripe.taxRates.create({
    display_name: "TVA", description: "TVA France 20 %", percentage: 20, inclusive: false, country: "FR", jurisdiction: "FR",
  });
  return cree.id;
}

Deno.serve(async (req) => {
  try {
    // `cible` : l'entreprise dont on change les licences (ajuster) ; `repartition` : les licences
    // de chaque entreprise au choix de l'abonnement (licences par entreprise, décision du 23/10).
    const { action, entreprise, formule, licences, cible, repartition } = await req.json();
    const jeton = req.headers.get("Authorization") ?? "";

    // Seul un admin de l'entreprise passe : la même règle que dans CIPL (groupe_admin).
    const utilisateur = createClient(URL_PROJET, Deno.env.get("SUPABASE_ANON_KEY")!, { global: { headers: { Authorization: jeton } } });
    // Revue 16c (D3-11) : l'admin qui ouvre le portail (ou ajuste) devient le contact Stripe (reçus, cartes qui expirent) :
    // avant, l'adresse du premier souscripteur restait pour toujours, même retiré du groupe.
    const contact = async (client: string) => {
      const { data: moi } = await utilisateur.auth.getUser(jeton.replace(/^Bearer\s+/i, ""));
      if (moi?.user?.email) await stripe.customers.update(client, { email: moi.user.email }).catch((e) => console.error("customers.update", e));
    };
    const { data: g, error: refus } = await utilisateur.rpc("groupe_admin", { p_entreprise: entreprise });
    if (refus || !g) return json({ erreur: "Réservé à l'administrateur." }, 403);

    const { data: groupe, error: e1 } = await service.from("groupes").select("*").eq("id", g).single();
    if (e1) throw e1;
    const { data: ents, error: e2 } = await service.from("entreprises").select("id, nom, licences_max").eq("groupe_id", g).order("cree_le");
    if (e2) throw e2;
    const n = Math.max(1, ents?.length ?? 1);
    const utilisees = async (id: string): Promise<number> =>
      (await service.rpc("licences_utilisees_entreprise", { p_entreprise: id })).data ?? 0;

    if (action === "choisir") {
      if (groupe.stripe_abonnement) return json({ erreur: "Un abonnement est déjà en cours : voyez « Paiement et factures »." });
      // Revue 16c (D1-05) : `stripe_abonnement` n'est posé qu'à l'arrivée du webhook. S'il tarde ou a échoué, ou si une
      // page de paiement est encore ouverte dans un navigateur, un second paiement créait un second abonnement, prélevé
      // sans être visible dans CIPL. Un abonnement vivant chez Stripe est repris ici ; les pages ouvertes sont fermées.
      if (groupe.stripe_client) {
        const vivant = (await stripe.subscriptions.list({ customer: groupe.stripe_client, status: "all", limit: 20 })).data
          .find((s) => s.status !== "canceled" && s.status !== "incomplete_expired");
        if (vivant) {
          const st = vivant.status === "active" || vivant.status === "trialing" ? { statut: "actif" } : {};
          await service.from("groupes").update({ stripe_abonnement: vivant.id, ...st }).eq("id", g);
          return json({ erreur: "Un abonnement est déjà en cours : voyez « Paiement et factures »." });
        }
        for (const s of (await stripe.checkout.sessions.list({ customer: groupe.stripe_client, status: "open", limit: 20 })).data)
          await stripe.checkout.sessions.expire(s.id);
      }
      const f = formule === "annuel" ? "annuel" : "mensuel";

      // Licences de chaque entreprise : au moins celles qu'elle utilise. Elles ne s'appliquent
      // qu'au paiement (stripe-webhook, à la création de l'abonnement) : un paiement abandonné ne
      // change rien.
      const choix = new Map<string, number>((repartition ?? []).map((r: { entreprise: string; licences: number }) => [r.entreprise, r.licences]));
      // Revue 17 (D3-14) : une métadonnée Stripe « l_<entreprise> » par entreprise, lue par stripe-webhook (repartir) : une seule
      // valeur « licences » tenait 500 caractères, soit 12 entreprises ; au-delà, la page de paiement refusait de s'ouvrir.
      const parEntreprise: Record<string, number> = {};
      for (const e of ents ?? []) {
        const l = Number(choix.get(e.id) ?? e.licences_max), u = await utilisees(e.id);
        // Revue 17 (D1-12) : un nombre entier, comme dans « ajuster » (2,5 passait, et Stripe refusait la page).
        if (!Number.isInteger(l) || l < 1) return json({ erreur: "Nombre de licences invalide." });
        if (!(l >= Math.max(1, u))) return json({ erreur: `${e.nom} : ${u} licences sont utilisées, il en faut au moins autant.` });
        parEntreprise["l_" + e.id] = l;
      }
      const total = Object.values(parEntreprise).reduce((a, b) => a + b, 0);

      let client = groupe.stripe_client;
      if (client) await contact(client);   // D3-11 (BH9) : client Stripe déjà créé par un autre admin : celui qui souscrit devient le contact
      if (!client) {
        const { data: moi } = await utilisateur.auth.getUser(jeton.replace(/^Bearer\s+/i, ""));
        // Étape 14 : les reçus, paiements refusés et cartes qui expirent sont envoyés par Stripe, en français.
        client = (await stripe.customers.create({ email: moi.user?.email, name: groupe.nom, preferred_locales: ["fr"], metadata: { groupe_id: g } })).id;
        const { error } = await service.from("groupes").update({ stripe_client: client }).eq("id", g);
        if (error) throw error;
      }

      const lignes = [{ price: await prix("entreprise", f), quantity: 1 }];
      if (n > 1) lignes.push({ price: await prix("entreprise_suivante", f), quantity: n - 1 });
      lignes.push({ price: await prix("licence", f), quantity: total });

      // Premier prélèvement le lendemain de la fin de l'essai (décision du 22/10). Stripe exige au
      // moins 48 h d'avance : plus près de la fin, le paiement part tout de suite.
      const lendemain = Date.parse(`${groupe.fin_essai}T00:00:00Z`) / 1000 + 86400;
      const essai = groupe.statut === "essai" && lendemain > Date.now() / 1000 + 48 * 3600;

      const session = await stripe.checkout.sessions.create({
        mode: "subscription",
        customer: client,
        client_reference_id: g,
        locale: "fr",
        payment_method_types: ["card", "sepa_debit"],
        payment_method_collection: "always",
        // Revue 17 (D3-06, décision du 04/11) : l'adresse de facturation, mention obligatoire de chaque facture d'abonnement,
        // enregistrée sur le client Stripe avec le nom (donc sur toutes ses factures), et le n° de TVA intracommunautaire, facultatif.
        billing_address_collection: "required",
        customer_update: { address: "auto", name: "auto" },
        tax_id_collection: { enabled: true },
        line_items: lignes,
        subscription_data: {
          // ponytail: 50 clés de métadonnées par objet Stripe, soit 49 entreprises ; au-delà, garder la répartition sur le serveur.
          metadata: { groupe_id: g, ...parEntreprise },
          default_tax_rates: [await tva()],
          ...(essai ? { trial_end: lendemain } : {}),
        },
        success_url: RETOUR + "paye",
        cancel_url: RETOUR + "annule",
      });
      return json({ url: session.url });
    }

    if (action === "portail") {
      if (!groupe.stripe_client) return json({ erreur: "Aucun abonnement : choisissez-en un d'abord." });
      await contact(groupe.stripe_client);   // D3-11
      const s = await stripe.billingPortal.sessions.create({ customer: groupe.stripe_client, return_url: RETOUR + "portail", locale: "fr" });
      return json({ url: s.url });
    }

    if (action === "ajuster") {
      if (!groupe.stripe_abonnement) return json({ erreur: "Aucun abonnement en cours." });
      // Revue 17 (D3-18, relecture) : un abonnement impayé reste connu ; un « + » y ferait une facture de plus (always_invoice).
      if (groupe.statut === "expire") return json({ erreur: "Abonnement impayé : réglez la facture dans « Paiement et factures »." });
      if (groupe.stripe_client) await contact(groupe.stripe_client);   // D3-11
      const sub = await stripe.subscriptions.retrieve(groupe.stripe_abonnement);
      const f = sub.items.data[0]?.price.recurring?.interval === "year" ? "annuel" : "mensuel";
      const ligne = (nom: string) => sub.items.data.find((i) => i.price.lookup_key === `cipl_${nom}_${f}`);
      // Revue 17 (D3-13, décision du 09/11) : le prorata est facturé (et prélevé) tout de suite, un retrait fait un avoir au solde
      // du client. Avant, il attendait la facture suivante : un an sur l'annuel, jamais si le client résiliait à l'échéance.
      const prorata = { proration_behavior: "always_invoice" as const };

      // Licences de l'entreprise `cible` (0 : inchangées) ; jamais moins que celles qu'elle
      // utilise. La ligne « licence » de Stripe suit le total des entreprises.
      if (licences && cible) {
        // Revue 16c (D1-08) : un nombre entier, et Stripe d'abord : la base n'est écrite qu'une fois la facture à jour
        // (avant, un échec de Stripe laissait des licences acceptées par CIPL mais jamais facturées).
        if (!Number.isInteger(licences) || licences < 1) return json({ erreur: "Nombre de licences invalide." });
        const e = (ents ?? []).find((x) => x.id === cible);
        if (!e) return json({ erreur: "Cette entreprise n'est pas dans le groupe." });
        const u = await utilisees(cible);
        if (licences < Math.max(1, u)) return json({ erreur: `${e.nom} : ${u} licences sont utilisées, retirez quelqu'un avant de baisser le nombre de licences.` });
        e.licences_max = licences;
      }
      const total = (ents ?? []).reduce((a, x) => a + x.licences_max, 0);
      const l = ligne("licence");
      if (!l) throw new Error("Ligne « licence » absente de l'abonnement.");
      // Revue 17 (D3-13, relecture) : les deux lignes (licences, entreprises supplémentaires) changent en UN appel : une seule
      // facture de prorata (« Ajouter une entreprise » change la licence de l'admin et l'entreprise supplémentaire). Stripe
      // d'abord : la base n'est écrite qu'une fois la facture à jour (revue 16c, D1-08).
      const items: Stripe.SubscriptionUpdateParams.Item[] = [];
      if (l.quantity !== total) items.push({ id: l.id, quantity: total });
      // Entreprises : la ligne « supplémentaire » suit le nombre d'entreprises du groupe.
      const suivantes = n - 1, s = ligne("entreprise_suivante");
      if (s && suivantes > 0 && s.quantity !== suivantes) items.push({ id: s.id, quantity: suivantes });
      else if (s && suivantes <= 0) items.push({ id: s.id, deleted: true });
      else if (!s && suivantes > 0) items.push({ price: await prix("entreprise_suivante", f), quantity: suivantes });
      if (items.length) await stripe.subscriptions.update(sub.id, { items, ...prorata });
      if (licences && cible) {
        const { error } = await service.from("entreprises").update({ licences_max: licences }).eq("id", cible);
        if (error) throw error;
      }
      return json({ ok: true });
    }

    // Résilier depuis CIPL (retour du 22/10) : effectif à l'échéance (décision du 11/10), et
    // réversible jusque-là (« Reprendre l'abonnement »).
    if (action === "resilier" || action === "reprendre") {
      if (!groupe.stripe_abonnement) return json({ erreur: "Aucun abonnement en cours." });
      const sub = await stripe.subscriptions.update(groupe.stripe_abonnement, { cancel_at_period_end: action === "resilier" });
      const { error } = await service.from("groupes").update({ resilie: sub.cancel_at_period_end }).eq("id", g);
      if (error) throw error;
      return json({ ok: true });
    }

    return json({ erreur: "Action inconnue." }, 400);
  } catch (e) {
    console.error(e);
    return json({ erreur: (e as Error)?.message ?? String(e) }, 500);
  }
});
