// ════════════════════════════════════════════════════════════════════════════
// CIPL — étape 18a : fonction serveur « facture-electronique » (Supabase › Edge Functions).
// Appelée par CIPL avec le jeton de la personne connectée : « Verify JWT » reste ACTIVÉ.
// Chaque SCI soumise à TVA émet ses factures par une plateforme agréée : Super PDP (décisions des
// 26 et 29/10). Le gérant relie la SCI une fois, dans la fenêtre de Super PDP (vérification de son
// identité) ; l'autorisation reste ici (table plateformes), et c'est ici qu'elle est renouvelée :
// Super PDP change le jeton de renouvellement à chaque usage. CIPL paie Super PDP pour tous.
// Actions :
//   etat    → la SCI est-elle reliée, et où en est la vérification du gérant ;
//   activer → (admin) l'adresse de la fenêtre de Super PDP, pré-remplie (e-mail, SIREN) ;
//   delier  → (admin) oublie l'autorisation ;
//   envoyer → (18b) un loyer : notre PDF + la facture au modèle EN 16931 → Factur-X (UBL si le destinataire
//             ne l'accepte pas) → envoi ; rend son id ;
//   encaisser → (18b) le statut « Encaissée » (fr:212) d'une facture envoyée.
// Le retour de la fenêtre arrive dans la fonction « facture-electronique-retour ».
// Secrets : SUPERPDP_CLIENT_ID, SUPERPDP_CLIENT_SECRET ; SUPERPDP_BAC_A_SABLE = 1 pour les essais.
// ════════════════════════════════════════════════════════════════════════════
import { createClient } from "npm:@supabase/supabase-js@2";

const URL_PROJET = Deno.env.get("SUPABASE_URL")!;
const service = createClient(URL_PROJET, Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!);
const ID = Deno.env.get("SUPERPDP_CLIENT_ID") ?? "";
const SECRET = Deno.env.get("SUPERPDP_CLIENT_SECRET") ?? "";
const BAC_A_SABLE = (Deno.env.get("SUPERPDP_BAC_A_SABLE") ?? "") === "1";
const API = "https://api.superpdp.tech";
const RETOUR = `${URL_PROJET}/functions/v1/facture-electronique-retour`;

const json = (corps: unknown, status = 200) =>
  new Response(JSON.stringify(corps), { status, headers: { "Content-Type": "application/json" } });

const b64url = (o: Uint8Array) => btoa(String.fromCharCode(...o)).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");

/** Un refus de Super PDP. « refusee » : la facture elle-même (4xx), à corriger, pas à renvoyer telle quelle ;
 *  « indisponible » : la plateforme (panne, gérant pas encore vérifié), CIPL réessaiera au prochain lancement.
 *  Toujours répondu en 200 à CIPL : 502 à 504 le feraient passer hors ligne. */
async function refus(r: Response | null) {
  if (!r) return json({ ok: false, refus: "indisponible", erreur: "Super PDP injoignable" });
  // Le détail de Super PDP, sans ses simples avertissements (« still status warning ») qui masquaient la vraie règle.
  let texte = await r.text().catch(() => "");
  try {
    const m = JSON.parse(texte)?.message;
    if (typeof m === "string") texte = m.split("\n").filter((l) => !l.includes("still status warning")).join("\n") || m;
  } catch { /* texte brut */ }
  texte = texte.slice(0, 1000);
  const motif = r.status === 401 ? "jeton" : r.status >= 500 || r.status === 429 || r.status === 403 ? "indisponible" : "refusee";
  return json({ ok: false, refus: motif, erreur: `HTTP ${r.status} ${texte}` });
}

// deno-lint-ignore no-explicit-any
type Ligne = Record<string, any>;

// Ventilation TTC par taux de TVA d'une facture transmise (GET en16931 : `vat_break_down`), pour « Encaissée ».
// Tests du 24/11 (BS14) : une réponse non OK est RENDUE telle quelle (null sans réseau) et classée par `refus` : une facture
// introuvable chez Super PDP (404) est un refus nommé, la tournée de CIPL continue (D5-04). Avant, tout échec de cette lecture
// valait « indisponible » : CIPL y voyait une panne et arrêtait la tournée de tous les locataires suivants, à chaque lancement.
async function ventilation(auth: Record<string, string>, id: string) {
  const r = await fetch(`${API}/v1.beta/invoices/${encodeURIComponent(id)}?format=en16931`, { headers: auth }).catch(() => null);
  if (!r?.ok) return r ?? null;
  const f: Ligne | null = await r.json().catch(() => null);
  // La réponse est l'enveloppe de la facture (id, direction, events…) : le modèle EN 16931 est dans `en_invoice`.
  const vb = (f?.en_invoice ?? f)?.vat_break_down;
  if (!Array.isArray(vb) || !vb.length) return [];
  return vb.map((b: Ligne) => ({
    taux: String(b.vat_category_rate ?? "0"),
    ttc: Number(b.vat_category_taxable_amount ?? 0) + Number(b.vat_category_tax_amount ?? 0),
  }));
}

/** Un jeton d'accès valable : celui gardé, ou un nouveau (et le nouveau jeton de renouvellement est gardé). */
async function jeton(lien: Ligne): Promise<{ jeton?: string; refus?: string; erreur?: string }> {
  // Marge de 5 min (revue 16c, D1-07) : moins de renouvellements, donc moins d'occasions d'en faire deux à la fois.
  if (lien.access_token && new Date(lien.expire_le).getTime() - Date.now() > 300_000) return { jeton: lien.access_token };
  const r = await fetch(`${API}/oauth2/token`, {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ grant_type: "refresh_token", refresh_token: lien.refresh_token, client_id: ID, client_secret: SECRET }),
  });
  const d = await r.json().catch(() => ({}));
  if (!r.ok || !d.access_token) {
    // Revue 16c (D1-07) : deux postes qui renouvellent le même jeton au même instant (deux ouvertures de CIPL le matin) :
    // Super PDP refuse le second (« invalid_grant »), alors que le premier vient d'enregistrer un jeton valable. La ligne
    // est relue avant de conclure que l'autorisation a été retirée. Le dernier renouvellement réussi reste celui enregistré
    // (jeton de renouvellement à usage unique : c'est le plus récent qui vaut).
    const { data: relu } = await service.from("plateformes").select("access_token, refresh_token, expire_le")
      .eq("entreprise_id", lien.entreprise_id).maybeSingle();
    if (relu?.access_token && relu.refresh_token !== lien.refresh_token && new Date(relu.expire_le).getTime() > Date.now())
      return { jeton: relu.access_token };
    return { refus: d.error === "invalid_grant" ? "retire" : "jeton", erreur: d.error_description ?? d.error ?? `HTTP ${r.status}` };
  }
  await service.from("plateformes").update({
    access_token: d.access_token, refresh_token: d.refresh_token ?? lien.refresh_token,
    expire_le: new Date(Date.now() + (d.expires_in ?? 3600) * 1000).toISOString(), maj_le: new Date().toISOString(),
  }).eq("entreprise_id", lien.entreprise_id);
  return { jeton: d.access_token };
}

Deno.serve(async (req) => {
  // Revue 17 (D1-11) : la réservation plateformes_envois prise par « envoyer », rendue par le catch général si une exception suit.
  let liberer: (() => PromiseLike<unknown>) | null = null;
  let actionRecue = "";   // 26/11 (cas BR5) : pour la phrase du catch général
  try {
    const { action, entreprise, cle, facture, pdf, id, montant, date } = await req.json();
    actionRecue = String(action ?? "");
    const utilisateur = createClient(URL_PROJET, Deno.env.get("SUPABASE_ANON_KEY")!,
      { global: { headers: { Authorization: req.headers.get("Authorization") ?? "" } } });

    const { data: acces } = await utilisateur.rpc("mes_acces");
    const ids = (acces ?? []).map((a: unknown) => typeof a === "string" ? a : (a as Record<string, string>)?.mes_acces);
    if (!ids.includes(entreprise)) return json({ ok: false, refus: "acces" }, 403);
    if (action === "activer" || action === "delier") {
      const { data: admin } = await utilisateur.rpc("est_admin", { p_entreprise: entreprise });
      if (!admin) return json({ ok: false, refus: "admin" }, 403);
    }

    const { data: lien } = await service.from("plateformes").select("*").eq("entreprise_id", entreprise).maybeSingle();

    if (action === "etat") {
      if (!lien) return json({ ok: true, relie: false, configure: ID !== "" && SECRET !== "", bac_a_sable: BAC_A_SABLE });
      // Où en est la vérification du gérant (tant qu'elle n'est pas « verified », Super PDP refuse le reste).
      // Super PDP injoignable, ou jeton indisponible sans que l'autorisation soit retirée : le dernier état connu
      // (plateformes.statut), signalé par `indisponible` ; sinon la SCI passait pour non reliée et les loyers émis
      // ce jour-là partaient sans facture électronique (revue 16c, D1-06).
      try {
        const j = await jeton(lien);
        if (!j.jeton) {
          if (j.refus === "retire") return json({ ok: false, refus: j.refus, erreur: j.erreur });
          throw new Error(j.erreur ?? j.refus);
        }
        const r = await fetch(`${API}/v1.beta/oauth2_sessions/me`, { headers: { Authorization: `Bearer ${j.jeton}` } });
        const s = await r.json().catch(() => ({}));
        const statut = String(s.company_verification_status ?? lien.statut ?? "");
        if (statut !== lien.statut)
          await service.from("plateformes").update({ statut, maj_le: new Date().toISOString() }).eq("entreprise_id", entreprise);
        return json({ ok: true, relie: true, statut, bac_a_sable: BAC_A_SABLE });
      } catch (e) {
        console.error("[facture-electronique] etat :", e);
        return json({ ok: true, relie: true, statut: lien.statut ?? "", bac_a_sable: BAC_A_SABLE, indisponible: true });
      }
    }

    if (action === "activer") {
      if (!ID || !SECRET) return json({ ok: false, refus: "config" });
      const { data: e } = await service.from("entreprises").select("siret").eq("id", entreprise).maybeSingle();
      const siren = String(e?.siret ?? "").replace(/\D/g, "").slice(0, 9);
      if (siren.length !== 9) return json({ ok: false, refus: "siren" });
      const { data: u } = await utilisateur.auth.getUser();
      const etat = crypto.randomUUID();
      // PKCE (S256) : OAuth 2.1 l'impose ; le code de vérification reste sur le serveur jusqu'au retour.
      const verifier = b64url(crypto.getRandomValues(new Uint8Array(32)));
      const defi = b64url(new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(verifier))));
      await service.from("plateformes_demandes").delete().lt("cree_le", new Date(Date.now() - 3600_000).toISOString());
      const { error } = await service.from("plateformes_demandes").insert({ etat, entreprise_id: entreprise, verifier });
      if (error) throw error;
      const p = new URLSearchParams({
        response_type: "code", client_id: ID, redirect_uri: RETOUR, state: etat,
        code_challenge: defi, code_challenge_method: "S256",
      });
      // Le SIREN pré-remplit la SCI. Pas en bac à sable : Super PDP n'y connaît que ses entreprises fictives
      // (constaté le 30/10 : « No company found with these superpdp_company_number_scheme and … number »).
      if (!BAC_A_SABLE) { p.set("superpdp_company_number", siren); p.set("superpdp_company_number_scheme", "fr_siren"); }
      if (u?.user?.email) p.set("login_hint", u.user.email);
      return json({ ok: true, url: `${API}/oauth2/authorize?${p}` });
    }

    if (action === "delier") {
      // L'autorisation est aussi retirée chez Super PDP (RFC 7009 : le jeton de renouvellement et ses jetons d'accès).
      if (lien)
        await fetch(`${API}/oauth2/revoke`, {
          method: "POST",
          headers: { "Content-Type": "application/x-www-form-urlencoded" },
          body: new URLSearchParams({ token: lien.refresh_token, token_type_hint: "refresh_token", client_id: ID, client_secret: SECRET }),
        }).catch(() => {});
      await service.from("plateformes").delete().eq("entreprise_id", entreprise);
      return json({ ok: true });
    }

    // Étape 18b : un loyer (notre PDF + la facture au modèle EN 16931 → Factur-X → envoi), puis « Encaissée ».
    // Diagnostic (01/11) : les événements de cycle de vie d'une facture transmise, tels que Super PDP les tient
    // (la déclaration « Encaissée » est mise en file et traitée après coup : on peut vérifier ici ce qu'il en est).
    // Revue 17 (D5-24) : l'identifiant de facture reçu de CIPL part dans l'adresse appelée chez Super PDP : chiffres
    // seulement (« 1/../oauth2_sessions/me » ferait appeler une autre route avec le jeton de la SCI), puis encodé.
    const idFacture = String(id ?? "");
    if ((action === "evenements" || action === "encaisser") && !/^\d+$/.test(idFacture))
      return json({ ok: false, refus: "refusee", erreur: "identifiant de facture invalide" });

    if (action === "evenements") {
      if (!lien) return json({ ok: false, refus: "non_relie" });
      const j = await jeton(lien);
      if (!j.jeton) return json({ ok: false, refus: j.refus, erreur: j.erreur });
      const r = await fetch(`${API}/v1.beta/invoices/${encodeURIComponent(idFacture)}?expand[]=events`,
        { headers: { Authorization: `Bearer ${j.jeton}` } }).catch(() => null);
      if (!r?.ok) return await refus(r);
      const f = await r.json().catch(() => null);
      return json({ ok: true, evenements: f?.events ?? [] });
    }

    if (action === "envoyer" || action === "encaisser") {
      if (!lien) return json({ ok: false, refus: "non_relie" });
      const j = await jeton(lien);
      if (!j.jeton) return json({ ok: false, refus: j.refus, erreur: j.erreur });
      const auth = { Authorization: `Bearer ${j.jeton}` };

      if (action === "encaisser") {
        // fr:212 avec le montant encaissé (MEN) et sa date (revue 16c, D5-07 : pour la TVA sur les encaissements, la date
        // fixe la période déclarée) ; un montant négatif annule un encaissement déclaré (D5-12, cas d'usage officiel
        // « annulation d'encaissement »). Sans montant : le total de la facture, à la date de l'événement (comme avant).
        const corps: Record<string, unknown> = { invoice_id: Number(idFacture), status_code: "fr:212" };
        if (montant) {
          // Validé au bac à sable le 01/11 (OpenAPI 1.38.0, règle BR-FR-CDV-14) : `details` est une LISTE de détails, et
          // chaque bloc MEN de `reported_data` porte le montant TTC encaissé POUR UN TAUX de TVA (MDT-215) et ce taux
          // (MDT-224, `value_percent`). La ventilation vient de la facture telle que Super PDP la connaît ; le montant
          // reçu (partiel, ou négatif pour une annulation) est réparti au prorata des taux, au centime près.
          const v = await ventilation(auth, idFacture);
          if (!Array.isArray(v)) return await refus(v);   // injoignable, 5xx, 403, 429 : « indisponible » ; 404 : refus nommé
          if (!v.length) return json({ ok: false, refus: "refusee", erreur: "facture sans ventilation TVA chez Super PDP (en_invoice.vat_break_down)" });
          const m = Number(montant), total = v.reduce((s, b) => s + b.ttc, 0);
          const quand = String(date ?? new Date().toISOString().slice(0, 10));
          let reste = Math.round(m * 100);
          corps.details = [{ reported_data: v.map((b, i) => {
            const part = i === v.length - 1 ? reste : (total ? Math.round(m * 100 * b.ttc / total) : 0);
            reste -= part;
            return { type_code: "MEN", amount: (part / 100).toFixed(2), value_percent: b.taux, date: quand, currency_code: "EUR" };
          }) }];
        }
        const r = await fetch(`${API}/v1.beta/invoice_events`, {
          method: "POST", headers: { ...auth, "Content-Type": "application/json" },
          body: JSON.stringify(corps),
        }).catch(() => null);
        return r?.ok ? json({ ok: true }) : await refus(r);
      }

      // Revue 16c (D5-02) : une facture n'est transmise qu'une fois, même depuis deux postes ou pendant un réessai.
      // La première réservation gagne ; une facture déjà transmise rend son identifiant ; un envoi en cours ailleurs
      // (moins de 10 min) fait attendre ; au-delà, la réservation abandonnée est reprise (table plateformes_envois).
      const k = String(cle ?? "").slice(0, 36);
      const { data: prise } = await service.from("plateformes_envois")
        .upsert({ entreprise_id: entreprise, cle: k }, { onConflict: "entreprise_id,cle", ignoreDuplicates: true }).select();
      if (!prise?.length) {
        const { data: deja } = await service.from("plateformes_envois").select("facture_id, cree_le")
          .eq("entreprise_id", entreprise).eq("cle", k).maybeSingle();
        if (deja?.facture_id) return json({ ok: true, id: deja.facture_id });
        if (deja && Date.now() - new Date(deja.cree_le).getTime() < 10 * 60_000)
          return json({ ok: false, refus: "indisponible", erreur: "transmission déjà en cours sur un autre poste" });
        await service.from("plateformes_envois").update({ cree_le: new Date().toISOString() }).eq("entreprise_id", entreprise).eq("cle", k);
      }
      liberer = () => service.from("plateformes_envois").delete().eq("entreprise_id", entreprise).eq("cle", k).is("facture_id", null);

      const fe = JSON.parse(String(facture ?? "{}"));
      if (BAC_A_SABLE) {
        // Bac à sable : vendeur et acheteur y sont des entreprises fictives. Super PDP refuse un vendeur autre que
        // l'entreprise de la session, et un destinataire absent de son annuaire (constaté le 30/10). Leurs
        // identifiants sont repris de la facture d'essai que Super PDP prépare pour la société (l'acheteur y est une
        // autre entreprise fictive). En production, la SCI est reliée sous son propre SIREN : rien n'est changé.
        const essai = await fetch(`${API}/v1.beta/invoices/generate_test_invoice?format=en16931`, { headers: auth })
          .then((r) => r.ok ? r.json() : null).catch(() => null);
        for (const partie of ["seller", "buyer"])
          for (const champ of ["legal_registration_identifier", "vat_identifier", "electronic_address"])
            if (essai?.[partie]?.[champ]) fe[partie][champ] = essai[partie][champ];
      }
      // Production : l'adresse de l'acheteur (BT-49) est celle que l'annuaire donne pour son SIREN, le SIREN
      // lui-même s'il y est. Absent de l'annuaire : le SIREN, et Super PDP refusera.
      const sirenAcheteur = String(fe.buyer?.legal_registration_identifier?.value ?? "");
      // Revue 16c (D5-13) : CIPL met le SIRET (14 chiffres) de l'établissement dans l'adresse quand il le connaît :
      // son entrée est préférée à celle du SIREN, puis au premier résultat (société à plusieurs établissements).
      const siretAcheteur = String(fe.buyer?.electronic_address?.value ?? "");
      if (!BAC_A_SABLE && sirenAcheteur) {
        const a = await fetch(`${API}/v1.beta/french_directory/entries?number=${encodeURIComponent(sirenAcheteur)}`, { headers: auth })
          .then((r) => r.json()).catch(() => null);
        const actives: string[] = (a?.data ?? []).filter((x: Ligne) => x.is_active).map((x: Ligne) => String(x.identifier))
          .filter((x: string) => x.startsWith("0225:") && !x.includes("replyto"));
        const choix = (siretAcheteur.length === 14 ? actives.find((x) => x === `0225:${siretAcheteur}`) : undefined)
          ?? actives.find((x) => x === `0225:${sirenAcheteur}`) ?? actives[0];
        if (choix) fe.buyer.electronic_address = { value: choix.slice(5), scheme: "0225" };
      }
      // La facture convertie (Factur-X : notre PDF avec la facture jointe ; UBL : la facture seule), puis envoyée.
      // Rend la réponse de la conversion si elle échoue, sinon celle de l'envoi.
      const envoi = async (format: "factur-x" | "ubl") => {
        let corps: BodyInit = JSON.stringify(fe);
        const entetes: Record<string, string> = { ...auth, "Content-Type": "application/json" };
        if (format === "factur-x") {
          const fd = new FormData();
          fd.append("invoice", new Blob([JSON.stringify(fe)], { type: "application/json" }), "facture.json");
          fd.append("pdf", new Blob([Uint8Array.from(atob(String(pdf ?? "")), (c) => c.charCodeAt(0))], { type: "application/pdf" }), "facture.pdf");
          corps = fd;
          delete entetes["Content-Type"];
        }
        const c = await fetch(`${API}/v1.beta/invoices/convert?from=en16931&to=${format}`, { method: "POST", headers: entetes, body: corps })
          .catch(() => null);
        if (!c?.ok) return c;
        return await fetch(`${API}/v1.beta/invoices?external_id=${encodeURIComponent(k)}`, {
          method: "POST", headers: { ...auth, "Content-Type": format === "ubl" ? "application/xml" : "application/pdf" },
          body: new Uint8Array(await c.arrayBuffer()),
        }).catch(() => null);
      };
      // Factur-X d'abord. Si le destinataire ne l'accepte pas (pré-contrôle de Super PDP : « does not accept this
      // document », constaté en bac à sable le 30/10), la même facture part en UBL ; le PDF part toujours par e-mail.
      let s = await envoi("factur-x");
      if (s && !s.ok && (await s.clone().text()).includes("does not accept this document")) s = await envoi("ubl");
      if (!s?.ok) { await liberer(); return await refus(s); }
      const f = await s.json().catch(() => ({}));
      const fid = String(f.id ?? "");
      await service.from("plateformes_envois").update({ facture_id: fid }).eq("entreprise_id", entreprise).eq("cle", k);
      return json({ ok: true, id: fid });
    }

    return json({ ok: false, refus: "action" }, 400);
  } catch (e) {
    // Revue 17 (D1-11) : JSON illisible, PDF pas en base64, acheteur absent… après la réservation : sans la rendre,
    // tout réessai recevait 10 min « transmission déjà en cours sur un autre poste ».
    if (liberer) await liberer();
    // 26/11 (cas BR5, décision « Message simple ») : CIPL affiche cette phrase (« Refus de la facture électronique : … ») ; le détail
    // technique va au journal de la fonction. Avant : le texte brut de l'exception (« Cannot set properties of undefined… »).
    console.error("[facture-electronique]", actionRecue, e);
    return json({ ok: false, refus: "erreur", erreur: actionRecue === "envoyer"
      ? "Facture non transmise : erreur du serveur (facture illisible ou service injoignable)."
      : "Erreur du serveur : réessayez dans un moment." }, 500);
  }
});
