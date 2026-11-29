using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;

/// Réglages › Abonnement, pour un admin sur le cloud. Étape 9c1 (maquette du 19/10) : état
/// (essai, actif, paiement refusé, expiré), entreprises du groupe avec « Ajouter une entreprise ».
/// Étape 9c2 (maquette du 22/10) : sans abonnement, « Choisir l'abonnement » (formule, licences,
/// HT / TVA / TTC) puis la page Stripe dans le navigateur ; avec un abonnement, « - » / « + » des
/// licences au prorata et « Paiement et factures » (portail Stripe).
public class SectionAbonnement
{
    readonly ReglagePanel _panel;
    readonly GameObject _section;
    readonly Transform _corps;
    int _lecture;   // la relecture la plus récente l'emporte

    // Choix en cours, avant le paiement ; attente du retour de Stripe (relecture toutes les 5 s).
    bool _annuel;
    readonly Dictionary<string, int> _repartition = new Dictionary<string, int>();   // licences choisies, par entreprise
    bool _enAttente;
    int _attente;
    string _entreprise;   // Revue 17 (D3-12) : l'entreprise dont le choix et l'attente sont ceux-ci

    public SectionAbonnement(ReglagePanel panel, Transform parent)
    {
        _panel = panel;
        var body = UIFactory.Section(parent, "Abonnement", UITheme.Primaire, UITheme.PrimaireClair);
        _corps = body.transform;
        _section = body.transform.parent.gameObject;
        _section.SetActive(false);
    }

    public async void Rafraichir()
    {
        var e = SessionCloud.Entreprise;
        bool voir = SessionCloud.Active && e != null && e.EstAdmin;
        _section.SetActive(voir);
        if (!voir) return;
        // Décision du 29/11 (test BR15) : hors ligne, une phrase au lieu d'un onglet vide (avant : la section était masquée).
        if (HorsLigne.Actif) { AttendreLaConnexion(); return; }
        // Revue 17 (D3-12) : autre entreprise (ou groupe) : le choix et l'attente de paiement repartent de zéro.
        if (e.id != _entreprise) { _entreprise = e.id; _enAttente = false; _annuel = false; _repartition.Clear(); }
        int n = ++_lecture;
        Vider();
        Texte("Lecture de l'abonnement…", UITheme.TexteSecondaire);
        string erreur = await AbonnementCloud.Lire(e);
        if (n != _lecture || _corps == null) return;
        if (HorsLigne.Actif) { AttendreLaConnexion(); return; }   // connexion perdue pendant la lecture
        var a = AbonnementCloud.Courant;
        if (a == null) { Vider(); Texte("Abonnement illisible : " + erreur, UITheme.Alerte); return; }
        Reconstruire();
    }

    /// Hors ligne : la phrase, puis la section se relit seule au retour de la connexion (une autre lecture l'emporte).
    async void AttendreLaConnexion()
    {
        int n = ++_lecture;
        Vider();
        Texte("Hors ligne : l'abonnement s'affichera au retour de la connexion.", UITheme.TexteSecondaire);
        while (HorsLigne.Actif && n == _lecture && _corps != null) await Task.Delay(1000);
        if (n == _lecture && _corps != null) Rafraichir();
    }

    void Vider() { foreach (Transform c in _corps) UnityEngine.Object.Destroy(c.gameObject); }

    /// Sans relire le serveur (choix de la formule, des licences).
    void Reconstruire()
    {
        var a = AbonnementCloud.Courant;
        if (a == null || _corps == null) return;
        Vider();
        var etat = AbonnementCloud.Etat;
        bool alerte = etat == RegleAbonnement.Etat.Expire || etat == RegleAbonnement.Etat.PaiementRefuse;
        var tete = UIFactory.HBox(_corps, 10, false, "Etat");
        UIFactory.LE(tete.gameObject, minH: 40);
        UIFactory.Text(tete.transform, "Votre abonnement", UITheme.Role.Libelle, UITheme.TextePrincipal, true);
        ObjectifsTableau.Pastille(tete.transform,
            RegleAbonnement.Pastille(etat, AbonnementCloud.JoursRestants, a.formule, a.resilie, AbonnementCloud.Echeance, AbonnementCloud.Impaye),
            alerte ? UITheme.AlerteClair : etat == RegleAbonnement.Etat.Essai ? UITheme.AttentionClair : UITheme.PrimaireClair,
            alerte ? UITheme.AlerteTexte : etat == RegleAbonnement.Etat.Essai ? UITheme.AttentionTexte : UITheme.Primaire,
            UITheme.Role.Donnee);
        UIFactory.LE(UIFactory.Rect("Espace", tete.transform).gameObject, flexW: 1);
        UIFactory.Text(_corps, RegleAbonnement.Explication(etat, AbonnementCloud.FinEssai, AbonnementCloud.Echeance, a.resilie, AbonnementCloud.Impaye),
                       UITheme.Role.Aide, UITheme.TexteSecondaire);

        if (a.abonne) Abonne(a);
        else if (_enAttente) Attente();
        else Choix(a, etat);
    }

    // ── Sans abonnement : choisir (maquette 1) ─────────────────────────────────

    void Choix(AbonnementCloud.Lu a, RegleAbonnement.Etat etat)
    {
        UIFactory.Text(_corps, "Choisir l'abonnement", UITheme.Role.Libelle, UITheme.TextePrincipal, true);
        UIFactory.Text(_corps, RegleAbonnement.AideChoix(etat), UITheme.Role.Aide, UITheme.TexteSecondaire);   // décision du 23/11 : dite AVANT les « - » / « + »
        var formules = UIFactory.HBox(_corps, 8, false, "Formules");
        Puce(formules.transform, "Mensuel", !_annuel, () => { _annuel = false; Reconstruire(); });
        Puce(formules.transform, $"Annuel · {12 - RegleAbonnement.MoisParAn} mois offerts", _annuel, () => { _annuel = true; Reconstruire(); });

        // Licences par entreprise (décision du 23/10) : jamais moins que celles qu'elle utilise.
        // Revue 17 (D3-09) : au départ celles qu'elle utilise (au moins une), plus les 3 de l'essai.
        int Choisi(UtilisateursCloud.Entreprise e)
        {
            if (!_repartition.TryGetValue(e.id, out int l)) l = RegleAbonnement.LicencesProposees(e.licences_utilisees);
            return _repartition[e.id] = Math.Max(l, RegleAbonnement.LicencesMin(e.licences_utilisees));
        }
        int total = LignesEntreprises(a, _annuel, Choisi, (e, ecart) =>
        {
            // Demande du 23/11 : « - » sous les licences utilisées : dit au centre, comme pour un abonnement en cours (avant : rien ne se passait).
            if (Choisi(e) + ecart < RegleAbonnement.LicencesMin(e.licences_utilisees)) { ConfirmDialog.Erreur(UtilisateursCloud.RefusBaisse(e)); return; }
            _repartition[e.id] = Choisi(e) + ecart;
            Reconstruire();
        }, " à l'abonnement");
        int n = Math.Max(1, a.entreprises?.Length ?? 0);
        int ht = RegleAbonnement.Total(n, total) * (_annuel ? RegleAbonnement.MoisParAn : 1);
        decimal ttc = RegleAbonnement.Ttc(ht);
        Ligne("Total HT", RegleAbonnement.Euros(ht));
        Ligne("TVA 20 %", RegleAbonnement.Euros(ttc - ht));
        Ligne("Total", $"{RegleAbonnement.Euros(ttc)} TTC {(_annuel ? "/ an" : "/ mois")}", gras: true);

        var premier = RegleAbonnement.PremierPrelevement(etat, AbonnementCloud.FinEssai, AbonnementCloud.Aujourdhui);
        // Retour du 23/10 : sans la phrase des licences, on croyait les licences déjà changées (l'onglet Utilisateurs, lui, montre
        // celles en vigueur). Décision du 23/11 : elle est montée sous le titre (RegleAbonnement.AideChoix) ; ici, le paiement seul.
        UIFactory.Text(_corps, "Carte ou prélèvement SEPA, sur la page sécurisée de Stripe. " +
                       RegleAbonnement.TextePrelevement(premier, AbonnementCloud.Aujourdhui), UITheme.Role.Aide, UITheme.TexteSecondaire);
        Bouton(UIFactory.HBox(_corps, 8, false, "Payer").transform, "Continuer vers le paiement", Payer, principal: true);
    }

    async void Payer()
    {
        var repartition = _repartition.Select(kv => new AbonnementCloud.Repartition { entreprise = kv.Key, licences = kv.Value }).ToArray();
        string erreur = await AbonnementCloud.Payer(_annuel, repartition);
        if (erreur != null) { ConfirmDialog.Erreur("La page de paiement ne s'est pas ouverte : " + erreur); return; }
        _enAttente = true;
        Reconstruire();
        Attendre(++_attente);
    }

    /// La page Stripe est ouverte : l'abonnement arrive par le serveur (stripe-webhook). On relit
    /// toutes les 5 s, pendant 10 minutes au plus ; « Actualiser » relit tout de suite.
    async void Attendre(int n)
    {
        for (int i = 0; i < 120; i++)
        {
            await Task.Delay(5000);
            if (n != _attente || !_enAttente || _corps == null || SessionCloud.Entreprise?.id != _entreprise) return;   // Revue 17 (D3-12) : plus d'attente sur une autre entreprise
            await AbonnementCloud.Lire(SessionCloud.Entreprise);
            if (n != _attente || _corps == null) return;
            if (AbonnementCloud.Courant?.abonne == true)
            {
                _enAttente = false;
                UndoToast.Instance?.ShowInfo("Abonnement enregistré.");
                Reconstruire();
                // Test BR4 du 29/11 : le serveur (stripe-webhook) marque le groupe « abonné », PUIS écrit les licences de chaque
                // entreprise : lu entre les deux, l'écran gardait les licences et le total d'avant le paiement (128 € au lieu de
                // 113 €) jusqu'à la réouverture de l'onglet. Une relecture, 5 s plus tard.
                // ponytail: délai fixe ; si le serveur traîne plus, inverser l'ordre dans stripe-webhook (licences d'abord).
                await Task.Delay(5000);
                if (n == _attente && _corps != null && SessionCloud.Entreprise?.id == _entreprise) Rafraichir();
                return;
            }
        }
        // Revue 17 (D3-N10) : 10 minutes sans abonnement (paiement abandonné) : retour au choix, au lieu de « Paiement en cours » sans fin.
        _enAttente = false;
        UndoToast.Instance?.ShowInfo("Aucun paiement reçu : le choix de l'abonnement est de nouveau proposé dans Réglages › Abonnement.");
        Reconstruire();
    }

    // ── Page Stripe ouverte (maquette 2) ───────────────────────────────────────

    void Attente()
    {
        UIFactory.Text(_corps, "Paiement en cours dans votre navigateur…", UITheme.Role.Libelle, UITheme.TextePrincipal, true);
        UIFactory.Text(_corps, "Revenez ici une fois le paiement validé : l'abonnement se met à jour tout seul (quelques secondes).",
                       UITheme.Role.Aide, UITheme.TexteSecondaire);
        var row = UIFactory.HBox(_corps, 8, false, "Attente").transform;
        Bouton(row, "Actualiser", Rafraichir);
        Bouton(row, "Rouvrir la page de paiement", () => { if (AbonnementCloud.DerniereUrl != null) Application.OpenURL(AbonnementCloud.DerniereUrl); });
        Bouton(row, "Revenir au choix", () => { _enAttente = false; Reconstruire(); });
    }

    // ── Abonnement en cours (maquette 3) ───────────────────────────────────────

    void Abonne(AbonnementCloud.Lu a)
    {
        bool annuel = a.formule == "annuel";
        int total = LignesEntreprises(a, annuel, e => e.licences_max, (e, ecart) => ChangerLicences(a, e, ecart));
        int n = Math.Max(1, a.entreprises?.Length ?? 0);
        int ht = RegleAbonnement.Total(n, total) * (annuel ? RegleAbonnement.MoisParAn : 1);
        Ligne("Total", $"{RegleAbonnement.Euros(ht)} HT · {RegleAbonnement.Euros(RegleAbonnement.Ttc(ht))} TTC {(annuel ? "/ an" : "/ mois")}", gras: true);
        var row = UIFactory.HBox(_corps, 10, false, "Portail").transform;
        Bouton(row, "Paiement et factures", AbonnementCloud.OuvrirPortail);
        UIFactory.Text(row, "carte, mandat SEPA, factures (portail Stripe)", UITheme.Role.Aide, UITheme.TexteSecondaire);
        UIFactory.LE(UIFactory.Rect("Espace", row).gameObject, flexW: 1);
        // Retour du 22/10 : résilier (ou reprendre) ici, sans passer par le portail.
        if (a.resilie) Bouton(row, "Reprendre l'abonnement", AbonnementCloud.ConfirmerReprise, principal: true);
        else BoutonAlerte(row, "Résilier l'abonnement", ConfirmerResiliation);
    }

    void ConfirmerResiliation() =>
        ConfirmDialog.Instance?.Show("Résilier l'abonnement ?", RegleAbonnement.TexteResiliation(AbonnementCloud.Echeance),
                                     () => Resilier(true), "Résilier");

    async void Resilier(bool resilier)
    {
        string erreur = await AbonnementCloud.Resilier(resilier);
        if (erreur != null) ConfirmDialog.Erreur((resilier ? "Résiliation impossible : " : "Reprise impossible : ") + erreur);
        else UndoToast.Instance?.ShowInfo(resilier ? "Abonnement résilié : il prend fin à l'échéance." : "Abonnement repris.");
        Rafraichir();
    }

    void ChangerLicences(AbonnementCloud.Lu a, UtilisateursCloud.Entreprise e, int ecart)
    {
        int nouveau = e.licences_max + ecart, min = RegleAbonnement.LicencesMin(e.licences_utilisees);
        if (nouveau < min) { ConfirmDialog.Erreur(UtilisateursCloud.RefusBaisse(e)); return; }
        ConfirmDialog.Instance?.Show(ecart > 0 ? "Ajouter une licence ?" : "Retirer une licence ?",
            RegleAbonnement.TexteLicences(ecart, a.formule == "annuel", e.nom), async () =>
            {
                string erreur = await AbonnementCloud.Ajuster(e.id, nouveau);
                if (erreur != null) ConfirmDialog.Erreur("Licences inchangées : " + erreur);
                else UndoToast.Instance?.ShowInfo($"{e.nom} : {nouveau} licence{S(nouveau)}.");
                Rafraichir();
            }, ecart > 0 ? "Ajouter" : "Retirer");
    }

    // ── Lignes communes ────────────────────────────────────────────────────────

    /// Licences par entreprise (maquette du 23/10) : « Ajouter une entreprise », puis une ligne par
    /// entreprise (prix, licences avec « - » / « + », montant des licences). Renvoie le total des licences.
    /// `suffixe` (décision du 23/11) : au choix de l'abonnement, « licences à l'abonnement » : celles qu'on paiera, pas celles de l'essai.
    int LignesEntreprises(AbonnementCloud.Lu a, bool annuel, Func<UtilisateursCloud.Entreprise, int> licences,
                          Action<UtilisateursCloud.Entreprise, int> changer, string suffixe = "")
    {
        int mois = annuel ? RegleAbonnement.MoisParAn : 1, total = 0;
        var ents = a.entreprises ?? new UtilisateursCloud.Entreprise[0];
        Bouton(Ligne("Entreprises du groupe", null), "Ajouter une entreprise", OuvrirAjout, principal: true);
        for (int i = 0; i < ents.Length; i++)
        {
            var e = ents[i];
            int l = licences(e);
            total += l;
            int prix = (i == 0 ? RegleAbonnement.PrixEntreprise : RegleAbonnement.PrixEntrepriseSuivante) * mois;
            var row = Ligne($"{e.nom}  ·  {(i == 0 ? "1re entreprise" : "-30 %")}  ·  {RegleAbonnement.Euros(prix)}", null);
            Bouton(row, "-", () => changer(e, -1));
            // Revue visuelle (V-45) : largeurs fixes, pour que « - 2 + » tombe au même endroit sur chaque ligne (avant : il suivait la longueur du texte).
            var nombre = UIFactory.Text(row, l.ToString(), UITheme.Role.Donnee, UITheme.TextePrincipal, true, TMPro.TextAlignmentOptions.Center);
            UIFactory.LE(nombre.gameObject, minW: 28, prefW: 28);
            Bouton(row, "+", () => changer(e, +1));
            var utilisees = UIFactory.Text(row, $"licence{S(l)}{suffixe} · {e.licences_utilisees} utilisée{S(e.licences_utilisees)}", UITheme.Role.Aide, UITheme.TexteSecondaire);
            float largeur = suffixe.Length > 0 ? 270f : 180f;
            UIFactory.LE(utilisees.gameObject, minW: largeur, prefW: largeur);
            var montant = UIFactory.Text(row, RegleAbonnement.Euros(l * RegleAbonnement.PrixLicence * mois), UITheme.Role.Donnee,
                                         UITheme.TextePrincipal, false, TMPro.TextAlignmentOptions.Right);
            UIFactory.LE(montant.gameObject, prefW: 90, minW: 90);
        }
        return total;
    }

    static string S(int n) => n > 1 ? "s" : "";

    // ── Ajouter une entreprise (maquette du 19/10) ─────────────────────────────

    /// Après un refus, la fenêtre se rouvre telle qu'elle était remplie (retour du 19/10).
    void OuvrirAjout()
    {
        // Décision du 22/11 : pendant l'essai, une seule entreprise : refus avant d'ouvrir le formulaire (le serveur refuse aussi).
        if (RegleAbonnement.AjoutRefuse(AbonnementCloud.Etat)) { ConfirmDialog.Erreur(RegleAbonnement.RefusAjoutEssai); return; }
        OuvrirAjout("societe", "", "");
    }

    void OuvrirAjout(string typeAvant, string siretAvant, string nomAvant)
    {
        UIDropdown type = null; TMP_InputField siret = null, nom = null;
        bool particulier = typeAvant == "particulier";
        bool abonne = AbonnementCloud.Courant?.abonne == true;
        bool annuel = AbonnementCloud.Courant?.formule == "annuel";
        _panel.Modal("Ajouter une entreprise", body =>
        {
            UIFactory.Text(body.transform, RegleAbonnement.TexteAjoutEntreprise(abonne, annuel),   // Revue 17 (D3-05)
                UITheme.Role.Aide, UITheme.TexteSecondaire);
            UIFactory.Text(body.transform, "Vous la gérez en tant que", UITheme.Role.Libelle, UITheme.TexteSecondaire);
            GameObject[] champsSiret = null;
            TMP_Text aideParticulier = null;
            type = UIDropdown.Create(body.transform, new List<string> { "Société", "Particulier" }, new List<string> { "societe", "particulier" },
                                     particulier ? 1 : 0, i =>
            {
                foreach (var go in champsSiret) go.SetActive(i == 0);
                aideParticulier.gameObject.SetActive(i == 1);
            }, 40);
            string nomAuto = null;
            siret = ChampSiret(body.transform, siretAvant, trouve =>
            {
                if (string.IsNullOrWhiteSpace(nom.text) || nom.text == nomAuto) nom.text = nomAuto = trouve;
            }, out champsSiret);
            foreach (var go in champsSiret) go.SetActive(!particulier);
            nom = _panel.ModalField(body, "Nom de l'entreprise", nomAvant, "SCI Rivoli");
            siret.onValueChanged.Invoke(siret.text);   // fenêtre rouverte après un refus : le SIRET déjà saisi (après `nom`)
            aideParticulier = UIFactory.Text(body.transform, "Laissé vide : « Patrimoine de » suivi de votre nom.", UITheme.Role.Aide, UITheme.TexteSecondaire);
            aideParticulier.gameObject.SetActive(particulier);
            return () => Ajouter(nom.text.Trim(), type.SelectedId, siret.text);
        }, "Ajouter");
    }

    /// Le champ SIRET et sa ligne d'annuaire. Étape 10 (décision du 23/10) : aux 14 chiffres,
    /// l'annuaire des entreprises est interrogé ; la forme et le siège s'affichent dessous, et
    /// `trouve` reçoit la raison sociale. Aussi pour Réglages › Entreprise › SIRET (27/10).
    /// La première recherche part au premier changement : l'appelant fait `onValueChanged.Invoke`
    /// une fois ses autres champs construits.
    public static TMP_InputField ChampSiret(Transform body, string avant, Action<string> trouve, out GameObject[] elements)
    {
        var libelle = UIFactory.Text(body, "SIRET (14 chiffres)", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        var siret = UIFactory.Input(body, "123 456 789 00012");
        siret.text = avant ?? "";
        var info = UIFactory.Text(body, "", UITheme.Role.Aide, UITheme.TexteSecondaire);
        elements = new[] { libelle.gameObject, siret.gameObject, info.gameObject };

        string cherche = null;
        async void Rechercher(string chiffres)
        {
            cherche = chiffres;
            info.color = UITheme.TexteSecondaire;
            info.text = "Recherche dans l'annuaire des entreprises…";
            var (data, _, introuvable) = await PapperService.Chercher(chiffres);
            if (info == null || cherche != chiffres) return;   // fenêtre fermée, ou autre SIRET saisi depuis
            string refus = PappersResume.Refus(chiffres, data, introuvable);
            if (refus != null) { info.color = UITheme.Alerte; info.text = refus; return; }
            if (data == null) { info.text = "Annuaire des entreprises injoignable : le SIRET n'a pas pu être vérifié."; return; }
            info.text = PappersResume.Description(data);
            trouve?.Invoke(data.nom_complet);
        }
        siret.onValueChanged.AddListener(v =>
        {
            string chiffres = new string((v ?? "").Where(char.IsDigit).ToArray());
            if (chiffres.Length == 14 && chiffres != cherche) Rechercher(chiffres);
            else if (chiffres.Length != 14) { cherche = null; info.text = ""; }
        });
        return siret;
    }

    async void Ajouter(string nom, string type, string siret)
    {
        Action reprendre = () => OuvrirAjout(type, siret, nom);
        AnnuaireEntreprise annuaire = null;   // Revue 17 (D3-01) : ses Réglages de départ en viennent
        if (type != "societe" && nom == "")
        {
            // Revue 17 (D3-01 reste, D3-V1) : le nom que le serveur donnerait (« Patrimoine de » + mon nom), pour que les Réglages de
            // départ (nom, bas de page, expéditeur des e-mails) ne partent pas vides.
            nom = RegleInscription.NomParticulier("", await EcritureCloud.MonNom());
            if (nom == "") { ConfirmDialog.Erreur("Saisissez le nom de l'entreprise.", reprendre); return; }
        }
        if (type == "societe")
        {
            string motif = RegleAbonnement.VerifierSiret(siret);
            if (motif == null)   // étape 10 : société fermée ou introuvable dans l'annuaire → refus
            {
                var (data, _, introuvable) = await PapperService.Chercher(new string(siret.Where(char.IsDigit).ToArray()));
                annuaire = data;
                motif = PappersResume.Refus(siret, data, introuvable);
                if (motif == null && nom == "" && data != null) nom = data.nom_complet;
            }
            if (motif == null && nom == "") motif = "Saisissez la raison sociale.";
            if (motif != null) { ConfirmDialog.Erreur(motif, reprendre); return; }
        }
        bool abonne = AbonnementCloud.Courant?.abonne == true;
        var res = await AbonnementCloud.Ajouter(nom, type, siret, RegleInscription.ReglagesAjout(type == "societe", nom, siret, annuaire));
        if (res?.ok != true) { ConfirmDialog.Erreur(AbonnementCloud.Motif(res), reprendre); return; }
        // Étape 9c2 : l'abonnement suit le nombre d'entreprises (ligne « entreprise supplémentaire »).
        string erreur = abonne ? await AbonnementCloud.Ajuster(null, 0) : null;
        if (erreur != null) ConfirmDialog.Erreur($"« {res.nom} » est ajoutée, mais l'abonnement n'a pas été mis à jour : {erreur}");
        else UndoToast.Instance?.ShowInfo($"« {res.nom} » ajoutée : ouvrez-la par Compte › Changer d'entreprise.");
        Rafraichir();
    }

    // ── Mise en page ───────────────────────────────────────────────────────────

    /// Une ligne « libellé … valeur » précédée d'un filet ; valeur nulle : la ligne reçoit ses propres éléments.
    Transform Ligne(string libelle, string valeur, bool gras = false)
    {
        UIFactory.LE(UIFactory.Panel("Filet", _corps, UITheme.Bordure, false).gameObject, minH: 1, prefH: 1);
        var row = UIFactory.HBox(_corps, 10, false, "Ligne");
        UIFactory.LE(row.gameObject, minH: 40);
        var l = UIFactory.Text(row.transform, libelle, UITheme.Role.Donnee, UITheme.TexteSecondaire, gras);
        UIFactory.LE(l.gameObject, flexW: 1);
        if (valeur != null) UIFactory.Text(row.transform, valeur, UITheme.Role.Donnee, UITheme.TextePrincipal, gras);
        return row.transform;
    }

    void Texte(string texte, Color couleur) => UIFactory.Text(_corps, texte, UITheme.Role.Donnee, couleur);

    static void Bouton(Transform parent, string texte, Action clic, bool principal = false)
    {
        var b = principal ? UIFactory.Button(parent, texte, UITheme.Primaire, Color.white, 36, UITheme.Role.Action)
                          : UIFactory.Button(parent, texte, UITheme.Carte, UITheme.TextePrincipal, 36, UITheme.Role.Action, false);
        if (!principal) UIFactory.Border(b.gameObject);
        UIFactory.LargeurDuTexte(b);
        b.onClick.AddListener(() => clic());
    }

    static void BoutonAlerte(Transform parent, string texte, Action clic)
    {
        var b = UIFactory.Button(parent, texte, UITheme.AlerteClair, UITheme.AlerteTexte, 36, UITheme.Role.Action);
        UIFactory.LargeurDuTexte(b);
        b.onClick.AddListener(() => clic());
    }

    /// Choix de la formule : pleine couleur si retenue.
    static void Puce(Transform parent, string texte, bool choisi, Action clic)
    {
        var b = UIFactory.Button(parent, texte, choisi ? UITheme.Primaire : UITheme.Carte, choisi ? Color.white : UITheme.TextePrincipal,
                                 34, UITheme.Role.Action, choisi);
        if (!choisi) UIFactory.Border(b.gameObject);
        UIFactory.LargeurDuTexte(b);
        b.onClick.AddListener(() => clic());
    }
}
