using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Étape 9c1 : l'abonnement du groupe de l'entreprise ouverte, lu sur le serveur à l'ouverture et
/// à chaque passage dans Réglages. Expiré : lecture seule pour tous (refus au centre, bandeau sous
/// les onglets) ; le serveur refuse de toute façon l'écriture (etape9c1_supabase.sql).
public static class AbonnementCloud
{
    [Serializable]
    public class Lu
    {
        public string statut, fin_essai, aujourdhui, admin;
        public UtilisateursCloud.Entreprise[] entreprises;
        public bool abonne, resilie;      // étape 9c2 : abonnement Stripe en cours, résilié à l'échéance
        public string formule, echeance;  // mensuel | annuel ; prochaine échéance (YYYY-MM-DD)
    }

    [Serializable] class PEntreprise { public string p_entreprise; }
    [Serializable] class PAjout { public string p_entreprise, p_nom, p_type, p_siret; public ReglageData p_reglages; }   // Revue 17 (D3-01)
    [Serializable] public class Ajout { public bool ok; public string refus, id, nom, erreur; }

    /// Null tant qu'il n'est pas lu (ou illisible) : rien n'est alors bloqué ici, le serveur décide.
    public static Lu Courant { get; private set; }

    static DateTime Jour(string iso) => (CloudClient.Date(iso) ?? DateTime.Today).Date;
    public static DateTime FinEssai => Jour(Courant?.fin_essai);
    public static RegleAbonnement.Etat Etat =>
        Courant == null ? RegleAbonnement.Etat.Actif : RegleAbonnement.Lire(Courant.statut, FinEssai, Jour(Courant.aujourdhui));
    public static int JoursRestants => Courant == null ? 0 : RegleAbonnement.JoursRestants(FinEssai, Jour(Courant.aujourdhui));
    public static DateTime Aujourdhui => Jour(Courant?.aujourdhui);
    public static DateTime? Echeance => string.IsNullOrEmpty(Courant?.echeance) ? (DateTime?)null : Jour(Courant.echeance);

    static bool Admin => SessionCloud.Entreprise?.EstAdmin == true;
    public static bool LectureSeule => SessionCloud.Active && SessionCloud.Entreprise != null && !RegleAbonnement.PeutEcrire(Etat);
    /// Décision du 24/11 (BR3) : lecture seule alors que l'abonnement est connu chez Stripe : il est impayé (relances épuisées).
    public static bool Impaye => LectureSeule && Courant?.abonne == true;
    public static string Refus => RegleAbonnement.Refus(Admin, Courant?.admin, Impaye);

    /// Null si lu, sinon le motif. Revue 17 (D3-19) : l'état connu reste tant que la relecture n'a pas réussi (avant,
    /// `Courant = null` avant l'appel : un 500 ou un délai effaçait le bandeau « expiré » et rouvrait chaque bouton).
    public static async Task<string> Lire(EntrepriseCloud e)
    {
        if (e == null) return "Aucune entreprise ouverte.";
        var r = await CloudClient.Fonction(SessionCloud.Url, SessionCloud.Cle, await SessionCloud.Jeton(), "abonnement",
                                           new PEntreprise { p_entreprise = e.id });
        if (!r.Ok) return r.Erreur;
        Lu lu;
        try { lu = JsonUtility.FromJson<Lu>(r.Corps); }
        catch (Exception ex) { return "Réponse illisible : " + ex.Message; }
        Courant = lu;
        Bandeau.Assurer();
        return null;
    }

    /// Appelé par CloudClient à chaque refus : l'abonnement a expiré pendant la session (le serveur
    /// l'a dit en refusant une écriture). Le bandeau apparaît sans attendre la prochaine lecture.
    public static void Constater(string erreur)
    {
        if (erreur == null || !erreur.Contains("abonnement expiré")) return;
        // Revue 16c (D3-12) : abonnement illisible à l'ouverture : le refus du serveur fait foi, le bandeau et la lecture
        // seule apparaissent quand même (avant, chaque « Sauvegarder » était refusé un par un, sans bandeau).
        if (Courant == null)
        {
            string jour = DateTime.Today.ToString("yyyy-MM-dd");
            Courant = new Lu { statut = "expire", aujourdhui = jour, fin_essai = jour };
        }
        else Courant.statut = "expire";
        if (Application.isPlaying) Bandeau.Assurer();
    }

    /// Pour les tests : comme avant la lecture.
    public static void Oublier() => Courant = null;

    public static async Task<Ajout> Ajouter(string nom, string type, string siret, ReglageData reglages)
    {
        var r = await CloudClient.Fonction(SessionCloud.Url, SessionCloud.Cle, await SessionCloud.Jeton(), "ajouter_entreprise",
            new PAjout { p_entreprise = SessionCloud.Entreprise?.id, p_nom = nom, p_type = type, p_siret = siret, p_reglages = reglages });
        if (!r.Ok) return new Ajout { refus = "erreur", erreur = r.Erreur };
        try { return JsonUtility.FromJson<Ajout>(r.Corps) ?? new Ajout { refus = "erreur", erreur = "Réponse illisible." }; }
        catch (Exception ex) { return new Ajout { refus = "erreur", erreur = ex.Message }; }
    }

    // ── Étape 9c2 : paiement avec Stripe (fonction serveur abonnement-stripe) ───

    /// `cible` : l'entreprise dont on change les licences ; `repartition` : les licences de chaque
    /// entreprise au choix de l'abonnement (licences par entreprise, décision du 23/10).
    [Serializable] class PStripe { public string action, entreprise, formule, cible; public int licences; public Repartition[] repartition; }
    [Serializable] public class Repartition { public string entreprise; public int licences; }
    [Serializable] class RStripe { public string url, erreur; public bool ok; }

    /// La dernière page Stripe ouverte (« Rouvrir la page de paiement »).
    public static string DerniereUrl { get; private set; }

    static async Task<(RStripe rep, string erreur)> Serveur(string action, string formule, int licences,
                                                          string cible = null, Repartition[] repartition = null)
    {
        var r = await CloudClient.FonctionServeur(SessionCloud.Url, SessionCloud.Cle, await SessionCloud.Jeton(), "abonnement-stripe",
            JsonUtility.ToJson(new PStripe { action = action, entreprise = SessionCloud.Entreprise?.id, formule = formule, licences = licences,
                                             cible = cible, repartition = repartition ?? new Repartition[0] }));
        RStripe rep = null;
        try { rep = JsonUtility.FromJson<RStripe>(r.Corps); } catch (Exception) { /* pas du JSON : r.Erreur dit pourquoi */ }
        if (!string.IsNullOrEmpty(rep?.erreur)) return (rep, rep.erreur);
        if (!r.Ok) return (rep, r.Erreur);
        // Ni adresse, ni « ok », ni erreur : ce n'est pas la fonction de CIPL qui a répondu (retour du
        // 22/10 : le modèle « Hello » de Supabase était resté déployé). Le début de la réponse le dit.
        if (rep == null || (string.IsNullOrEmpty(rep.url) && !rep.ok))
            return (rep, "réponse inattendue de la fonction abonnement-stripe : " + Extrait(r.Corps));
        return (rep, null);
    }

    static string Extrait(string corps) =>
        string.IsNullOrEmpty(corps) ? "(vide)" : corps.Length > 200 ? corps.Substring(0, 200) + "…" : corps;

    static async Task<string> OuvrirPage(string action, string formule, Repartition[] repartition = null)
    {
        var (rep, erreur) = await Serveur(action, formule, 0, null, repartition);
        if (erreur != null) return erreur;
        if (string.IsNullOrEmpty(rep?.url)) return "réponse du serveur sans adresse.";
        DerniereUrl = rep.url;
        Application.OpenURL(rep.url);
        return null;
    }

    /// Ouvre la page de paiement Stripe dans le navigateur. Null si elle s'est ouverte, sinon le motif.
    public static Task<string> Payer(bool annuel, Repartition[] repartition) => OuvrirPage("choisir", annuel ? "annuel" : "mensuel", repartition);

    /// « Paiement et factures » : le portail client Stripe (moyen de paiement, factures, résiliation).
    public static Task<string> Portail() => OuvrirPage("portail", null);

    public static async void OuvrirPortail()
    {
        string erreur = await Portail();
        if (erreur != null) ConfirmDialog.Erreur("« Paiement et factures » impossible à ouvrir : " + erreur);
    }

    /// Résilier à l'échéance, ou revenir dessus (retour du 22/10). Null si fait, sinon le motif.
    public static async Task<string> Resilier(bool resilier) => (await Serveur(resilier ? "resilier" : "reprendre", null, 0)).erreur;

    /// « Reprendre l'abonnement », du bandeau comme de l'onglet : d'abord une confirmation (retour du 22/10).
    public static void ConfirmerReprise() =>
        ConfirmDialog.Instance?.Show("Reprendre l'abonnement ?", RegleAbonnement.TexteReprise(Echeance), Reprendre, "Reprendre");

    /// La résiliation est annulée, puis tout est relu (bandeau, Réglages s'ils sont ouverts).
    static async void Reprendre()
    {
        string erreur = await Resilier(false);
        if (erreur != null) { ConfirmDialog.Erreur("Reprise impossible : " + erreur); return; }
        UndoToast.Instance?.ShowInfo("Abonnement repris.");
        await Lire(SessionCloud.Entreprise);
        if (ReglagePanel.Instance != null && ReglagePanel.Instance.isActiveAndEnabled) ReglagePanel.Instance.Rafraichir();
    }

    /// Licences (0 : inchangées) et nombre d'entreprises, au prorata. Null si fait, sinon le motif.
    /// `cible` : l'entreprise dont les licences passent à `licences` (null / 0 : rien ne change,
    /// l'abonnement se recale seulement sur les entreprises du groupe).
    public static async Task<string> Ajuster(string cible, int licences) => (await Serveur("ajuster", null, licences, cible)).erreur;

    [Serializable] class PSiret { public string p_entreprise, p_siret; }

    /// Réglages › Entreprise (27/10) : l'admin change le SIRET. Mêmes refus qu'à l'ajout (`Motif`).
    public static async Task<Ajout> ChangerSiret(string siret)
    {
        var r = await CloudClient.Fonction(SessionCloud.Url, SessionCloud.Cle, await SessionCloud.Jeton(), "changer_siret",
            new PSiret { p_entreprise = SessionCloud.Entreprise?.id, p_siret = siret });
        if (!r.Ok) return new Ajout { refus = "erreur", erreur = r.Erreur };
        try { return JsonUtility.FromJson<Ajout>(r.Corps) ?? new Ajout { refus = "erreur", erreur = "Réponse illisible." }; }
        catch (Exception ex) { return new Ajout { refus = "erreur", erreur = ex.Message }; }
    }

    public static string MotifSiret(Ajout a) =>
        a?.refus == "abonnement" ? "Abonnement expiré : le SIRET ne peut plus changer."
      : a?.refus == "erreur" || a == null ? "Changement impossible : " + (a?.erreur ?? "réponse vide.")
      : Motif(a);

    public static string Motif(Ajout a) =>
        a?.refus == "siret" ? "Le SIRET compte 14 chiffres."
      : a?.refus == "particulier" ? "Un particulier n'a pas de SIRET."
      : a?.refus == "nom" ? "Saisissez la raison sociale."
      : a?.refus == "deja_sur_cipl" ? "Cette société est déjà sur " + Marque.Nom + ". Si elle n'est pas dans votre groupe, demandez une invitation à son administrateur."
      : a?.refus == "abonnement" ? "Abonnement expiré : aucune entreprise ne peut être ajoutée."
      : a?.refus == "essai" ? RegleAbonnement.RefusAjoutEssai   // décision du 22/11
      : "Ajout impossible : " + (a?.erreur ?? "réponse vide.");

    // ── Bandeau sous la barre d'onglets (maquette du 19/10) ────────────────────

    class Bandeau : MonoBehaviour
    {
        static Bandeau _instance;
        GameObject _vue;
        TMP_Text _texte;
        string _sorte;

        public static void Assurer()
        {
            if (_instance != null) return;
            var go = new GameObject("Abonnement");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<Bandeau>();
        }

        void Update()
        {
            bool ouverte = SessionCloud.Active && SessionCloud.Entreprise != null;
            bool expire = LectureSeule;
            bool refus = ouverte && RegleAbonnement.BandeauRefus(Etat, Admin);   // étape 9c2
            bool resilie = ouverte && RegleAbonnement.BandeauResilie(Etat, Courant?.resilie == true, Echeance, Aujourdhui);   // 22/10
            bool essai = ouverte && RegleAbonnement.BandeauEssai(Etat, JoursRestants);
            // Résilié : information dès la résiliation, avertissement les 7 derniers jours (couleur différente).
            string niveau = resilie && RegleAbonnement.AlerteResilie(Echeance.Value, Aujourdhui) ? "alerte" : "";
            string sorte = expire ? (Impaye ? "impaye" : "expire") + Admin : refus ? "refus" : resilie ? "resilie" + niveau + Admin : essai ? "essai" + Admin : null;   // l'admin seul a le bouton
            var barre = HorsLigne.BarreOnglets();
            if (sorte != _sorte || barre == null) { if (_vue != null) Destroy(_vue); _vue = null; _sorte = sorte; }
            if (sorte == null || barre == null) return;
            if (_vue == null) Construire(barre, sorte);
            _texte.text = expire ? RegleAbonnement.TexteExpire(Admin, Courant?.admin, Impaye)
                        : refus ? RegleAbonnement.TexteRefusPaiement
                        : resilie ? RegleAbonnement.TexteResilie(Echeance.Value, Aujourdhui, Admin, Courant?.admin)
                        : RegleAbonnement.TexteEssai(JoursRestants, Admin, Courant?.admin);
        }

        void Construire(RectTransform barre, string sorte)
        {
            bool impaye = sorte.StartsWith("impaye"), corail = impaye || sorte.StartsWith("expire");   // 24/11 : impayé = corail, bouton vers le portail
            bool info = sorte.StartsWith("resilie") && !sorte.Contains("alerte");   // résilié, plus de 7 jours avant : simple information
            Color fond = corail ? UITheme.AlerteClair : info ? UITheme.PrimaireClair : UITheme.AttentionClair;
            Color encre = corail ? UITheme.AlerteTexte : info ? UITheme.Primaire : UITheme.AttentionTexte;
            string bouton = !Admin ? null : sorte == "refus" || impaye ? "Paiement et factures" : corail ? "Choisir l'abonnement"
                          : sorte.StartsWith("resilie") ? "Reprendre l'abonnement" : "Voir l'abonnement";
            _vue = HorsLigne.NouveauBandeau(barre, "BandeauAbonnement", fond, encre, bouton, Color.white, encre, out _texte, out var b);
            if (sorte == "refus" || impaye) b?.onClick.AddListener(OuvrirPortail);
            else if (sorte.StartsWith("resilie")) b?.onClick.AddListener(ConfirmerReprise);
            else b?.onClick.AddListener(() => ReglagePanel.OuvrirOnglet(ReglagePanel.OAbonnement));
        }
    }
}
