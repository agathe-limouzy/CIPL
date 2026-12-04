using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Écran « Information Facture — Révision du dépôt de garantie ».
/// Facture le COMPLÉMENT de dépôt (nouveau dépôt − dépôt déjà versé) quand le loyer
/// a été indexé. Sans TVA. « Sauvegarder et envoyer » produit le PDF et avance le
/// numéro — il NE modifie PAS le montant du dépôt ni la date de révision (ça reste
/// au bouton « Réviser » de la carte Dépôt de la fiche). Aucun envoi réel ici.
public class FactureDepotPanel : MonoBehaviour
{
    // Revue 16c (D6-06) : les montants en écriture française (« 1 234,56 »), comme le PDF et Créances, quelle que
    // soit la langue de Windows (la culture courante donnait « 1,234.56 » dans les textes et les e-mails).
    static string N2(float v) => v.ToString("N2", FacturePdfService.FrCulture);

    public static FactureDepotPanel Instance { get; private set; }

    static readonly Color CoVert = UITheme.Primaire, CoVertL = UITheme.PrimaireClair;
    static readonly Color CoBleu = UITheme.Hex("#2C3E5E"), CoBleuL = UITheme.Hex("#DEE3EB");
    static readonly Color CoDepot = UITheme.Hex("#2A6F82"), CoDepotL = UITheme.Hex("#E2EFF2");
    // Couleurs de cartes. `CoContenu` et `CoReglement` portent le même rôle — donc la
    // même teinte — dans les quatre panneaux ; seule la carte du type change de couleur.
    static readonly Color CoContenu   = UITheme.TexteSecondaire, CoContenuL   = UITheme.Hex("#E9E6DE");
    static readonly Color CoReglement = UITheme.Hex("#854F0B"), CoReglementL = UITheme.Hex("#F6E6C8");

    // Source unique : FactureNumerotation (les quatre panneaux dupliquaient ces listes).
    static List<string> NumFmtLabels => FactureNumerotation.Labels;
    static List<string> NumFmtIds => FactureNumerotation.Ids;

    LocatairePrefab _fiche; Locataire _loc; Batiment _bat;

    TMP_Text _titre, _entetePreview, _modeInfo, _previewHint, _tNouveau, _tAncien, _tComplement, _perLine;
    Button _btnSauver;   // décision du 11/11 : « Corriger et envoyer » pendant une correction
    TMP_InputField _nom, _adresse, _siret, _numeroId, _refInterne, _sommePhrase, _nbPeriodes, _ancien, _emailEnvoi;
    ChampDate _date, _echeance;   // Revue visuelle (V-17) : trois cases, lues « jj/mm/aaaa » comme l'ancien champ unique
    TMP_InputField _depotRappel, _depotDu, _depotRembourse, _depotEquilibre;
    TMP_InputField _texteTvaDebit;
    TMP_InputField _emailObjet, _emailCorps;
    bool _envoiEnCours;   // empêche un second clic de produire un second envoi
    string _numeroEmis;   // le numéro décidé par FactureEmission.Preparer pendant l'émission (revue 16c, D6-03)
    string NumeroDocument() => _numeroEmis ?? ComposedNumero();
    string _idGarde;      // Revue 17 (2c, décision du 06/11) : l'ID tapé, mis de côté pendant qu'un numéro repris occupe la ligne
    string _autoEcheance; // échéance proposée, suivie tant qu'elle n'est pas saisie à la main (revue 16c, D6-02)
    FactureEtat _ligneCiblee;   // la ligne du suivi cliquée, qui donne la clé de la révision (revue 16c, D4-05)
    bool _acheteurAutre;        // Revue 17 (D4-01, lot 6) : correction d'une facture d'un autre titulaire (cédant) : son acheteur, pas le réglage du type

    void SuivreEcheance()
    {
        if (_echeance == null || _echeance.text != _autoEcheance || !TryDate(_date.text, out var d)) return;
        _autoEcheance = d.AddDays(FacturationSuivi.EcheanceAutres(_loc)).ToString("dd/MM/yyyy");
        _echeance.text = _autoEcheance;
    }

    /// L'ancien dépôt : celui d'avant « Réviser » si la fiche a été révisée avant la facture (revue 16c, D6-08), sinon
    /// le dépôt en place.
    public static float AncienDepot(Locataire loc) => loc.depotPrecedent > 0f ? loc.depotPrecedent : loc.depotDeGarantie;

    /// Revue 17 (D6-18) : l'ancien dépôt proposé. Sur la correction d'une facture de révision (la ligne du suivi porte déjà sa
    /// facture), celui que cette facture avait imprimé (`f.provisionMontant`, écrit par SaveFromUI) : « Réviser » puis Finaliser ont
    /// effacé `depotPrecedent`, et le dépôt en place est déjà le nouveau (la rectificative sortait à 0 €, « aucun ajustement »).
    /// Sinon AncienDepot. Limite : `f` est partagé avec le dépôt initial et le décompte : la règle vaut pour la dernière révision
    /// facturée.
    public static float AncienPropose(Locataire loc, FactureInfo f, bool dejaFacturee)
        => dejaFacturee && f != null && f.saved && f.moisPeriode > 0 ? f.provisionMontant : AncienDepot(loc);

    /// Revue 17 (D6-18, décision du 09/11) : sans ligne du suivi, le bouton de la fiche vise la prochaine révision ; quand rien n'est à
    /// réviser (pas de « Réviser » fait, prochaine révision à venir), il refuse plutôt que de proposer un document à 0 € qui, envoyé,
    /// éteindrait l'alerte de l'an prochain. Null = ouverture permise (ligne du suivi, départ saisi, révision faite ou échue).
    public static string RefusOuverture(Locataire loc, FactureEtat ligne, DateTime aujourdhui)
    {
        if (loc == null || ligne != null || !string.IsNullOrEmpty(loc.dateSortieISO) || loc.depotPrecedent > 0f) return null;
        if (!FacturationSuivi.TryEcheance(loc.dateRevisionDepotISO, out var d) || aujourdhui.Date >= d.Date) return null;
        return $"Aucune révision du dépôt n'est en attente (prochaine révision le {d:dd/MM/yyyy}).\n"
             + "Pour réviser maintenant : carte Dépôt, « Réviser ».\nPour refaire la facture déjà émise : suivi, « Corriger » (« Refaire » si elle n'est pas partie).";   // D4-10
    }

    /// La ligne du suivi sous laquelle ranger le document. Révision : la ligne cliquée si c'en est une (D4-05 : la clé
    /// ne dépend plus d'une date qui bouge), sinon l'année de la révision appliquée dans la fiche avant la facture
    /// (D6-08), sinon celle de la prochaine révision.
    string CleSuivi()
    {
        if (_sortie) return DepartLocataire.CleDecompte;
        if (_initial) return FacturationSuivi.CleDepotInitial;
        if (_ligneCiblee != null && !string.IsNullOrEmpty(_ligneCiblee.key) && _ligneCiblee.key.StartsWith("depot-")) return _ligneCiblee.key;
        string dateRev = _loc.depotPrecedent > 0f && !string.IsNullOrEmpty(_loc.depotPrecedentRevisionISO)
            ? _loc.depotPrecedentRevisionISO : _loc.dateRevisionDepotISO;
        int revYear = DateTime.TryParse(dateRev, out var rv) ? rv.Year : (TryDate(_date.text, out var dtr) ? dtr.Year : DateTime.Today.Year);
        return $"depot-{revYear}";
    }
    TMP_Text _numeroPrefixe, _numeroAide;
    UIDropdown _ribDD, _enteteDD, _numeroFormatDD;
    Toggle _ttcToggle, _retard;
    UIDropdown _mentionTva;
    string _autoSomme;

    RawImage _previewImg;
    FacturePreviewViewer _viewer;
    Texture2D _previewTex;

    ReglageData R => ReglageService.Current;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        var rt = TryGetComponent(out RectTransform r) ? r : gameObject.AddComponent<RectTransform>();
        UIFactory.Stretch(rt);
        Build();
        gameObject.SetActive(false);
    }

    /// `ligne` = la ligne du suivi cliquée : « depot-initial » ouvre la facture du dépôt
    /// initial (rien de déjà versé), toute autre valeur la révision.
    public static void OpenDepot(LocatairePrefab fiche, FactureEtat ligne = null)
    {
        if (fiche == null) return;
        if (RefusOuverture(fiche.GetLocataire(), ligne, DateTime.Today) is string refus) { ConfirmDialog.Erreur(refus); return; }   // Revue 17 (D6-18)
        if (Instance == null)
        {
            var canvas = FindObjectOfType<Canvas>();
            if (canvas == null) return;
            var go = new GameObject("FactureDepotPanel", typeof(RectTransform));
            go.transform.SetParent(canvas.rootCanvas.transform, false);
            go.AddComponent<FactureDepotPanel>();
        }
        // Sur le cloud : le locataire est réservé tant que le panneau est ouvert (étape 4b). Revue 17 (D4-11, coutures) : son bâtiment
        // aussi, comme la régularisation et la refacturation : le décompte de sortie passe « Payé » les créances reprises, donc leurs
        // charges (bâtiment). Avant : si un collègue tenait le bâtiment, l'enregistrement était refusé APRÈS le départ de l'e-mail.
        var p = Instance;
        EcritureCloud.Reserver(EcritureCloud.Cibles(fiche, true), "dépôt", () =>
        {
            p._ligneCiblee = ligne;
            p._initial = ligne?.key == FacturationSuivi.CleDepotInitial;
            // Décompte de sortie : sa ligne du suivi, ou le bouton de la carte une fois le
            // départ saisi (la révision n'a plus lieu d'être : le dépôt sera rendu).
            p._sortie = ligne != null ? ligne.key == DepartLocataire.CleDecompte
                                      : !string.IsNullOrEmpty(fiche.GetLocataire()?.dateSortieISO);
            p.OpenFor(fiche);
        }, () => p != null && p.gameObject.activeSelf && p._fiche == fiche, () => { if (p != null) p.FermerDeForce(); });
    }

    // Dépôt initial (demandé à l'initialisation du dépôt) : on facture tout le dépôt,
    // rien n'est déjà versé, au format d'une facture simple (comme une refacturation) ;
    // sinon, le complément d'une révision, au format régularisation avec l'explication.
    bool _initial;
    readonly List<GameObject> _explication = new List<GameObject>();   // bloc explicatif (révision seulement)

    // Décompte de sortie (décisions du 01/10, règles dans DepartLocataire) : dépôt
    // détenu − retenues − créances reprises, en un document au format simple — AVOIR
    // si l'on rembourse. Sa carte remplace celle du dépôt.
    bool _sortie;
    GameObject _carteDepot, _carteSortie, _blocMentionS;
    TMP_InputField _depotDetenu, _texteTvaDebitS;
    UIDropdown _mentionTvaS;
    Transform _retenuesBox, _creancesBox;
    TMP_Text _tRetenues, _tCreances, _tDepotRendu, _tSolde;
    readonly List<(TMP_InputField lib, TMP_InputField ht, Toggle tva, GameObject row)> _retenues
        = new List<(TMP_InputField, TMP_InputField, Toggle, GameObject)>();
    readonly List<(FactureEtat rec, Toggle on)> _creances = new List<(FactureEtat, Toggle)>();

    void OpenFor(LocatairePrefab fiche)
    {
        _fiche = fiche;
        _loc = fiche.GetLocataire();
        _bat = fiche.batimentPrefabOrigin != null ? fiche.batimentPrefabOrigin.getBatiment() : null;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        ResetPreview();
        LoadIntoUI();
    }

    void ResetPreview()
    {
        if (_previewImg != null) { _previewImg.texture = null; _previewImg.color = new Color(1, 1, 1, 0); }
        if (_previewTex != null) { Destroy(_previewTex); _previewTex = null; }
        if (_previewHint != null) _previewHint.gameObject.SetActive(true);
        if (_viewer != null) _viewer.Fit();
    }

    public void Close() => gameObject.SetActive(false);
    void Retour() { if (!FactureEmission.RefuseFermeture(_envoiEnCours)) Close(); }   // revue 16c, D4-02
    // Revue 17 (D4-07, coutures) : fermeture venue du cloud (fiche libérée par un admin, reprise après une coupure, rechargement) : pendant
    // l'envoi, elle attend sa fin (EnvoyerPuisFinaliser). Avant : Close() arrêtait l'envoi entre l'e-mail et l'enregistrement.
    bool _fermerApresEnvoi;
    void FermerDeForce() { if (FactureEmission.RefuseFermeture(_envoiEnCours)) _fermerApresEnvoi = true; else Close(); }   // même message que « Retour »
    void OnDisable() { FactureEmission.NoterEnvoi(ref _envoiEnCours, false); _fermerApresEnvoi = false; }   // fermé pendant un envoi : pas bloqué ensuite
    void OnDestroy() { if (_previewTex != null) Destroy(_previewTex); }

    // ── Construction ───────────────────────────────────────────────────────────

    void Build()
    {
        gameObject.AddComponent<Image>().color = UITheme.Fond;

        var col = UIFactory.VBox(transform, 12, 24, 24, 14, 16, "Col");
        UIFactory.Stretch((RectTransform)col.transform);
        col.childForceExpandHeight = false;

        var header = UIFactory.HBox(col.transform, 12, false, "Header");
        UIFactory.LE(header.gameObject, minH: 52);
        var back = UIFactory.Button(header.transform, "←  Retour", UITheme.Carte, UITheme.TextePrincipal, 42, UITheme.Role.Bouton);
        UIFactory.Border(back.gameObject); UIFactory.LE(back.gameObject, prefW: 140, flexW: 0);
        back.onClick.AddListener(Retour);
        _titre = UIFactory.Text(header.transform, "Révision du dépôt", UITheme.Role.Page, UITheme.TextePrincipal, true);
        UIFactory.LE(_titre.gameObject, flexW: 1);

        var main = UIFactory.HBox(col.transform, 16, false, "Main");
        UIFactory.LE(main.gameObject, flexH: 1);
        main.childForceExpandHeight = true;

        var left = UIFactory.VBox(main.transform, 12, 0, 0, 0, 0, "Left");
        UIFactory.LE(left.gameObject, flexW: 42);
        left.childForceExpandHeight = false;

        var content = MakeScroll(left.transform);

        var d = UIFactory.Section(content, "Destinataire", CoVert, CoVertL);
        _nom = Labeled(d, "Nom");
        UIFactory.Text(d.transform, "Adresse", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _adresse = UIFactory.Input(d.transform, "Adresse (plusieurs lignes possibles)", 88, true);
        _siret = Labeled(d, "SIRET");

        // L'écran suit l'ordre du DOCUMENT IMPRIMÉ : en-tête, contenu, pied de
        // règlement. Dans chaque carte, le champ qui change à chaque facture précède
        // celui qui ne bouge qu'une fois par an (RIB, format du numéro). Même ordre
        // dans les quatre panneaux : seule la carte du type varie.

        // ── 1. En-tête du document ──
        var e = UIFactory.Section(content, "En-tête du document", CoBleu, CoBleuL);
        _date = ChampDate.Avec(e.transform, "Date");
        _date.onValueChanged.AddListener(_ => { RefreshNumero(); SuivreEcheance(); });
        _refInterne = Labeled(e, "Texte / N° interne (optionnel, en rouge au-dessus du n°)");
        _refInterne.onValueChanged.AddListener(_ => RefreshEntetePreview());
        UIFactory.Text(e.transform, "Format du n° de facture", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _numeroFormatDD = UIDropdown.Create(e.transform, NumFmtLabels, NumFmtIds, 1, _ => RefreshNumero());
        BuildNumeroRow(e);

        // ── 2. Contenu ──
        var c = UIFactory.Section(content, "Contenu", CoContenu, CoContenuL);
        UIFactory.Text(c.transform, "Texte de présentation (entête / paragraphe)", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _enteteDD = BuildEnteteDropdown(c.transform);
        UIFactory.Text(c.transform, "Aperçu (variables remplacées) :", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        var pv = UIFactory.Panel("Preview", c.transform, Color.white);
        UIFactory.Border(pv.gameObject);
        var pvv = pv.gameObject.AddComponent<VerticalLayoutGroup>();
        // Explicite : le defaut d'Unity est TRUE, et un groupe qui « veut s'etendre »
        // propage un flexibleHeight jusqu'en haut de la hierarchie — c'est ce qui
        // creusait 104 px de blanc dans la section Loyer.
        pvv.childForceExpandHeight = false;
        pvv.padding = new RectOffset(12, 12, 10, 10); pvv.childControlWidth = true; pvv.childControlHeight = true; pvv.childForceExpandWidth = true;
        pv.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        _entetePreview = UIFactory.Text(pvv.transform, "—", UITheme.Role.Donnee, UITheme.TextePrincipal);

        // ── Dépôt de garantie (contenu propre au type) ──
        var g = UIFactory.Section(content, "Dépôt de garantie", CoDepot, CoDepotL);
        _ttcToggle = UIFactory.Toggle(g.transform, "Locataire soumis à la TVA (loyer TTC)", true);
        _ttcToggle.onValueChanged.AddListener(_ => RefreshTotaux());
        _perLine = UIFactory.Text(g.transform, "—", UITheme.Role.Donnee, UITheme.TexteSecondaire);
        _nbPeriodes = Labeled(g, "Nombre de périodes de loyer");
        _nbPeriodes.contentType = TMP_InputField.ContentType.IntegerNumber;
        _nbPeriodes.onValueChanged.AddListener(_ => RefreshTotaux());
        _ancien = Labeled(g, "Dépôt de garantie déjà versé (€)");
        SaisieNumerique.Montant(_ancien);   // retour BN2 (04/11) : la virgule aussi
        _ancien.onValueChanged.AddListener(_ => RefreshTotaux());
        _tNouveau    = MontRow(g, "Nouveau dépôt de garantie");
        _tAncien     = MontRow(g, "Dépôt déjà versé");
        _tComplement = MontRow(g, "Complément à régler");

        // La mention s'imprime sous ces totaux, donc sa case vit ici — même règle que
        // sur les trois autres panneaux. Le tableau du dépôt reste sans ligne TVA ni
        // T.T.C. (`masquerTva`) : c'est la mention qui devient disponible, pas la TVA.
        _mentionTva = MentionTva.Creer(g.transform, out _texteTvaDebit);

        // Phrases du bloc explicatif imprimé sous le titre du document. Elles
        // appartiennent à CETTE facture, pas à l'entreprise — d'où leur place ici
        // plutôt que dans les Réglages. Trois variantes et non un texte unique :
        // la phrase imprimée dépend du sens de la dette, et ce choix-là reste au code.
        // (Masquées pour le dépôt initial : sa facture est au format simple, sans bloc.)
        int debutExplication = g.transform.childCount;
        UIFactory.Text(g.transform,
            "Explication imprimée sur le document — variables : {depot.termes} · {depot.nb} · "
            + "{depot.base} · {depot.montant}, plus les {loc.*}, {bat.*} et celles de la facture ({numero}, {echeance}…). « / » ouvre la liste. "
            + "HTML simple accepté (<b>gras</b>).",
            UITheme.Role.Aide, UITheme.TexteSecondaire);

        UIFactory.Text(g.transform, "Rappel du montant requis", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        // Revue 17 (D6-08) : les {depot.*} ne sont proposés que dans ces quatre phrases, les seules qui les remplacent.
        _depotRappel = UIFactory.Input(g.transform, "Je vous rappelle qu'il doit correspondre à…", 70, true);
        SlashAutocomplete.Attach(_depotRappel, "Explication dépôt");

        UIFactory.Text(g.transform, "Le locataire nous doit un complément", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _depotDu = UIFactory.Input(g.transform, "…vous nous devez…", 70, true);
        SlashAutocomplete.Attach(_depotDu, "Explication dépôt");

        UIFactory.Text(g.transform, "Nous devons un remboursement au locataire", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _depotRembourse = UIFactory.Input(g.transform, "…nous vous devons…", 70, true);
        SlashAutocomplete.Attach(_depotRembourse, "Explication dépôt");

        UIFactory.Text(g.transform, "Dépôt déjà au bon montant (rien à régler)", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _depotEquilibre = UIFactory.Input(g.transform, "…aucun ajustement n'est nécessaire.", 70, true);
        SlashAutocomplete.Attach(_depotEquilibre, "Explication dépôt");
        for (int i = debutExplication; i < g.transform.childCount; i++) _explication.Add(g.transform.GetChild(i).gameObject);
        _carteDepot = g.transform.parent.gameObject;

        // ── Décompte de sortie (remplace la carte du dépôt en mode sortie) ──
        var s = UIFactory.Section(content, "Décompte de sortie", CoDepot, CoDepotL);
        _carteSortie = s.transform.parent.gameObject;
        _depotDetenu = Labeled(s, "Dépôt de garantie détenu (€)");
        SaisieNumerique.Montant(_depotDetenu);   // retour BN2 (04/11) : la virgule aussi
        _depotDetenu.onValueChanged.AddListener(_ => RefreshTotaux());

        UIFactory.Text(s.transform, "Retenues (remise en état, réparations…) — montant HT, TVA si cochée",
            UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _retenuesBox = UIFactory.VBox(s.transform, 6, 0, 0, 0, 0, "Retenues").transform;
        var plus = UIFactory.Button(s.transform, "+ Ajouter une retenue", UITheme.Carte, UITheme.TextePrincipal, 36, UITheme.Role.Action, false);
        UIFactory.Border(plus.gameObject);
        plus.onClick.AddListener(() => { AjouterRetenue(new RetenueSortie()); RefreshTotaux(); });

        UIFactory.Text(s.transform, "Sommes dues reprises — cochées : soldées par le dépôt (passent « Payé » à l'émission)",
            UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _creancesBox = UIFactory.VBox(s.transform, 4, 0, 0, 0, 0, "Creances").transform;

        _tRetenues   = MontRow(s, "Retenues");
        _tCreances   = MontRow(s, "Sommes dues reprises");
        _tDepotRendu = MontRow(s, "Dépôt de garantie");
        _tSolde      = MontRow(s, "Solde");
        // Mention TVA : seulement si une retenue est soumise (sinon le PDF n'en dit rien).
        _blocMentionS = UIFactory.VBox(s.transform, 6, name: "MentionTvaSortie").gameObject;
        _mentionTvaS = MentionTva.Creer(_blocMentionS.transform, out _texteTvaDebitS);

        // ── 3. Règlement (pied du document) ──
        // L'échéance, la phrase qu'elle alimente et le RIB sont voisins : le lien se
        // voit, d'où la mention « (défaut de la phrase de règlement) » retirée du
        // libellé de l'échéance — elle ne servait qu'à compenser l'éloignement.
        var p = UIFactory.Section(content, "Règlement", CoReglement, CoReglementL);
        _echeance = ChampDate.Avec(p.transform, "Date d'échéance");
        _echeance.onValueChanged.AddListener(_ => { RefreshSommeDefault(); RefreshEntetePreview(); });   // coutures (10/11) : l'aperçu de l'entête suit l'échéance ({echeance})
        _sommePhrase = Labeled(p, "Phrase de règlement (bas de facture, ex. « Valeur en votre aimable règlement »)");
        SlashAutocomplete.Attach(_sommePhrase);
        UIFactory.Text(p.transform, "RIB de l'entreprise", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _ribDD = BuildRibDropdown(p.transform);
        _retard = UIFactory.Toggle(p.transform, "Ajouter la phrase de retard / pénalités de paiement", true);

        var o = UIFactory.Section(content, "Options & envoi", CoVert, CoVertL);
        _modeInfo = UIFactory.Text(o.transform, "", UITheme.Role.Donnee, UITheme.TexteSecondaire);

        // Message d'accompagnement. Il appartient bien à l'envoi, donc à cette carte.
        UIFactory.Text(o.transform, "Objet du message", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _emailObjet = UIFactory.Input(o.transform, EmailService.ObjetDefaut);
        SlashAutocomplete.Attach(_emailObjet);
        UIFactory.Text(o.transform, "Corps du message", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _emailCorps = UIFactory.Input(o.transform, EmailService.CorpsDefaut, 110, true);
        SlashAutocomplete.Attach(_emailCorps);
        UIFactory.Text(o.transform,
            "« / » ouvre la liste des variables. La facture est jointe en PDF automatiquement.",
            UITheme.Role.Aide, UITheme.TexteSecondaire);
        _emailEnvoi = Labeled(o, "E-mail d'envoi");
        UIFactory.Text(o.transform,
            "Note : cette facture ne modifie pas le montant du dépôt (pour le changer : carte Dépôt, « Réviser »). Rien n'est émis pour l'instant.",   // revue visuelle (V-44) : le vrai nom du bouton
            UITheme.Role.Aide, UITheme.Alerte);

        var gen = UIFactory.Button(left.transform, "Générer facture", UITheme.Primaire, Color.white, 46, UITheme.Role.Bouton);
        UIFactory.LE(gen.gameObject, minH: 56, flexH: 0);
        gen.onClick.AddListener(GenererApercu);

        var right = UIFactory.VBox(main.transform, 12, 0, 0, 0, 0, "Right");
        UIFactory.LE(right.gameObject, flexW: 58);
        right.childForceExpandHeight = false;
        UIFactory.Text(right.transform, "Facture générée", UITheme.Role.Section, UITheme.TextePrincipal, true);

        var backdrop = UIFactory.Panel("PvBackdrop", right.transform, UITheme.Hex("#D2D0CB"));
        UIFactory.Border(backdrop.gameObject);
        UIFactory.LE(backdrop.gameObject, flexH: 1);
        var backRT = (RectTransform)backdrop.transform;
        backRT.pivot = new Vector2(.5f, .5f);
        backdrop.gameObject.AddComponent<RectMask2D>();

        _previewHint = UIFactory.Text(backdrop.transform,
            "Cliquez sur « Générer facture »\npour afficher l'aperçu ici.", UITheme.Role.Aide, UITheme.TexteSecondaire, false,   // revue visuelle du 16/11 (V-21) : vouvoiement
            TextAlignmentOptions.Center);
        _previewHint.raycastTarget = false;
        var hintRT = (RectTransform)_previewHint.transform;
        hintRT.anchorMin = new Vector2(.1f, .4f); hintRT.anchorMax = new Vector2(.9f, .6f);
        hintRT.offsetMin = Vector2.zero; hintRT.offsetMax = Vector2.zero;

        var sheet = UIFactory.Rect("Sheet", backdrop.transform);
        sheet.anchorMin = sheet.anchorMax = sheet.pivot = new Vector2(.5f, .5f);
        _previewImg = sheet.gameObject.AddComponent<RawImage>();
        _previewImg.color = new Color(1, 1, 1, 0);
        _previewImg.raycastTarget = false;
        _viewer = backdrop.gameObject.AddComponent<FacturePreviewViewer>();
        _viewer.Init(backRT, sheet);

        var zbar = UIFactory.HBox(backdrop.transform, 6, false, "ZoomBar");
        var zbarRT = (RectTransform)zbar.transform;
        zbarRT.anchorMin = zbarRT.anchorMax = new Vector2(1, 1); zbarRT.pivot = new Vector2(1, 1);
        zbarRT.anchoredPosition = new Vector2(-10, -10);
        // Revue 17 (B-03, lot F) : la barre prend la largeur de ses boutons (sans taille, elle serrait « Ajuster » sur trois lignes).
        var zfit = zbar.gameObject.AddComponent<ContentSizeFitter>();
        zfit.horizontalFit = zfit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ZoomBtn(zbar.transform, "−", () => _viewer.ZoomBy(1f / 1.25f));
        ZoomBtn(zbar.transform, "Ajuster", () => _viewer.Fit(), 84);
        ZoomBtn(zbar.transform, "+", () => _viewer.ZoomBy(1.25f));

        var save = UIFactory.Button(right.transform, "Sauvegarder et envoyer", UITheme.Hex("#854F0B"), Color.white, 46, UITheme.Role.Bouton);
        UIFactory.LE(save.gameObject, minH: 56, flexH: 0);
        _btnSauver = save;
        save.onClick.AddListener(SauvegarderEtEnvoyer);
    }

    // ── Chargement ─────────────────────────────────────────────────────────────

    void LoadIntoUI()
    {
        if (_loc == null) return;
        var f = _loc.factureDepot;

        // (le titre, avec le nom du locataire, est posé par RefreshNumero, plus bas : Revue 17, D4-10)
        foreach (var go in _explication) go.SetActive(!_initial);
        _carteDepot.SetActive(!_sortie);
        _carteSortie.SetActive(_sortie);
        if (_sortie) ChargerSortie(f);

        _nom.text     = !string.IsNullOrEmpty(f?.destNom)     ? f.destNom     : (_loc.Name ?? "");
        _adresse.text = !string.IsNullOrEmpty(f?.destAdresse) ? f.destAdresse : (_loc.adresseLocataire ?? "");
        _siret.text   = !string.IsNullOrEmpty(f?.destSiret)   ? f.destSiret   : (_loc.siretNumber ?? "");
        // Revue 17 (D4-01, lot 6) : la correction d'une facture d'un autre titulaire (un cédant) reprend son acheteur et son adresse
        // d'envoi, gardés sur la ligne et sa cession ; le réglage du type et la fiche sont passés au cessionnaire.
        var acheteur = Cessions.AcheteurDe(_loc, _ligneCiblee);
        _acheteurAutre = acheteur != null;
        if (_acheteurAutre) { _nom.text = acheteur[0] ?? ""; _siret.text = acheteur[1] ?? ""; _adresse.text = acheteur[2] ?? ""; }

        _ribDD.SetOptions(
            R.ribs.Select(r => string.IsNullOrWhiteSpace(r.name) ? "(RIB)" : r.name).ToList(),
            R.ribs.Select(r => r.id).ToList(), f?.ribId);
        // Décision du 24/11 (cas BV14) : le décompte de sortie propose le modèle à son nom (« sortie », « décompte », « restitution »),
        // sinon aucun texte (choix « — » en tête de liste) ; déjà émis, il garde le sien. Avant : le modèle mémorisé ou proposé pour la
        // révision du dépôt, dont l'objet (« Révision du dépôt de garantie … ») s'imprimait sur le décompte.
        var nomsEntetes = R.entetes.Select(e => string.IsNullOrWhiteSpace(e.nom) ? "(entête)" : e.nom).ToList();
        var idsEntetes = R.entetes.Select(e => e.id).ToList();
        if (_sortie) { nomsEntetes.Insert(0, "— (aucun texte)"); idsEntetes.Insert(0, ""); }
        _enteteDD.SetOptions(nomsEntetes, idsEntetes,
            !_sortie ? ReglageService.EnteteChoisi(f?.enteteId, "Depot")
            : FacturationSuivi.EstDejaEmise(_loc, DepartLocataire.CleDecompte, out _) ? f?.enteteId : ReglageService.EnteteDefautId("Sortie"));

        DateTime now = DateTime.Today;
        // Revue 16c (D6-02) : la date d'aujourd'hui et une échéance à 30 jours qui suit la date tant qu'elle n'est pas
        // saisie à la main — et non celles de la facture précédente du même type (PDF daté de février en juin, « Impayé »
        // dès l'envoi).
        _numeroEmis = null;
        _date.text = now.ToString("dd/MM/yyyy");
        _autoEcheance = now.AddDays(FacturationSuivi.EcheanceAutres(_loc)).ToString("dd/MM/yyyy");
        _echeance.text = _autoEcheance;
        // Décompte : échéance = date limite de restitution (celle d'une révision ne vaut pas).
        if (_sortie && DepartLocataire.EcheanceRestitution(_loc, out var er)
            && !FacturationSuivi.EstDejaEmise(_loc, DepartLocataire.CleDecompte, out _))
            _echeance.text = er.ToString("dd/MM/yyyy");
        _autoSomme = DefaultSomme();
        // Revue 17 (06/11) : une phrase d'usine mémorisée (ancienne date) cède la place à celle de cette facture.
        _sommePhrase.text = string.IsNullOrEmpty(f?.sommePhrase) || FactureEmission.EstPhraseUsine(f.sommePhrase) ? _autoSomme : f.sommePhrase;

        // Pré-remplies avec le texte d'usine quand la facture n'a rien : l'utilisatrice
        // doit voir la phrase réellement imprimée et la retoucher sur place, pas
        // deviner ce qu'un champ vide produira.
        _depotRappel.text    = ExplicationDepot.Ou(f?.depotRappel,    ExplicationDepot.RappelDefaut);
        _depotDu.text        = ExplicationDepot.Ou(f?.depotDu,        ExplicationDepot.DuDefaut);
        _depotRembourse.text = ExplicationDepot.Ou(f?.depotRembourse, ExplicationDepot.RembourseDefaut);
        _depotEquilibre.text = ExplicationDepot.Ou(f?.depotEquilibre, ExplicationDepot.EquilibreDefaut);

        string fmt = f != null && !string.IsNullOrEmpty(f.numeroFormat) ? f.numeroFormat : "AMN";
        _numeroFormatDD.SetOptions(NumFmtLabels, NumFmtIds, fmt);
        _refInterne.text = f?.refInterne ?? "";

        // Dépôt : base TTC/HT, ancien montant, nb de périodes (dérivé du dépôt actuel).
        _ttcToggle.isOn = Tva.Soumis(_loc) && _loc.depotSurTTC;   // Revue 17 (D6-06) : base TTC seulement pour un bail soumis
        _ttcToggle.gameObject.SetActive(Tva.Soumis(_loc));
        _ancien.text = (_initial ? 0f : AncienPropose(_loc, f, FacturationSuivi.AFacture(_loc, CleSuivi(), out _))).ToString("0.00", CultureInfo.InvariantCulture);   // D6-08, D6-18
        float per = CurrentPeriode();
        int nb = per > 0f ? Mathf.Max(1, Mathf.RoundToInt(_loc.depotDeGarantie / per)) : 1;
        // Le nombre mémorisé est celui de la dernière facture de révision. Le dépôt
        // initial, lui, facture le dépôt tel qu'initialisé : on le déduit du montant.
        if (!_initial && f != null && f.moisPeriode > 0) nb = f.moisPeriode;
        _nbPeriodes.text = nb.ToString();

        _idGarde = null;   // Revue 17 (2c) : rien de mis de côté d'une ouverture précédente
        _numeroId.text = f != null && !string.IsNullOrEmpty(f.numeroId) ? f.numeroId : "";
        RefreshNumero();

        // Revue 17 (D6-23, coutures ; décision du 09/11) : le dépôt (initial, révision) n'a pas de TVA : « Aucune mention » d'office tant que
        // rien n'est mémorisé pour ce type ; il ne suit pas le réglage d'entreprise « Mention TVA par défaut ». Avant : « débits » d'office.
        MentionTva.Charger(_mentionTva, _texteTvaDebit, f, MentionTva.Aucune);
        // Le décompte de sortie, lui, peut porter de la TVA (retenues soumises) : un décompte neuf propose la mention de l'entreprise,
        // pas le « Aucune mention » gardé par le dépôt (même FactureInfo) ; la correction d'un décompte émis relit la sienne.
        MentionTva.Charger(_mentionTvaS, _texteTvaDebitS, _sortie && FacturationSuivi.EstDejaEmise(_loc, DepartLocataire.CleDecompte, out _) ? f : null);
        // Revue 17 (D6-06) : bail exonéré : pas de mention TVA (comme les trois autres formulaires, ChargerTva).
        if (_mentionTva != null) UIFactory.MontrerAvecLibelle(_mentionTva.gameObject, Tva.Soumis(_loc));
        if (_texteTvaDebit != null && !Tva.Soumis(_loc)) _texteTvaDebit.transform.parent.gameObject.SetActive(false);
        _retard.isOn = f?.ajouterRetard ?? true;
        // Revue 17 (D6-03) : pénalités et indemnité de 40 € obligatoires pour un locataire professionnel (SIRET).
        bool obligatoire = FactureElectronique.Professionnel(_loc, _siret.text);
        if (obligatoire) _retard.isOn = true;
        _retard.interactable = !obligatoire;
        _emailEnvoi.text = _acheteurAutre ? (acheteur[3] ?? "") : !string.IsNullOrEmpty(f?.emailDest) ? f.emailDest : (_loc.emailLocataire ?? "");   // lot 6
        _emailObjet.text = EmailService.ObjetFacture(f?.emailObjet);
        _emailCorps.text = EmailService.CorpsFacture(f?.emailCorps);
        _modeInfo.text = LibelleEnvoi(0f);   // mode Pennylane retiré (02/11) ; le décompte de sortie le précise dans RefreshTotaux (D5-18)

        RefreshTotaux();
        RefreshEntetePreview();
    }

    // ── Décompte de sortie ─────────────────────────────────────────────────────

    void ChargerSortie(FactureInfo f)
    {
        // Déjà émis (correction) : on reprend ce qu'il contenait ; sinon tout est neuf —
        // le dépôt de la fiche, aucune retenue, toutes les sommes dues cochées.
        bool correction = FacturationSuivi.EstDejaEmise(_loc, DepartLocataire.CleDecompte, out _);
        _depotDetenu.text = (correction && f != null && f.depotDetenu > 0f ? f.depotDetenu : _loc.depotDeGarantie)
            .ToString("0.00", CultureInfo.InvariantCulture);

        foreach (var r in _retenues) Destroy(r.row);
        _retenues.Clear();
        if (correction && f?.retenuesSortie != null)
            foreach (var r in f.retenuesSortie) AjouterRetenue(r);

        foreach (Transform c in _creancesBox) Destroy(c.gameObject);
        _creances.Clear();
        var reprises = correction ? f?.creancesReprises : null;
        var proposees = DepartLocataire.CreancesProposees(_loc, reprises);
        if (proposees.Count == 0)
            UIFactory.Text(_creancesBox, "Aucune somme due.", UITheme.Role.Donnee, UITheme.TexteSecondaire);
        foreach (var c in proposees)
        {
            string label = $"{(string.IsNullOrEmpty(c.numero) ? "" : c.numero + " · ")}{c.libelle} · {N2(c.montant)} €";
            var t = UIFactory.Toggle(_creancesBox, label, reprises == null || reprises.Contains(c.key));
            t.onValueChanged.AddListener(_ => RefreshTotaux());
            _creances.Add((c, t));
        }
    }

    void AjouterRetenue(RetenueSortie r)
    {
        var row = UIFactory.HBox(_retenuesBox, 8, false, "Retenue");
        UIFactory.LE(row.gameObject, minH: 40);
        var lib = UIFactory.Input(row.transform, "Libellé (ex. réparation porte)");
        UIFactory.LE(lib.gameObject, flexW: 3, minH: 40);
        lib.text = r.libelle ?? "";
        var ht = UIFactory.Input(row.transform, "HT €");
        SaisieNumerique.Montant(ht);   // retour BN2 (04/11) : la virgule aussi
        UIFactory.LE(ht.gameObject, flexW: 1, minH: 40);
        ht.text = r.ht != 0f ? r.ht.ToString("0.00", CultureInfo.InvariantCulture) : "";
        ht.onValueChanged.AddListener(_ => RefreshTotaux());
        var tva = UIFactory.Toggle(row.transform, $"TVA {Montants.F(Tva.Taux(_loc), "0.##")} %", r.tva && Tva.Soumis(_loc));   // Revue 17 (D6-06) : au taux du bail
        tva.gameObject.SetActive(Tva.Soumis(_loc));
        tva.onValueChanged.AddListener(_ => RefreshTotaux());
        var moins = UIFactory.Button(row.transform, "−", UITheme.Carte, UITheme.TextePrincipal, 36, UITheme.Role.Action, false);
        UIFactory.Border(moins.gameObject);
        UIFactory.LE(moins.gameObject, prefW: 40, flexW: 0);
        var entree = (lib, ht, tva, row.gameObject);
        moins.onClick.AddListener(() => { _retenues.Remove(entree); Destroy(row.gameObject); RefreshTotaux(); });
        _retenues.Add(entree);
    }

    List<RetenueSortie> RetenuesSaisies()
        => _retenues.Select(r => new RetenueSortie { libelle = r.lib.text, ht = ParseF(r.ht.text), tva = r.tva.isOn }).ToList();

    List<FactureEtat> CreancesCochees() => _creances.Where(c => c.on.isOn).Select(c => c.rec).ToList();

    DepartLocataire.Decompte DecompteSaisi()
        => DepartLocataire.Calculer(ParseF(_depotDetenu.text), RetenuesSaisies(), CreancesCochees(), Tva.Taux(_loc));   // Revue 17 (D6-06)

    /// Ce que le document réclame (négatif = remboursement), selon le mode.
    float Solde() => _sortie ? DecompteSaisi().ttc : Nouveau() - ParseF(_ancien.text);

    // ── Calculs dépôt ──────────────────────────────────────────────────────────

    float CurrentPeriode()
    {
        return Tva.PeriodeDepot(_loc, _ttcToggle != null && _ttcToggle.isOn);   // Revue 17 (D6-06) : la même base que la fiche
    }

    float Nouveau()
    {
        int nb = 0; int.TryParse((_nbPeriodes.text ?? "").Trim(), out nb);
        return CurrentPeriode() * Mathf.Max(0, nb);
    }

    void RefreshTotaux()
    {
        if (_sortie && _tSolde != null)
        {
            var d = DecompteSaisi();
            _tRetenues.text   = $"{N2(d.retenuesHT)} €" + (d.tva > 0f ? $" HT  (+ TVA {N2(d.tva)} €)" : "");
            _blocMentionS.SetActive(d.tva > 0f);
            if (_modeInfo != null) _modeInfo.text = LibelleEnvoi(d.tva);   // Revue 17 (D5-18, coutures) : avec une retenue soumise, plus « sans TVA »
            _tCreances.text   = $"{N2(d.creances)} €";
            _tDepotRendu.text = $"{N2(-ParseF(_depotDetenu.text))} €";
            _tSolde.text = d.ttc < -0.005f ? $"{N2(d.ttc)} €  — à rembourser au locataire (avoir)"
                         : d.ttc > 0.005f ? $"{N2(d.ttc)} €  — dû par le locataire (facture)" : "0,00 €  — rien à régler";
            RefreshSommeDefault();
            RefreshEntetePreview();
            return;
        }
        float per = CurrentPeriode();
        _perLine.text = $"Loyer : {Montants.F(per, "0.00")} € / période {(_ttcToggle != null && _ttcToggle.isOn ? "TTC" : "HT")}";
        float nouveau = Cents(Nouveau()), ancien = Cents(ParseF(_ancien.text));
        float complement = Cents(nouveau - ancien);
        _tNouveau.text    = $"{N2(nouveau)} €";
        _tAncien.text     = $"{N2(ancien)} €";
        _tComplement.text = $"{N2(complement)} €";

        // Nouveau dépôt inférieur à l'ancien : c'est un remboursement au locataire,
        // donc un avoir — pas une facture de complément.
        if (complement < 0f)
            _tComplement.text = $"{N2(complement)} €  — remboursement (avoir)";   // pas de « ⚠ » : absent de la police

        RefreshSommeDefault();   // le solde vient de changer : la phrase doit suivre son signe
        RefreshEntetePreview();
    }

    /// Revue 17 (D5-18, coutures) : la ligne « Envoi » du formulaire. Un dépôt, une révision ou un décompte sans retenue soumise n'ont
    /// pas de TVA. Un décompte de sortie dont une retenue est soumise (`tvaDecompte` > 0) en porte : il part quand même par e-mail
    /// seul (le décompte n'a pas de facture électronique : décision à prendre), et la ligne ne dit plus « sans TVA ».
    public static string LibelleEnvoi(float tvaDecompte) => tvaDecompte > 0.005f
        ? "Envoi : e-mail seulement (ce décompte porte de la TVA sur ses retenues, mais un décompte de sortie ne part pas en facture électronique)."
        : "Envoi : e-mail (le dépôt de garantie, sans TVA, ne passe pas par la plateforme).";

    /// Arrondi au centime — évite les dérives de `float` sur les montants.
    static float Cents(float v) => Tva.Cents(v);   // Revue 17 (D5-03) : décimal, « au plus loin », comme le XML

    // ── Numéro / phrase / aperçu entête ────────────────────────────────────────

    /// Phrase proposée par défaut. Elle suit le SIGNE du solde : sinon le champ
    /// afficherait « SOMME À NOUS RÉGLER » pendant que le PDF imprimerait
    /// « SOMME QUI VOUS SERA REMBOURSÉE » — l'écran mentirait sur ce qui est émis.
    /// `FactureEmission.PhraseSomme` reste le filet de sécurité à la génération.
    string DefaultSomme()
    {
        if (Solde() < -0.005f) return "SOMME QUI VOUS SERA REMBOURSÉE";

        DateTime ech = TryDate(_echeance != null ? _echeance.text : "", out var ed) ? ed : DateTime.Today;
        return "SOMME À NOUS RÉGLER LE " + ech.ToString("d MMMM yyyy", FacturePdfService.FrCulture);
    }

    void RefreshSommeDefault()
    {
        string def = DefaultSomme();
        if (_sommePhrase != null && _sommePhrase.text == _autoSomme) _sommePhrase.text = def;
        _autoSomme = def;
    }

    // Revue 17 (2c, décision du 06/11) : ce document a déjà son numéro (CleSuivi, comme à l'émission) : la ligne montre, grisé,
    // celui que l'émission imprimera (le même, ou « … corrigée(X) » s'il est parti), et l'ID n'est plus modifiable.
    // Un numéro décidé par une émission finie ou abandonnée ne vaut plus : l'aperçu et l'entête suivent la ligne.
    void RefreshNumero()
    {
        if (_loc == null) return;
        _numeroEmis = null;
        DateTime d = TryDate(_date != null ? _date.text : "", out var dd) ? dd : DateTime.Today;
        string fmt = _numeroFormatDD != null ? _numeroFormatDD.SelectedId : "AMN";
        string repris = FactureEmission.NumeroRepris(_loc, CleSuivi());
        if (_numeroPrefixe != null && _numeroId != null)
            FactureEmission.AfficherNumero(_numeroAide, _numeroPrefixe, _numeroId, repris, NumeroPrefixe(fmt, d), _loc.factureSeq,
                                           "N° de facture — repris : cette facture a déjà ce numéro", ref _idGarde);
        // Revue 17 (D4-10, coutures) : le titre annonce la correction, comme le loyer (la règle de l'émission : SeraUneCorrection).
        // Avant : rien ne disait qu'une « corrigée(X) » allait partir.
        if (_titre != null)
            _titre.text = $"{(_sortie ? "Décompte de sortie" : _initial ? "Dépôt de garantie" : "Révision du dépôt")}"
                        + $"{(FactureEmission.SeraUneCorrection(_loc, CleSuivi()) ? " (correction)" : "")} · {_loc.Name ?? ""}";
        FactureEmission.NommerBouton(_btnSauver, FactureEmission.SeraUneCorrection(_loc, CleSuivi()));   // décision du 11/11
        RefreshEntetePreview();
    }

    static string NumeroPrefixe(string fmt, DateTime d) => FactureNumerotation.Prefixe(fmt, d);

    string ComposedNumero()
    {
        string pfx = _numeroPrefixe != null ? _numeroPrefixe.text : "";
        string id = _numeroId != null ? (_numeroId.text ?? "").Trim() : "";
        return pfx + id;
    }

    void RefreshEntetePreview()
    {
        if (_entetePreview == null) return;
        var ent = ReglageService.GetEntete(_enteteDD?.SelectedId);
        _entetePreview.text = ent == null || string.IsNullOrEmpty(ent.texte)
            ? "—" : FactureVarResolver.Resolve(ent.texte, _loc, _bat, BuildContext());
    }

    FactureContext BuildContext()
    {
        float c = Solde();
        // Revue 17 (D4-08, coutures) : la TVA des retenues soumises d'un décompte de sortie (avant : 0 € dans l'e-mail) ; un dépôt n'en a pas.
        float tva = _sortie ? DecompteSaisi().tva : 0f;
        DateTime d = TryDate(_date.text, out var dd) ? dd : DateTime.Today;
        return new FactureContext
        {
            date = d,
            periode = _sortie ? "décompte de sortie" : "dépôt de garantie",
            numero = NumeroDocument(),
            loyerHT = c - tva, tva = tva, ttc = c,
            // Revue 17 (D6-08) : {echeance} remplie, comme à l'envoi au lancement (avant : vide dans l'e-mail et le PDF).
            echeance = TryDate(_echeance != null ? _echeance.text : "", out var e) ? e.ToString("dd/MM/yyyy") : "",
        };
    }

    // ── Données PDF (réutilise le rendu régularisation, sans page 2 ni TVA) ─────

    FacturePdfService.RegulData BuildData()
    {
        var ctx = BuildContext();
        var rib = ReglageService.GetRib(_ribDD?.SelectedId);
        var ent = ReglageService.GetEntete(_enteteDD?.SelectedId);
        string entResolved = ent != null ? FactureVarResolver.Resolve(ent.texte, _loc, _bat, ctx) : "";
        var foot = (R.basDePage ?? "").Replace("\r", "").Split('\n');
        float nouveau = Nouveau(), ancien = ParseF(_ancien.text), complement = nouveau - ancien;
        int.TryParse((_nbPeriodes.text ?? "").Trim(), out int nbTermes);

        return new FacturePdfService.RegulData
        {
            clientNom = _nom.text,
            clientAdresseHtml = FacturePdfService.AdresseHtml(_adresse.text),
            clientSiret = _siret.text,
            refInterne = _refInterne.text,
            dateStr = ctx.date.ToString("d MMMM yyyy", FacturePdfService.FrCulture),
            numero = NumeroDocument(),
            subtitle = _initial ? "Dépôt de garantie" : "Révision du dépôt de garantie",
            bodyHtml = FacturePdfService.BodyHtml(entResolved),
            // Explication du calcul : indice de référence → nouvel indice → nouveau
            // loyer, puis la règle des N termes qui donne le dépôt. Revue 17 (D6-08) : ses phrases reçoivent
            // le contexte de cette facture ({numero}, {date}, {echeance} : avant, vides).
            explicationHtml = ExplicationDepot.Html(_loc, Mathf.Max(1, nbTermes), complement, ctx.date, _bat, _loc.factureDepot,
                                                    _ttcToggle != null && _ttcToggle.isOn, ctx),   // D6-05 : la base de la case
            charges = new List<FacturePdfService.RegulLigne>(),   // pas de page 2
            totalCharges = nouveau, provisions = ancien, soldeHT = complement,
            tva = 0f, ttc = complement,
            labelTotal = _initial ? "Dépôt de garantie" : "Nouveau dépôt de garantie",
            labelProvisions = "Dépôt de garantie déjà versé",
            // « Complément à régler » serait faux quand c'est nous qui remboursons.
            labelSolde = FactureEmission.LibelleSolde(complement, _initial ? "Montant à régler" : "Complément à régler"),
            masquerTva = true,
            tvaDebit = Tva.Soumis(_loc) && MentionTva.Imprimee(_mentionTva), retard = _retard.isOn,
            texteTvaDebit = FactureVarResolver.Resolve(MentionTva.Phrase(_mentionTva, _texteTvaDebit), _loc, _bat, ctx),
            // Résolue APRÈS PhraseSomme : celle-ci peut substituer sa propre phrase
            // selon le signe du complément, et cette phrase-là doit être résolue aussi.
            sommePhrase = FactureVarResolver.Resolve(
                FactureEmission.PhraseSomme(_sommePhrase.text, complement), _loc, _bat, ctx),
            ribTitulaire = rib?.titulaire, ribDomiciliation = rib?.domiciliation,
            ribNum = rib?.rib, ribIban = rib?.iban, ribBic = rib?.bic,
            legal = R.phraseRetard, escompte = R.phraseEscompte,
            foot1 = foot.Length > 0 ? foot[0] : "",
            foot2 = foot.Length > 1 ? foot[1] : "",
        };
    }

    string FactureDir() => DossiersDonnees.DossierFactures(
        _fiche.batimentPrefabOrigin.getName(), _loc.Name);

    // Dépôt initial : facture au format SIMPLE, celui d'une refacturation (demande du
    // 30/09) — une ligne « Dépôt de garantie », sans TVA : un dépôt n'y est pas soumis.
    FacturePdfService.Data BuildDataInitial()
    {
        var ctx = BuildContext();
        var rib = ReglageService.GetRib(_ribDD?.SelectedId);
        var ent = ReglageService.GetEntete(_enteteDD?.SelectedId);
        string entResolved = ent != null ? FactureVarResolver.Resolve(ent.texte, _loc, _bat, ctx) : "";
        var foot = (R.basDePage ?? "").Replace("\r", "").Split('\n');
        float montant = Cents(Nouveau());
        int.TryParse((_nbPeriodes.text ?? "").Trim(), out int nb);
        string baseLoyer = _ttcToggle != null && _ttcToggle.isOn ? "TTC" : "HT";

        return new FacturePdfService.Data
        {
            clientNom = _nom.text,
            clientAdresseHtml = FacturePdfService.AdresseHtml(_adresse.text),
            clientSiret = _siret.text,
            refInterne = _refInterne.text,
            ligneLabel = $"Dépôt de garantie — {nb} terme{(nb > 1 ? "s" : "")} de loyer {baseLoyer}",
            dateStr = ctx.date.ToString("d MMMM yyyy", FacturePdfService.FrCulture),
            numero = NumeroDocument(),
            subtitle = "Dépôt de garantie",
            bodyHtml = FacturePdfService.BodyHtml(entResolved),
            totalPeriode = montant, provision = 0f, totalHT = montant, tva = 0f, ttc = montant,
            // Un dépôt n'est pas soumis à la TVA : aucune ligne de TVA, un seul « Total »
            // (demande du 02/10 ; avant : « TVA — dépôt de garantie non soumis 0,00 »).
            masquerTva = true,
            tvaDebit = Tva.Soumis(_loc) && MentionTva.Imprimee(_mentionTva), retard = _retard.isOn,
            sommePhrase = FactureVarResolver.Resolve(_sommePhrase.text, _loc, _bat, ctx),
            texteTvaDebit = FactureVarResolver.Resolve(MentionTva.Phrase(_mentionTva, _texteTvaDebit), _loc, _bat, ctx),
            ribTitulaire = rib?.titulaire, ribDomiciliation = rib?.domiciliation,
            ribNum = rib?.rib, ribIban = rib?.iban, ribBic = rib?.bic,
            legal = R.phraseRetard, escompte = R.phraseEscompte,
            foot1 = foot.Length > 0 ? foot[0] : "",
            foot2 = foot.Length > 1 ? foot[1] : "",
        };
    }

    // Décompte de sortie : même format simple, une ligne par élément — le dépôt rendu
    // (négatif), puis retenues et sommes reprises. Titre AVOIR si l'on rembourse.
    FacturePdfService.Data BuildDataSortie()
    {
        var ctx = BuildContext();
        var rib = ReglageService.GetRib(_ribDD?.SelectedId);
        var ent = ReglageService.GetEntete(_enteteDD?.SelectedId);
        string entResolved = ent != null ? FactureVarResolver.Resolve(ent.texte, _loc, _bat, ctx) : "";
        var foot = (R.basDePage ?? "").Replace("\r", "").Split('\n');
        var d = DecompteSaisi();
        float depot = Cents(ParseF(_depotDetenu.text));
        string edl = FacturationSuivi.TryEcheance(_loc.dateEtatDesLieuxISO, out var e)
            ? $" — état des lieux du {e:dd/MM/yyyy}" : "";

        return new FacturePdfService.Data
        {
            clientNom = _nom.text,
            clientAdresseHtml = FacturePdfService.AdresseHtml(_adresse.text),
            clientSiret = _siret.text,
            refInterne = _refInterne.text,
            ligneLabel = "Dépôt de garantie restitué",
            dateStr = ctx.date.ToString("d MMMM yyyy", FacturePdfService.FrCulture),
            numero = NumeroDocument(),
            subtitle = "Décompte de sortie" + edl,
            bodyHtml = FacturePdfService.BodyHtml(entResolved),
            totalPeriode = -depot, lignesProvision = d.lignes,
            totalHT = d.totalHT, tva = d.tva, ttc = d.ttc,
            // Aucune retenue soumise : aucune information de TVA (demande du 02/10).
            tvaLibelle = Tva.Libelle(Tva.Taux(_loc)) + " (retenues soumises)", masquerTva = d.tva <= 0f,   // 02/11 : au taux du bail
            // Aucune retenue soumise : aucune information de TVA, mention comprise (02/10).
            tvaDebit = d.tva > 0f && MentionTva.Imprimee(_mentionTvaS), retard = _retard.isOn,
            sommePhrase = FactureVarResolver.Resolve(FactureEmission.PhraseSomme(_sommePhrase.text, d.ttc), _loc, _bat, ctx),
            texteTvaDebit = FactureVarResolver.Resolve(MentionTva.Phrase(_mentionTvaS, _texteTvaDebitS), _loc, _bat, ctx),
            ribTitulaire = rib?.titulaire, ribDomiciliation = rib?.domiciliation,
            ribNum = rib?.rib, ribIban = rib?.iban, ribBic = rib?.bic,
            legal = R.phraseRetard, escompte = R.phraseEscompte,
            foot1 = foot.Length > 0 ? foot[0] : "",
            foot2 = foot.Length > 1 ? foot[1] : "",
        };
    }

    // Le document à émettre, quel que soit son format : révision (gabarit régularisation,
    // avec l'explication du calcul) ou dépôt initial (facture simple). Le protocole —
    // numéro, correction, envoi, suivi — est le même pour les deux.
    sealed class Document
    {
        public string Sujet;
        public float Montant;
        public float Taux;   // Revue 17 (D4-08, coutures) : le taux de TVA du document (0 : sans TVA), gardé sur la ligne du suivi
        public Func<string, System.Threading.Tasks.Task<string>> Pdf, Apercu;   // chemin → erreur, ou null si réussi (Revue 17, D9-07 : Edge en tâche de fond)
    }

    Document DocumentAEmettre()
    {
        if (_sortie || _initial)
        {
            var d = _sortie ? BuildDataSortie() : BuildDataInitial();
            return new Document
            {
                Sujet = d.subtitle, Montant = d.ttc, Taux = d.masquerTva ? 0f : Tva.Taux(_loc),   // un décompte aux retenues soumises : le taux du bail
                Pdf = p => FacturePdfService.GeneratePdfAsync(d, p),
                Apercu = p => FacturePdfService.GeneratePreviewPngAsync(d, p),
            };
        }
        var r = BuildData();
        return new Document
        {
            Sujet = r.subtitle, Montant = r.soldeHT,
            Pdf = p => FacturePdfService.GenerateRegulPdfAsync(r, p),
            Apercu = p => FacturePdfService.GenerateRegulPreviewPngAsync(r, p),
        };
    }

    async void GenererApercu()
    {
        // Revue 17 (D6-05) : une date vide ou illisible est refusée au centre, le formulaire reste ouvert avec la saisie. Avant,
        // SaveFromUI l'enregistrait vide : document daté du jour (et son année dans la clé « depot-AAAA »), échéance du jour.
        if (SaisieDate.RefusFacture(_date.text, _echeance.text) is string refusDate) { ConfirmDialog.Erreur(refusDate); return; }
        SaveFromUI();
        string png = DossiersDonnees.Apercu("apercu_depot.png");
        string err;
        using (FacturePdfService.Occuper(this)) err = await DocumentAEmettre().Apercu(png);   // Revue 17 (D9-07, lot E)
        if (this == null || !isActiveAndEnabled) return;   // Revue 17 (D9-07, lot E) : fenêtre fermée pendant le rendu : rien de plus
        if (err == null) ShowPreview(png);
        else ConfirmDialog.Erreur("Échec de l'aperçu : " + err);
    }

    void SauvegarderEtEnvoyer()
    {
        if (SaisieDate.RefusFacture(_date.text, _echeance.text) is string refusDate) { ConfirmDialog.Erreur(refusDate); return; }   // Revue 17 (D6-05)
        SaveFromUI();
        // Revue 16c (D6-03) : le numéro décidé AVANT de construire le document (entête, phrase de règlement, e-mail : {numero}).
        // Déjà émise → version « corrigée(X) » : même numéro, aucune nouvelle séquence consommée, PDF d'origine conservé.
        string key = CleSuivi();
        var emission = FactureEmission.Preparer(_loc, key, ComposedNumero());
        if (emission.Refus != null) { ConfirmDialog.Erreur(emission.Refus); return; }   // D4-04 : numéro déjà pris
        _numeroEmis = emission.NumeroFacture;
        var d = DocumentAEmettre();
        // Revue 17 (D6-15, coutures) : sans RIB, le relevé d'identité bancaire serait vide : refusé avant le PDF. Pas de refus du total nul
        // ici (décision du 09/11) : un dépôt « à l'équilibre » est voulu.
        if (FactureEmission.RefusSansRib(ReglageService.GetRib(_ribDD?.SelectedId)) is string refusRib) { ConfirmDialog.Erreur(refusRib); return; }

        // Complément négatif = le nouveau dépôt est inférieur à l'ancien, donc c'est
        // NOUS qui devons. Le document est émis quand même (comptablement, c'est un
        // avoir : il consomme un numéro comme une facture), mais il est confirmé —
        // inverser le sens d'une somme ne doit pas tenir à un clic.
        if (d.Montant < -0.005f && ConfirmDialog.Instance != null)
        {
            ConfirmDialog.Instance.Show(
                "Remboursement au locataire",
                (_sortie ? "Le décompte de sortie constate " : "Le nouveau dépôt est inférieur à l'ancien : ce document constate ")
                + (-d.Montant).ToString("N2", FacturePdfService.FrCulture)
                + " € dus AU locataire, et non réclamés. "
                + "Il consommera un numéro comme une facture.",
                () => Emettre(d, key, emission), "Émettre");
            return;
        }

        Emettre(d, key, emission);
    }

    /// Génère le PDF et met le suivi à jour. Séparé de `SauvegarderEtEnvoyer` pour
    /// pouvoir être repris après une confirmation (voir le cas du remboursement).
    /// Revue 17 (D4-09, coutures) : la clé et la décision de SauvegarderEtEnvoyer suivent jusqu'ici, comme pour le loyer et la
    /// refacturation. Avant : un second Preparer, dont le refus n'était pas lu.
    async void Emettre(Document d, string key, FactureEmission.Decision emission)
    {
        // L'envoi est asynchrone : sans cette garde, un double clic partirait deux fois.
        if (_envoiEnCours) { UndoToast.Instance?.ShowInfo("Un envoi est déjà en cours."); return; }

        string dir = FactureDir();
        int year = (TryDate(_date.text, out var dt) ? dt : DateTime.Today).Year;
        bool correction = emission.Correction;

        // Le numéro dans le nom : deux révisions préparées la même année avaient le même PDF (D4-01).
        string fname = Sanitize($"{(_sortie ? "DecompteSortie" : _initial ? "DepotGarantie" : "RevisionDepot")}-{emission.NumeroFichier}-{_nom.text}-{year}{emission.SuffixeFichier}") + ".pdf";
        string pdf = DossiersDonnees.CheminFacture(dir, fname);

        // Revue 17 (D9-07, lot E) : Edge attendu en tâche de fond.
        string err, png = DossiersDonnees.Apercu("apercu_depot.png");
        bool apercu = false;
        using (FacturePdfService.Occuper(this, _btnSauver))
        {
            err = await d.Pdf(pdf);
            if (err == null) apercu = await d.Apercu(png) == null;
        }
        if (this == null || !isActiveAndEnabled) return;   // Revue 17 (D9-07, lot E) : fenêtre fermée pendant le rendu : rien de plus
        if (err != null)
        {
            ConfirmDialog.Erreur("Échec génération PDF : " + err);
            return;
        }
        if (apercu) ShowPreview(png);


        // Refus AVANT la confirmation si quelque chose manque.
        string dest = (_emailEnvoi.text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(dest))
        {
            ConfirmDialog.Erreur("Aucune adresse email pour ce locataire. "
                + "Rien n'a été envoyé ; le PDF est enregistré.");
            return;
        }

        string manque = EmailService.CeQuiManque();
        if (manque != null) { ConfirmDialog.Erreur(manque + " Le PDF est enregistré."); return; }

        var ctx = BuildContext();
        string objet = FactureVarResolver.Resolve(
            FacturePdfService.Texte(_emailObjet.text, EmailService.ObjetFacture()), _loc, _bat, ctx);
        string corps = FactureVarResolver.Resolve(
            FacturePdfService.Texte(_emailCorps.text, EmailService.CorpsFacture()), _loc, _bat, ctx);

        // Sans confirmation disponible, rien ne part.
        if (ConfirmDialog.Instance == null)
        {
            ConfirmDialog.Erreur("Confirmation indisponible : rien n'a été envoyé. "
                + "Le PDF est enregistré.");
            return;
        }

        ConfirmDialog.Instance.Show(
            "Envoyer la facture de dépôt par email ?",
            $"À : {dest}\nObjet : {objet}\nPièce jointe : {Path.GetFileName(pdf)}\n\n"
            + "Le message part immédiatement et ne pourra pas être rappelé.",
            () => StartCoroutine(EnvoyerPuisFinaliser(d, key, emission, correction, pdf, dest, objet, corps)),
            "Envoyer");
    }

    /// Envoie, attend, et n'enregistre QUE si le message est parti.
    System.Collections.IEnumerator EnvoyerPuisFinaliser(
        Document d, string key, FactureEmission.Decision emission,
        bool correction, string pdf, string dest, string objet, string corps)
    {
        FactureEmission.NoterEnvoi(ref _envoiEnCours, true);   // Revue 17 (D4-07) : compté : rechargement et fermeture de CIPL attendent la fin
        UndoToast.Instance?.ShowInfo($"Envoi en cours vers {dest}…");

        var envoi = EmailService.Envoyer(dest, objet, corps, new[] { pdf });
        while (!envoi.Termine) yield return null;

        FactureEmission.NoterEnvoi(ref _envoiEnCours, false);

        if (!envoi.Succes)
        {
            ConfirmDialog.Erreur("Envoi échoué — " + envoi.Erreur
                + " Le PDF est enregistré, la facture n'est PAS marquée envoyée : vous pouvez réessayer.");
            if (_fermerApresEnvoi) Close();   // D4-07 : la fermeture demandée pendant l'envoi
            yield break;
        }

        if (FactureEmission.FichePerdue(_bat, dest)) { Close(); yield break; }   // Revue 17 (D4-07, coutures) : fiche vidée pendant l'envoi : dit au centre, rien n'est écrit
        Finaliser(d, key, emission, correction, pdf, true, $" et {(_sortie ? "envoyé" : "envoyée")} à {dest}", dest);   // 24/11 : un décompte s'accorde au masculin
        if (_fermerApresEnvoi) Close();   // Revue 17 (D4-07, coutures) : la fermeture demandée pendant l'envoi, une fois la facture enregistrée
    }

    /// Enregistrement du suivi, commun aux deux chemins (sans envoi, ou après succès).
    /// `dest` (Revue 17, D4-01, lot 6) : l'adresse à laquelle l'e-mail est réellement parti ; sinon celle du formulaire.
    void Finaliser(Document d, string key, FactureEmission.Decision emission,
                   bool correction, string pdf, bool envoye, string suffixeMessage = "", string dest = null)
    {
        // Le dépôt de la fiche n'est PAS modifié par l'émission.
        FacturationSuivi.Solde(_loc, key, out float totalAvantCorrection, out _);   // Revue 17 (D4-03) : avant la correction
        string message = FactureEmission.Enregistrer(_loc, key, "Depot", emission,
            d.Sujet, _loc.factureDepot?.dateEcheanceISO, pdf, d.Montant, _ribDD?.SelectedId,
            _loc.factureDepot,
            _sortie ? "Décompte de sortie" : _initial ? "Facture de dépôt de garantie" : "Facture de révision du dépôt", envoye,
            _sortie ? "Décompte de sortie enregistré"
            : _initial ? "Facture de dépôt de garantie enregistrée"
                     : "Facture de révision du dépôt enregistrée (le montant du dépôt n'a pas été modifié)");
        FacturationSuivi.ApresCorrection(_loc, key, totalAvantCorrection);   // Revue 17 (D4-03) : payée, l'écart redevient dû
        // Revue 17 (D4-08, coutures) : le taux de TVA du document sur sa ligne, comme les trois autres formulaires : 0 pour un dépôt ou une
        // révision (sans TVA), celui des retenues soumises pour un décompte (FactureEnvoiAuto.Contexte le relit). Avant : 20 % d'office.
        var ligne = _loc.facturesEtat?.Find(x => x.key == key);
        if (ligne != null) ligne.tauxTva = d.Taux;
        // Revue 17 (D4-01, lot 6) : pour qui la facture est préparée (la fiche, ou le cédant d'une facture corrigée) et l'adresse réellement
        // envoyée, sinon celle du formulaire ; lus par le rappel.
        FacturationSuivi.PoserAcheteur(_loc, key, _acheteurAutre ? _ligneCiblee?.acheteur : null, dest ?? _emailEnvoi.text);
        // Revue 16c (D6-08) : la révision est facturée : l'ancien dépôt mémorisé par « Réviser » ne sert plus.
        if (!_initial && !_sortie) { _loc.depotPrecedent = 0f; _loc.depotPrecedentRevisionISO = ""; }

        // Décompte : les sommes reprises sont soldées par le dépôt.
        // ponytail: une créance décochée lors d'une correction reste « Payé » — la
        // remettre à la main dans le suivi ; à automatiser si le cas se présente.
        if (_sortie)
        {
            var bat = _fiche.batimentPrefabOrigin.getBatiment();
            foreach (var c in CreancesCochees())
                FacturationSuivi.SetStatut(_loc, c, "Paye", bat);
        }

        _fiche.batimentPrefabOrigin.SaveAfterModifyToDoListLocataire();
        // Revue 17 (D4-14, coutures) : une créance reprise déjà transmise à Super PDP vient de passer « Payé » : son « Encaissée » part
        // maintenant, comme depuis les trois autres formulaires (avant : au prochain geste sur ce locataire, ou au lancement suivant).
        FactureElectronique.Rattraper(_fiche.batimentPrefabOrigin, _loc);
        LocataireSuiviInline.RefreshFor(_fiche);   // Suivi à jour tout de suite

        // Revue 17 (2c, décision du 06/11) : la ligne « N° de facture » reprend le numéro du document, correction comprise (le
        // suivant sera « corrigée(2) »), et l'aperçu avec elle (avant : il gardait le numéro émis).
        if (!correction && _numeroId != null) _numeroId.text = "";
        RefreshNumero();

        UndoToast.Instance?.ShowInfo(message + suffixeMessage);
    }

    void ShowPreview(string pngPath)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(pngPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(bytes);
            tex.Apply(false, false);
            if (_previewTex != null) Destroy(_previewTex);
            _previewTex = tex;
            _previewImg.texture = tex;
            _previewImg.color = Color.white;
            if (_viewer != null && tex.height > 0) _viewer.SetAspect((float)tex.width / tex.height);
            if (_previewHint != null) _previewHint.gameObject.SetActive(false);
        }
        catch (Exception e) { ConfirmDialog.Erreur("Aperçu illisible : " + e.Message); }
    }

    // ── Sauvegarde ─────────────────────────────────────────────────────────────

    void SaveFromUI()
    {
        if (_loc == null) return;
        var f = _loc.factureDepot ?? new FactureInfo();
        // Revue 17 (D4-01, lot 6) : l'acheteur d'une facture d'un autre titulaire (cédant) ne devient pas celui du type.
        if (!_acheteurAutre) { f.destNom = _nom.text; f.destAdresse = _adresse.text; f.destSiret = _siret.text; }
        f.ribId = _ribDD?.SelectedId;
        f.enteteId = _enteteDD?.SelectedId;
        f.dateISO = TryDate(_date.text, out var dt) ? dt.ToString("yyyy-MM-dd") : "";
        f.dateEcheanceISO = TryDate(_echeance.text, out var de) ? de.ToString("yyyy-MM-dd") : "";
        f.sommePhrase = FactureEmission.PhraseAMemoriser(_sommePhrase.text);   // Revue 17 (06/11) : la phrase d'usine suit l'échéance
        f.numeroFormat = _numeroFormatDD?.SelectedId ?? "AMN";
        f.numeroId = (_numeroId.text ?? "").Trim();
        f.numero = ComposedNumero();
        if (_sortie) MentionTva.Enregistrer(_mentionTvaS, _texteTvaDebitS, f);
        else MentionTva.Enregistrer(_mentionTva, _texteTvaDebit, f);
        f.ajouterRetard = _retard.isOn;
        if (!_acheteurAutre) f.emailDest = _emailEnvoi.text;   // lot 6
        f.emailObjet = EmailService.AGarder(_emailObjet.text, EmailService.ObjetFacture());   // vide : suit le modèle des Réglages
        f.emailCorps = EmailService.AGarder(_emailCorps.text, EmailService.CorpsFacture());
        f.refInterne = _refInterne.text;
        f.depotRappel    = _depotRappel.text;
        f.depotDu        = _depotDu.text;
        f.depotRembourse = _depotRembourse.text;
        f.depotEquilibre = _depotEquilibre.text;
        if (_sortie)
        {
            // Le décompte n'écrase pas les réglages de la révision (périodes, montants).
            f.depotDetenu = ParseF(_depotDetenu.text);
            f.retenuesSortie = RetenuesSaisies();
            f.creancesReprises = CreancesCochees().Select(c => c.key).ToList();
        }
        else
        {
            int.TryParse((_nbPeriodes.text ?? "").Trim(), out int nb);
            f.moisPeriode = Mathf.Max(0, nb);
            f.loyerMontant = Nouveau();
            f.provisionMontant = ParseF(_ancien.text);
            f.objet = "Révision du dépôt de garantie";
        }
        f.saved = true;
        _loc.factureDepot = f;

        _fiche.batimentPrefabOrigin.SaveAfterModifyToDoListLocataire();
    }

    // ── Construction UI (helpers) ──────────────────────────────────────────────

    UIDropdown BuildRibDropdown(Transform parent)
    {
        var labels = R.ribs.Select(r => string.IsNullOrWhiteSpace(r.name) ? "(RIB)" : r.name).ToList();
        var ids = R.ribs.Select(r => r.id).ToList();
        if (labels.Count == 0) { labels.Add("Aucun RIB — voir Réglage"); ids.Add(null); }
        return UIDropdown.Create(parent, labels, ids, 0, _ => { });
    }

    UIDropdown BuildEnteteDropdown(Transform parent)
    {
        var labels = R.entetes.Select(e => string.IsNullOrWhiteSpace(e.nom) ? "(entête)" : e.nom).ToList();
        var ids = R.entetes.Select(e => e.id).ToList();
        if (labels.Count == 0) { labels.Add("Aucun entête — voir Réglage"); ids.Add(null); }
        return UIDropdown.Create(parent, labels, ids, 0, _ => RefreshEntetePreview());
    }

    void BuildNumeroRow(VerticalLayoutGroup body)
    {
        _numeroAide = UIFactory.Text(body.transform, "N° de facture  =  format  +  ID locataire", UITheme.Role.Aide, UITheme.TexteSecondaire);
        var row = UIFactory.HBox(body.transform, 8, false, "NumRow");
        UIFactory.LE(row.gameObject, minH: 46);

        var pfx = UIFactory.Panel("NumPrefixe", row.transform, UITheme.Fond);
        UIFactory.Border(pfx.gameObject, UITheme.Bordure);
        var pl = pfx.gameObject.AddComponent<HorizontalLayoutGroup>();
        pl.padding = new RectOffset(14, 14, 0, 0);
        pl.childControlWidth = true; pl.childControlHeight = true;
        pl.childForceExpandWidth = false; pl.childForceExpandHeight = true;
        pl.childAlignment = TextAnchor.MiddleCenter;
        UIFactory.LE(pfx.gameObject, minH: 46, minW: 96, flexW: 0);
        _numeroPrefixe = UIFactory.Text(pfx.transform, "—", UITheme.Role.Libelle, UITheme.TextePrincipal, true);

        _numeroId = UIFactory.Input(row.transform, "ID locataire (ex. 001)");
        UIFactory.LE(_numeroId.gameObject, minH: 46, flexW: 1);
        // Revue 17 (2c, décision du 06/11) : un ID retapé après une émission abandonnée : l'entête et l'aperçu le suivent.
        _numeroId.onValueChanged.AddListener(_ => { _numeroEmis = null; RefreshEntetePreview(); });
    }

    Transform MakeScroll(Transform parent)
    {
        var srGO = UIFactory.Rect("Scroll", parent);
        var sr = srGO.gameObject.AddComponent<ScrollRect>();
        sr.horizontal = false; sr.vertical = true; sr.scrollSensitivity = 32;
        sr.movementType = ScrollRect.MovementType.Clamped;
        UIFactory.LE(srGO.gameObject, flexH: 1);
        var viewport = UIFactory.Rect("Viewport", srGO);
        UIFactory.Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        // 30/10 : une surface transparente capte la molette aussi dans les vides entre les sections (sinon elle se perdait sur le fond).
        if (viewport.GetComponent<Graphic>() == null) viewport.gameObject.AddComponent<Image>().color = Color.clear;
        var vb = UIFactory.VBox(viewport, 16, 2, 8, 2, 12, "Content");
        var crt = (RectTransform)vb.transform;
        crt.anchorMin = new Vector2(0, 1); crt.anchorMax = new Vector2(1, 1); crt.pivot = new Vector2(.5f, 1);
        crt.offsetMin = Vector2.zero; crt.offsetMax = Vector2.zero;
        var csf = vb.gameObject.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        sr.viewport = viewport; sr.content = crt;
        return vb.transform;
    }

    void ZoomBtn(Transform parent, string label, UnityEngine.Events.UnityAction onClick, float w = 44)
    {
        var b = UIFactory.Button(parent, label, UITheme.Carte, UITheme.TextePrincipal, 36, UITheme.Role.Action, false);
        UIFactory.Border(b.gameObject);
        UIFactory.LE(b.gameObject, prefW: w, flexW: 0, minH: 36);
        b.onClick.AddListener(onClick);
    }

    TMP_InputField Labeled(VerticalLayoutGroup body, string label)
    {
        UIFactory.Text(body.transform, label, UITheme.Role.Libelle, UITheme.TexteSecondaire);
        return UIFactory.Input(body.transform, "");   // Revue 17 (B-07, lot F) : pas de libellé répété dans le champ
    }

    TMP_Text MontRow(VerticalLayoutGroup body, string label)
    {
        var h = UIFactory.HBox(body.transform, 8, false, "Row");
        UIFactory.LE(h.gameObject, minH: 24);
        var l = UIFactory.Text(h.transform, label, UITheme.Role.Donnee, UITheme.TexteSecondaire);
        UIFactory.LE(l.gameObject, flexW: 1);
        return UIFactory.Text(h.transform, "—", UITheme.Role.Donnee, UITheme.TextePrincipal, true, TextAlignmentOptions.Right);
    }

    static string Sanitize(string s) => DossiersDonnees.NomFichier(s);

    // Passe par SaisieNumerique : « . » et « , » y sont interchangeables et les
    // espaces de milliers acceptes (cette copie locale ne gerait que la virgule).
    static float ParseF(string s) => SaisieNumerique.Parse(s);


    static bool TryDate(string s, out DateTime d) => SaisieDate.TryParse(s, out d);
}
