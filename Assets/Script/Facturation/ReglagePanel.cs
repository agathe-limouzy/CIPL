using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Écran Réglage (facturation), construit 100 % par code.
/// Sections : envoi des factures (e-mail + SMTP), facture électronique (Super PDP),
/// RIB (ajout/modif/suppr), Entêtes (modèles de texte), textes fixes, sauvegarde.
public class ReglagePanel : MonoBehaviour
{
    public static ReglagePanel Instance { get; private set; }

    // Couleurs de sections (accent, tint clair)
    static readonly Color CoVert = UITheme.Primaire, CoVertL = UITheme.PrimaireClair;
    static readonly Color CoBleu = UITheme.Hex("#2C3E5E"), CoBleuL = UITheme.Hex("#DEE3EB");
    static readonly Color CoAmbre = UITheme.Hex("#854F0B"), CoAmbreL = UITheme.Hex("#F6E6C8");
    static readonly Color CoTaupe = UITheme.TexteSecondaire, CoTaupeL = UITheme.Hex("#E9E6DE");
    static readonly Color CoPetrole = UITheme.Hex("#16697A"), CoPetroleL = UITheme.Hex("#D7E9EC");

    // Références UI
    TMP_InputField _smtpHost, _smtpPort, _smtpFromEmail, _smtpFromName, _smtpPwd, _smtpUser,
                   _dEnvoiAvant, _dImpayeApres, _dEcheanceAutres;   // délais de facturation (01/11)
    TMP_InputField _phraseRetard, _phraseEscompte, _basDePage, _entrepriseNom, _lieuEmission;
    TMP_InputField _tvaDebits, _tvaEncaissements;
    // Modèles d'e-mail (31/10) : facture avec le PDF, sa « copie » (par la plateforme, jusqu'au 31/8/2027),
    // notification (dès le 1/9/2027), rappel, invitation.
    TMP_InputField _factureObjet, _factureCorps, _copieObjet, _copieCorps, _notifObjet, _notifCorps,
                   _rappelObjet, _rappelCorps, _invitObjet, _invitCorps;
    readonly List<Button> _essais = new List<Button>();
    TMP_Text _reglePar;   // étape 9a : « Réglé par l'administrateur », à la place des champs d'admin
    Toggle _tvaSoumis; TMP_InputField _tvaTauxEntreprise, _mentionExoneration;   // TVA sur les loyers (02/11)
    UIDropdown _mentionTvaDefaut;   // Revue 17 (D5-25) : « Mention TVA par défaut », débits ou encaissements
    readonly List<GameObject> _reserveAdmin = new List<GameObject>();

    /// Admin, ou hors cloud : SMTP et plateforme se modifient ici (étape 9a).
    static bool Admin => !SessionCloud.Active || SessionCloud.Entreprise == null || SessionCloud.Entreprise.EstAdmin;

    /// Réglages relus sur le serveur pendant que la fenêtre est ouverte (refus d'enregistrement).
    public void Rafraichir() => LoadIntoUI();

    SectionUtilisateurs _utilisateurs;   // étape 9b
    SectionAbonnement _abonnement;       // étape 9c1
    SectionExport _export;               // étape 11

    // ── Onglets (étape 9c1, maquette validée le 19/10) ─────────────────────────
    public const string OEntreprise = "Entreprise", OFacturation = "Facturation", OUtilisateurs = "Utilisateurs",
                        OAbonnement = "Abonnement", ODocuments = "Documents et affichage", OIntegrations = "Intégrations";
    readonly Dictionary<string, GameObject> _pages = new Dictionary<string, GameObject>();
    Transform _barreOnglets;
    GameObject _footer;
    string _onglet = OEntreprise;

    /// Un utilisateur du cloud ne voit ni Utilisateurs ni Abonnement (décision du 11/10), ni Intégrations
    /// depuis l'étape 16b : le token Mapbox de son PC a disparu, le reste y est réservé à l'admin.
    /// Hors cloud, ni Utilisateurs ni Abonnement.
    public static string[] Onglets(bool cloud, bool admin) =>
        !cloud ? new[] { OEntreprise, OFacturation, ODocuments, OIntegrations }
      : admin ? new[] { OEntreprise, OFacturation, OUtilisateurs, OAbonnement, ODocuments, OIntegrations }
      : new[] { OEntreprise, OFacturation, ODocuments };

    /// Bandeau « Voir l'abonnement » : Réglages ouvert sur cet onglet.
    public static void OuvrirOnglet(string onglet)
    {
        OpenPanel();
        Instance?.Montrer(onglet);
    }

    public void Montrer(string onglet)
    {
        _onglet = onglet;
        ConstruireOnglets();
        // Retour du 23/10 : les licences changées dans Abonnement n'apparaissaient pas dans
        // Utilisateurs (lu à l'ouverture de Réglages seulement). Chaque onglet se relit à l'affichage.
        if (onglet == OUtilisateurs) _utilisateurs?.Rafraichir();
        else if (onglet == OAbonnement) _abonnement?.Rafraichir();
        else if (onglet == OEntreprise) _export?.Rafraichir();
        if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;   // chaque onglet s'ouvre en haut
    }

    ScrollRect _scroll;

    void ConstruireOnglets()
    {
        var visibles = Onglets(SessionCloud.Active, Admin);
        if (!visibles.Contains(_onglet)) _onglet = visibles[0];
        foreach (Transform t in _barreOnglets) Destroy(t.gameObject);
        foreach (var o in visibles)
        {
            bool actif = o == _onglet;
            var b = UIFactory.Button(_barreOnglets, o, actif ? UITheme.Primaire : UITheme.Carte,
                                     actif ? Color.white : UITheme.TextePrincipal, 38, UITheme.Role.Bouton, actif);
            if (!actif) UIFactory.Border(b.gameObject);
            UIFactory.LargeurDuTexte(b);
            string nom = o;   // capture par copie
            b.onClick.AddListener(() => Montrer(nom));
        }
        foreach (var kv in _pages) kv.Value.SetActive(kv.Key == _onglet);
        _footer.SetActive(_onglet != OAbonnement);   // rien à y enregistrer ; Utilisateurs : le modèle d'invitation (31/10)
    }

    Transform Page(Transform content, string onglet)
    {
        var p = UIFactory.VBox(content, 16, 0, 0, 0, 0, onglet);
        _pages[onglet] = p.gameObject;
        return p.transform;
    }

    Button _testEmail;
    TMP_Text _testInfo;
    Transform _ribList, _enteteList;
    TMP_Text _savePath;
    RawImage _logoPreview;
    AspectRatioFitter _logoAspect;
    TMP_Text _logoInfo;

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

    // ── Ouverture / fermeture ──────────────────────────────────────────────────

    public void Open()
    {
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        LoadIntoUI();
    }

    public void Close() => gameObject.SetActive(false);

    // Décision du 22/11 : fermés sans « Enregistrer », la taille d'affichage en aperçu est rendue (toutes les façons de fermer passent ici).
    void OnDisable() { UIZoom.FinApercu(); RefreshTailles(); }

    /// Point d'entrée robuste : crée le panneau à la volée si besoin, puis l'ouvre.
    public static void OpenPanel()
    {
        if (Instance == null)
        {
            var canvas = FindObjectOfType<Canvas>();
            if (canvas == null) return;
            var go = new GameObject("ReglagePanel", typeof(RectTransform));
            go.transform.SetParent(canvas.rootCanvas.transform, false);
            go.AddComponent<ReglagePanel>();
        }
        Instance.Open();
    }

    // ── Construction ───────────────────────────────────────────────────────────

    void Build()
    {
        var bg = gameObject.AddComponent<Image>();
        bg.color = UITheme.Fond;

        var col = UIFactory.VBox(transform, 12, 24, 24, 14, 16, "Col");
        UIFactory.Stretch((RectTransform)col.transform);
        col.childForceExpandHeight = false;

        // Header
        var header = UIFactory.HBox(col.transform, 12, false, "Header");
        UIFactory.LE(header.gameObject, minH: 52);
        var back = UIFactory.Button(header.transform, "←  Retour", UITheme.Carte, UITheme.TextePrincipal, 42, UITheme.Role.Bouton);
        UIFactory.Border(back.gameObject);
        UIFactory.LE(back.gameObject, prefW: 140, flexW: 0);
        back.onClick.AddListener(Close);
        var title = UIFactory.Text(header.transform, "Réglages", UITheme.Role.Page, UITheme.TextePrincipal, true);
        UIFactory.LE(title.gameObject, flexW: 1);

        // Onglets (étape 9c1), construits à chaque ouverture : ils dépendent du rôle
        _barreOnglets = UIFactory.HBox(col.transform, 8, false, "Onglets").transform;
        UIFactory.LE(_barreOnglets.gameObject, minH: 44);

        // Scroll : une page par onglet
        var content = MakeScroll(col.transform);

        // Réorganisés le 27/10 : Entreprise décrit la société, Facturation sert à rédiger les
        // factures, Intégrations a une carte par service.
        var entreprise = Page(content, OEntreprise);
        BuildEntreprise(entreprise);
        BuildRibs(entreprise);
        _export = new SectionExport(entreprise);   // étape 11 : « Exporter toutes les données »

        var facturation = Page(content, OFacturation);
        BuildCalendrier(facturation);   // 01/11 : les délais, dans Facturation (demande du parcours BE11)
        BuildTva(facturation);          // 02/11 : l'option du bailleur et son taux
        BuildLogo(facturation);
        BuildEntetes(facturation);
        BuildListesCharges(facturation);
        BuildTextes(facturation);
        BuildModelesEmail(facturation);

        var utilisateurs = Page(content, OUtilisateurs);
        _utilisateurs = new SectionUtilisateurs(this, utilisateurs);   // étape 9b
        BuildModeleInvitation(utilisateurs);   // 31/10 : le modèle de l'e-mail d'invitation, avec les utilisateurs
        _abonnement = new SectionAbonnement(this, Page(content, OAbonnement));

        var documents = Page(content, ODocuments);
        BuildDocuments(documents);   // sur le cloud (étape 6b), à la place de l'emplacement de sauvegarde
        BuildSauvegarde(documents);
        BuildAffichage(documents);

        BuildIntegrations(Page(content, OIntegrations));

        // Footer
        var footer = UIFactory.HBox(col.transform, 12, false, "Footer");
        _footer = footer.gameObject;
        UIFactory.LE(footer.gameObject, minH: 56);
        var save = UIFactory.Button(footer.transform, "Enregistrer", UITheme.Primaire, Color.white, 46, UITheme.Role.Bouton);
        UIFactory.LE(save.gameObject, flexW: 1);
        save.onClick.AddListener(SaveFromUI);
    }

    Transform MakeScroll(Transform parent)
    {
        var srGO = UIFactory.Rect("Scroll", parent);
        var sr = srGO.gameObject.AddComponent<ScrollRect>();
        _scroll = sr;
        sr.horizontal = false; sr.vertical = true; sr.scrollSensitivity = 32;
        sr.movementType = ScrollRect.MovementType.Clamped;
        UIFactory.LE(srGO.gameObject, flexH: 1);

        var viewport = UIFactory.Rect("Viewport", srGO);
        UIFactory.Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        // 30/10 : une surface transparente capte la molette aussi dans les vides entre les sections (sinon elle se perdait sur le fond).
        if (viewport.GetComponent<Graphic>() == null) viewport.gameObject.AddComponent<Image>().color = Color.clear;

        var content = UIFactory.VBox(viewport, 16, 2, 8, 2, 12, "Content");
        var crt = (RectTransform)content.transform;
        crt.anchorMin = new Vector2(0, 1); crt.anchorMax = new Vector2(1, 1); crt.pivot = new Vector2(.5f, 1);
        crt.offsetMin = new Vector2(0, 0); crt.offsetMax = Vector2.zero;
        var csf = content.gameObject.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        sr.viewport = viewport; sr.content = crt;
        return content.transform;
    }

    // ── Onglet Entreprise : nom et SIRET (lecture seule pour un utilisateur du cloud) ──

    GameObject _siretBloc, _siretModifier;
    TMP_Text _siret;

    void BuildEntreprise(Transform parent)
    {
        var body = UIFactory.Section(parent, "Entreprise", CoVert, CoVertL);
        UIFactory.Text(body.transform, "Nom de l'entreprise", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _entrepriseNom = UIFactory.Input(body.transform, "SCI Exemple");

        // 27/10 : le SIRET saisi à la création, que l'admin peut changer (sur le cloud seulement).
        var bloc = UIFactory.VBox(body.transform, 6, 0, 0, 0, 0, "Siret");
        _siretBloc = bloc.gameObject;
        UIFactory.Text(bloc.transform, "SIRET", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        var ligne = UIFactory.HBox(bloc.transform, 8, false, "SiretLigne");
        _siret = UIFactory.Text(ligne.transform, "", UITheme.Role.Donnee, UITheme.TextePrincipal);
        UIFactory.LE(_siret.gameObject, flexW: 1);
        var modifier = UIFactory.Button(ligne.transform, "Modifier", UITheme.Carte, UITheme.TextePrincipal, 34, UITheme.Role.Action);
        UIFactory.Border(modifier.gameObject);
        UIFactory.LargeurDuTexte(modifier);
        modifier.onClick.AddListener(() => OuvrirSiret(SessionCloud.Entreprise?.siret ?? ""));
        _siretModifier = modifier.gameObject;
    }

    void RefreshSiret()
    {
        var e = SessionCloud.Active ? SessionCloud.Entreprise : null;
        _siretBloc.SetActive(e != null);
        if (e == null) return;
        _siret.text = RegleAbonnement.LigneSiret(e.type, e.siret);
        _siretModifier.SetActive(e.EstAdmin && e.type != "particulier");
    }

    /// Après un refus, la fenêtre se rouvre telle qu'elle était remplie.
    void OuvrirSiret(string avant)
    {
        TMP_InputField siret = null;
        Modal("Modifier le SIRET", body =>
        {
            UIFactory.Text(body.transform, "Le SIRET de l'entreprise, vérifié dans l'annuaire des entreprises. "
                + "Le bas de page des factures ne change pas : corrigez-le dans Facturation › Textes fixes si besoin.",
                UITheme.Role.Aide, UITheme.TexteSecondaire);
            siret = SectionAbonnement.ChampSiret(body.transform, avant, null, out _);
            siret.onValueChanged.Invoke(siret.text);   // l'annuaire, pour le SIRET déjà là
            return () => ChangerSiret(siret.text);
        }, "Enregistrer");
    }

    async void ChangerSiret(string siret)
    {
        Action reprendre = () => OuvrirSiret(siret);
        string motif = RegleAbonnement.VerifierSiret(siret);
        if (motif == null)   // société fermée ou introuvable dans l'annuaire : refus, comme à l'ajout
        {
            var (data, _, introuvable) = await PapperService.Chercher(new string(siret.Where(char.IsDigit).ToArray()));
            motif = PappersResume.Refus(siret, data, introuvable);
        }
        if (motif != null) { ConfirmDialog.Erreur(motif, reprendre); return; }
        var res = await AbonnementCloud.ChangerSiret(siret);
        if (res?.ok != true) { ConfirmDialog.Erreur(AbonnementCloud.MotifSiret(res), reprendre); return; }
        if (SessionCloud.Entreprise != null) SessionCloud.Entreprise.siret = new string(siret.Where(char.IsDigit).ToArray());
        UndoToast.Instance?.ShowInfo("SIRET enregistré.");
        if (this != null) RefreshSiret();
    }

    // ── Onglet Intégrations (réorganisé le 27/10) : une carte par service ──────

    void BuildIntegrations(Transform parent)
    {
        // Envoi des factures : le choix de l'admin. Un utilisateur lit « Réglé par l'administrateur »
        // (étape 9a, décision du 19/10).
        var envoi = UIFactory.Section(parent, "Envoi des factures", CoVert, CoVertL);
        _reglePar = UIFactory.Text(envoi.transform, "", UITheme.Role.Aide, UITheme.TexteSecondaire);
        _reglePar.gameObject.SetActive(false);
        // Retrait du mode Pennylane (02/11) : les factures partent par e-mail (PDF) et, pour les locataires assujettis, par
        // la plateforme agréée (section « Facture électronique »). Les relances d'impayé passent aussi par e-mail.
        _reserveAdmin.Add(UIFactory.Text(envoi.transform,
            "Les factures partent par e-mail (réglages ci-dessous) et, pour les locataires assujettis à la TVA, par la "
            + "plateforme agréée Super PDP (section « Facture électronique »). Les relances d'impayé passent par e-mail.",
            UITheme.Role.Aide, UITheme.TexteSecondaire).gameObject);

        BuildFactureElectronique(parent);
        BuildSmtp(parent);
        // Étape 16b : plus de carte « Cartes (Mapbox) » ; les cartes passent par le serveur (clé de CIPL).
    }

    // ── Étape 18a : facture électronique (plateforme agréée Super PDP), une par entreprise, admin ──

    TMP_Text _feEtat, _feAide;
    Button _feActiver, _feActualiser, _feDelier;
    FactureElectronique.Reponse _fe;

    void BuildFactureElectronique(Transform parent)
    {
        var corps = UIFactory.Section(parent, "Facture électronique (plateforme agréée)", CoPetrole, CoPetroleL).transform;
        _reserveAdmin.Add(corps.parent.gameObject);
        _feEtat = UIFactory.Text(corps, "", UITheme.Role.Donnee, UITheme.TextePrincipal);
        UIFactory.Text(corps, "Obligatoire pour émettre les loyers soumis à TVA à partir du 1er septembre 2027. Le gérant de la SCI "
            + "le fait une fois : environ 5 minutes, avec sa pièce d'identité sur son téléphone. Inclus dans l'abonnement " + Marque.Nom + ".",
            UITheme.Role.Aide, UITheme.TexteSecondaire);
        var boutons = UIFactory.HBox(corps, 8, false, "Boutons");
        _feActiver = UIFactory.Button(boutons.transform, "Activer avec Super PDP", UITheme.Primaire, Color.white, 40, UITheme.Role.Bouton);
        UIFactory.LargeurDuTexte(_feActiver);
        _feActiver.onClick.AddListener(ActiverFE);
        _feActualiser = UIFactory.Button(boutons.transform, "Actualiser", UITheme.Carte, UITheme.TextePrincipal, 40, UITheme.Role.Action, false);
        UIFactory.Border(_feActualiser.gameObject);
        UIFactory.LargeurDuTexte(_feActualiser);
        _feActualiser.onClick.AddListener(ChargerFE);
        _feDelier = UIFactory.Button(boutons.transform, "Se déconnecter", UITheme.Carte, UITheme.TextePrincipal, 40, UITheme.Role.Action, false);
        UIFactory.Border(_feDelier.gameObject);
        UIFactory.LargeurDuTexte(_feDelier);
        _feDelier.onClick.AddListener(DelierFE);
        _feAide = UIFactory.Text(corps, "", UITheme.Role.Aide, UITheme.TexteSecondaire);
    }

    async void ChargerFE()
    {
        _fe = null;
        AfficherFE();
        if (!SessionCloud.Active) return;
        var e = await FactureElectronique.Etat();
        if (this == null) return;
        _fe = e;
        AfficherFE();
    }

    void AfficherFE()
    {
        bool cloud = SessionCloud.Active, particulier = SessionCloud.Entreprise?.type == "particulier";
        bool relie = _fe != null && _fe.ok && _fe.relie;
        _feEtat.text = !cloud ? "Sur le cloud seulement."
            : particulier ? "Sans objet pour un particulier : il n'émet pas de facture électronique."
            : _fe == null ? "Lecture de l'état…"
            : !_fe.ok ? FactureElectronique.Motif(_fe)
            : FactureElectronique.Statut(_fe) ?? (_fe.configure ? "Non activée." : "Non activée : le serveur n'est pas encore réglé.");
        _feEtat.color = relie && _fe.statut == "verified" ? UITheme.Primaire : UITheme.TextePrincipal;
        _feActiver.gameObject.SetActive(cloud && !particulier && _fe != null && _fe.ok && !relie);
        _feActualiser.gameObject.SetActive(relie && _fe.statut != "verified");
        // Revue 16c (D5-10) : autorisation retirée ou jeton refusé : « Se déconnecter » reste possible, pour relier ensuite.
        _feDelier.gameObject.SetActive(relie || (_fe != null && !_fe.ok && (_fe.refus == "retire" || _fe.refus == "jeton")));
        _feAide.text = _fe != null && _fe.bac_a_sable ? "Mode test (bac à sable) : les factures envoyées sont fictives." : "";
    }

    async void ActiverFE()
    {
        _feActiver.interactable = false;
        _feAide.text = "La fenêtre de Super PDP est ouverte dans votre navigateur : le gérant confirme la SCI, vérifie son "
                     + "identité et autorise " + Marque.Nom + ". Revenez ici ensuite.";
        var (etat, refus) = await FactureElectronique.Activer(() => this == null || !gameObject.activeInHierarchy);
        if (this == null) return;
        _feActiver.interactable = true;
        if (refus != null) { ConfirmDialog.Erreur(refus); AfficherFE(); return; }
        if (etat == null) return;   // Réglages fermé pendant l'attente : l'état se relira à la réouverture
        _fe = etat;
        AfficherFE();
        UndoToast.Instance?.ShowInfo("SCI reliée à Super PDP.");
    }

    void DelierFE() => ConfirmDialog.Instance?.Show("Couper la facture électronique ?",
        "Les factures de cette SCI ne partiront plus par Super PDP tant qu'elle n'est pas reliée de nouveau. Rien n'est effacé chez Super PDP.",
        async () =>
        {
            string refus = await FactureElectronique.Delier();
            if (this == null) return;
            if (refus != null) { ConfirmDialog.Erreur(refus); return; }
            UndoToast.Instance?.ShowInfo("Facture électronique coupée pour cette SCI.");
            ChargerFE();
        }, "Se déconnecter");

    /// En vert ou en rouge sous le bouton ; un échec aussi au centre.
    static void Resultat(TMP_Text t, bool ok, string message)
    {
        t.color = ok ? UITheme.Primaire : UITheme.Alerte;
        t.text = message;
        if (!ok) ConfirmDialog.Erreur(message);
    }

    // ── E-mail, admin : relances toujours, invitations, factures en mode e-mail ──
    // Étape 16a (maquette du 27/10) : Gmail, Google Workspace, Outlook, Hotmail, Microsoft 365 se
    // relient (« Se connecter avec … »), sans mot de passe ; les autres messageries passent par le
    // SMTP, serveur rempli d'après l'adresse.

    GameObject _zoneRelier, _zoneSmtp;
    TMP_Text _relierTexte, _relierAide, _smtpTrouve;
    Button _relierBouton, _relierAutre, _versSmtp;
    string _devine = "", _messagerie = "", _serveurAuto = "";
    bool _forceSmtp, _inconnu;

    /// Pour les premiers pas : la zone « Se connecter avec … », si elle est affichée.
    public RectTransform ZoneRelier =>
        _zoneRelier != null && _zoneRelier.activeInHierarchy ? (RectTransform)_zoneRelier.transform : null;

    void BuildSmtp(Transform parent)
    {
        var corps = UIFactory.Section(parent, "E-mail", CoAmbre, CoAmbreL).transform;
        _reserveAdmin.Add(corps.parent.gameObject);
        UIFactory.Text(corps, "Sert aux relances d'impayé dans tous les cas, aux invitations, et à l'envoi des factures "
            + "si le mode e-mail est choisi ci-dessus.", UITheme.Role.Aide, UITheme.TexteSecondaire);
        _smtpFromEmail = LabeledInput(corps, "Adresse d'expédition", "contact@sci-rivoli.fr");
        _smtpFromEmail.onEndEdit.AddListener(_ => Detecter());
        _smtpFromName = LabeledInput(corps, "Nom d'expédition", "SCI Rivoli");

        var relier = UIFactory.VBox(corps, 8, 0, 0, 4, 4, "Relier");
        _zoneRelier = relier.gameObject;
        _relierTexte = UIFactory.Text(relier.transform, "", UITheme.Role.Donnee, UITheme.TextePrincipal);
        var boutons = UIFactory.HBox(relier.transform, 8, false, "Boutons");
        _relierBouton = UIFactory.Button(boutons.transform, "Se connecter", UITheme.Primaire, Color.white, 40, UITheme.Role.Bouton);
        UIFactory.LargeurDuTexte(_relierBouton);
        _relierBouton.onClick.AddListener(RelierOuDelier);
        // Toujours les deux (28/10) : le conseillé en vert, l'autre en gris (vert aussi quand on ne sait pas).
        _relierAutre = UIFactory.Button(boutons.transform, "Se connecter avec Microsoft", UITheme.Primaire, Color.white, 40, UITheme.Role.Bouton);
        UIFactory.Border(_relierAutre.gameObject);
        UIFactory.LargeurDuTexte(_relierAutre);
        _relierAutre.onClick.AddListener(RelierAutre);
        _versSmtp = UIFactory.Button(boutons.transform, "Utiliser plutôt un serveur SMTP", UITheme.Carte, UITheme.TextePrincipal,
                                     40, UITheme.Role.Action, false);
        UIFactory.Border(_versSmtp.gameObject);
        UIFactory.LargeurDuTexte(_versSmtp);
        _versSmtp.onClick.AddListener(() => { _forceSmtp = true; AfficherEmail(); });
        _relierAide = UIFactory.Text(relier.transform, "", UITheme.Role.Aide, UITheme.TexteSecondaire);

        var smtp = UIFactory.VBox(corps, 8, 0, 0, 0, 0, "Smtp");
        _zoneSmtp = smtp.gameObject;
        var z = smtp.transform;
        _smtpTrouve = UIFactory.Text(z, "", UITheme.Role.Aide, UITheme.Primaire);
        UIFactory.Text(z, "N'importe quelle messagerie convient, avec le port 587 : OVH : ssl0.ovh.net  ·  Free : smtp.free.fr  ·  "
            + "Orange : smtp.orange.fr  ·  iCloud : smtp.mail.me.com", UITheme.Role.Aide, UITheme.TexteSecondaire);
        UIFactory.Text(z, "La plupart des messageries demandent un mot de passe d'application (créé dans la sécurité du compte), "
            + "pas le mot de passe habituel. Le port 465 n'est pas géré : utilisez 587.", UITheme.Role.Aide, UITheme.Alerte);
        _smtpHost = LabeledInput(z, "Serveur SMTP", "smtp.exemple.fr");
        _smtpPort = LabeledInput(z, "Port", "587");
        _smtpPort.contentType = TMP_InputField.ContentType.IntegerNumber;
        _smtpUser = LabeledInput(z, "Identifiant SMTP (si différent de l'adresse d'expédition)", "laisser vide si identique");
        _smtpPwd = LabeledInput(z, "Mot de passe (d'application)", "••••••");
        _smtpPwd.contentType = TMP_InputField.ContentType.Password;

        // Test d'envoi. Il écrit à l'adresse d'EXPÉDITION, jamais à un locataire :
        // c'est le seul moyen de valider le réglage sans qu'un vrai destinataire
        // puisse recevoir quoi que ce soit.
        _testEmail = UIFactory.Button(corps, "Envoyer un email de test", UITheme.Carte, UITheme.TextePrincipal, 42, UITheme.Role.Bouton);
        UIFactory.Border(_testEmail.gameObject);
        _testEmail.onClick.AddListener(TesterEnvoi);
        _testInfo = UIFactory.Text(corps, "Le test part vers l'adresse d'expédition ci-dessus, avec ce qui est tapé : inutile d'enregistrer avant.",
                                   UITheme.Role.Aide, UITheme.TexteSecondaire);
    }

    /// Relier (Google, Microsoft) ou SMTP, selon l'adresse et ce qui est déjà relié. Une adresse
    /// reliée ne se modifie plus : pour en changer, « Se déconnecter ».
    void AfficherEmail()
    {
        string relie = R.smtp.fournisseur ?? "";
        string f = relie != "" ? relie : _forceSmtp || !SessionCloud.Active ? "" : Recommande;
        _zoneRelier.SetActive(f != "");
        _zoneSmtp.SetActive(f == "");
        _smtpFromEmail.interactable = relie == "";
        if (f == "") return;
        string nom = Messagerie.Nom(f);
        bool estRelie = relie != "";
        _relierTexte.text = estRelie ? $"Reliée à {nom} : {R.smtp.fromEmail}"
            : _inconnu ? Marque.Nom + " ne reconnaît pas la messagerie de cette adresse : choisissez celle où vous recevez vos e-mails."
            : $"Cette adresse est chez {(_messagerie != "" ? _messagerie : nom)} : reliez-la avec {nom} (en vert), sans mot de passe à recopier.";
        _relierTexte.color = estRelie ? UITheme.Primaire : UITheme.TextePrincipal;
        _relierBouton.GetComponentInChildren<TMP_Text>().text = estRelie ? "Se déconnecter" : $"Se connecter avec {nom}";
        _relierAutre.gameObject.SetActive(!estRelie);
        _relierAutre.GetComponentInChildren<TMP_Text>().text = $"Se connecter avec {Messagerie.Nom(Autre)}";
        _relierAutre.image.color = _inconnu ? UITheme.Primaire : UITheme.Carte;
        _relierAutre.GetComponentInChildren<TMP_Text>().color = _inconnu ? Color.white : UITheme.TextePrincipal;
        _relierAutre.GetComponent<Outline>().enabled = !_inconnu;
        _versSmtp.gameObject.SetActive(!estRelie);
        _relierAide.text = estRelie
            ? "Toute l'entreprise envoie par cette adresse, depuis chaque ordinateur. Pour en changer : « Se déconnecter »."
            : "La fenêtre s'ouvre dans votre navigateur : vous autorisez " + Marque.Nom + " à envoyer des e-mails en votre nom, rien d'autre "
              + "(il ne lit pas votre messagerie). Si ce n'est pas la bonne messagerie, l'e-mail de test le dira.";
    }

    /// Le bouton vert : la messagerie devinée, Google si on ne sait pas. L'autre bouton : l'autre des deux.
    string Recommande => _inconnu ? Messagerie.Google : _devine;
    string Autre => Recommande == Messagerie.Google ? Messagerie.Microsoft : Messagerie.Google;

    /// La messagerie de l'adresse tapée : connue d'après le domaine, sinon d'après ses serveurs de courrier.
    async void Detecter()
    {
        string adresse = _smtpFromEmail.text.Trim();
        var c = await Messagerie.DevinerEnLigne(adresse);
        if (this == null || _smtpFromEmail.text.Trim() != adresse) return;   // autre adresse tapée entre-temps
        _devine = c.fournisseur;
        _messagerie = c.nom;
        _inconnu = c.inconnu;
        _forceSmtp = false;
        bool auto = string.IsNullOrWhiteSpace(_smtpHost.text) || _smtpHost.text.Trim() == _serveurAuto;
        if (c.serveur != "" && auto)
        {
            _smtpHost.text = _serveurAuto = c.serveur;
            if (string.IsNullOrWhiteSpace(_smtpPort.text)) _smtpPort.text = "587";
        }
        _smtpTrouve.text = c.serveur != "" && auto ? $"Messagerie {c.nom} : le serveur est rempli. Il reste le mot de passe." : "";
        AfficherEmail();
    }

    void RelierOuDelier()
    {
        string relie = R.smtp.fournisseur ?? "";
        if (relie != "")
        {
            ConfirmDialog.Instance?.Show($"Se déconnecter de {Messagerie.Nom(relie)} ?",
                "Les e-mails ne partiront plus de cette adresse tant qu'elle n'est pas reliée de nouveau, ou réglée en SMTP.",
                Delier, "Se déconnecter");
            return;
        }
        RelierAvec(Recommande);
    }

    /// Le bouton gris : constaté le 28/10, une adresse Gmail reliée par Microsoft envoie, mais l'e-mail
    /// arrive dans les indésirables. Pas d'avertissement quand la messagerie ne se devine pas (deux verts).
    void RelierAutre()
    {
        if (_inconnu) { RelierAvec(Autre); return; }
        string conseille = Messagerie.Nom(Recommande), autre = Messagerie.Nom(Autre);
        ConfirmDialog.Instance?.Show($"Relier avec {autre} ?",
            $"Cette adresse est chez {(_messagerie != "" ? _messagerie : conseille)}. Envoyés par {autre}, ses e-mails risquent "
            + $"d'arriver dans les indésirables des destinataires (constaté à l'essai). Le bouton vert, {conseille}, est conseillé.",
            () => RelierAvec(Autre), "Relier quand même");
    }

    async void RelierAvec(string f)
    {
        string nom = Messagerie.Nom(f), tapee = _smtpFromEmail.text.Trim();
        _relierBouton.interactable = _relierAutre.interactable = false;
        _relierAide.text = $"La fenêtre de {nom} est ouverte dans votre navigateur : connectez-vous, autorisez {Marque.Nom}, puis revenez ici.";
        var (adresse, refus) = await Messagerie.Relier(f, tapee);
        if (this == null) return;
        _relierBouton.interactable = _relierAutre.interactable = true;
        if (refus != null) { ConfirmDialog.Erreur(refus); AfficherEmail(); return; }
        R.smtp.fournisseur = f;
        R.smtp.fromEmail = _smtpFromEmail.text = adresse;
        if (ReglageService.Save())
            UndoToast.Instance?.ShowInfo(string.Equals(tapee, adresse, StringComparison.OrdinalIgnoreCase)
                ? $"Adresse reliée à {nom} : {adresse}."
                : $"Adresse reliée à {nom} : {adresse} (le compte choisi dans la fenêtre de {nom}).");
        AfficherEmail();
    }

    async void Delier()
    {
        string refus = await Messagerie.Delier();
        if (this == null) return;
        if (refus != null) { ConfirmDialog.Erreur(refus); return; }
        R.smtp.fournisseur = "";
        if (ReglageService.Save()) UndoToast.Instance?.ShowInfo("Adresse déliée : reliez-la de nouveau, ou réglez le SMTP.");
        Detecter();
    }

    // ── Test d'envoi SMTP ──────────────────────────────────────────────────────

    /// Les champs SMTP tels qu'ils sont tapés (étape 16 : le test n'attend pas « Enregistrer »).
    SmtpConfig SmtpSaisi()
    {
        int.TryParse(_smtpPort.text.Trim(), out int port);
        return new SmtpConfig
        {
            host = _smtpHost.text.Trim(), port = port == 0 ? 587 : port, useStartTls = R.smtp.useStartTls,
            fromEmail = _smtpFromEmail.text.Trim(), fromName = _smtpFromName.text.Trim(), username = _smtpUser.text.Trim(),
            fournisseur = R.smtp.fournisseur ?? "",   // étape 16a : relié par « Se connecter avec … », pas par Enregistrer
        };
    }

    void TesterEnvoi()
    {
        var s = SmtpSaisi();
        string manque = EmailService.CeQuiManque(s, _smtpPwd.text);
        if (manque != null) { Resultat(_testInfo, false, manque); return; }

        string destinataire = s.fromEmail;

        _testEmail.interactable = false;
        _testInfo.color = UITheme.TexteSecondaire;
        _testInfo.text = $"Envoi en cours vers {destinataire}…";

        var envoi = EmailService.Envoyer(destinataire, EmailService.TestObjet, EmailService.TestCorps(), null, s, _smtpPwd.text);
        StartCoroutine(AttendreEnvoi(envoi, destinataire));
    }

    /// L'envoi tourne sur un thread de fond ; l'UI ne peut être touchée que depuis
    /// le thread principal, d'où cette attente en coroutine plutôt qu'un callback.
    System.Collections.IEnumerator AttendreEnvoi(EmailService.Envoi envoi, string destinataire)
    {
        while (!envoi.Termine) yield return null;

        _testEmail.interactable = true;

        if (envoi.Succes)
        {
            _testInfo.color = UITheme.Primaire;
            _testInfo.text = $"Envoyé à {destinataire}. Vérifie la réception — si le message n'arrive pas, "
                           + "regarde les indésirables avant de conclure à un échec.";
            UndoToast.Instance?.ShowInfo("E-mail de test envoyé.");
        }
        else Resultat(_testInfo, false, envoi.Erreur);
    }

    TMP_InputField LabeledInput(Transform parent, string label, string placeholder)
    {
        UIFactory.Text(parent, label, UITheme.Role.Libelle, UITheme.TexteSecondaire);
        return UIFactory.Input(parent, placeholder);
    }

    // ── Section Calendrier des factures (01/11) ────────────────────────────────
    // L'ancien calendrier figé du code, réglable par l'admin ; un locataire peut avoir les siens (fiche › Gestion
    // du loyer › Initialiser). Un utilisateur le lit sans pouvoir le changer. Textes : une phrase complète par
    // délai et un exemple daté (parcours BE11).

    TMP_Text _calendrierInfo;

    /// Revue 17 (B-12, lot G) : les phrases d'exemple du calendrier, pour une échéance au 1er décembre.
    public static string ExempleEnvoi(int jours) => $"Échéance le 1er décembre → envoi le {JourExemple(-jours)} ; l'alerte « à préparer » arrive une semaine avant.";
    public static string ExempleImpaye(int jours) => $"Échéance le 1er décembre → impayé le {JourExemple(jours)}, et le bouton « Rappel » apparaît dans le suivi.";
    static string JourExemple(int decalage)
    {
        var d = new DateTime(2026, 12, 1).AddDays(decalage);
        return (d.Day == 1 ? "1er" : d.Day.ToString()) + " " + d.ToString("MMMM", FacturePdfService.FrCulture);
    }

    void BuildCalendrier(Transform parent)
    {
        var body = UIFactory.Section(parent, "Calendrier des factures", CoVert, CoVertL);
        _calendrierInfo = UIFactory.Text(body.transform, "Réglé par l'administrateur.", UITheme.Role.Aide, UITheme.TexteSecondaire);
        UIFactory.Text(body.transform, "Le loyer est dû le jour choisi sur la fiche de chaque locataire (« Loyer demandé le 1 », "
            + "par exemple). Autour de cette échéance, " + Marque.Nom + " applique trois délais :", UITheme.Role.Aide, UITheme.TexteSecondaire);
        _dEnvoiAvant = LabeledInput(body.transform, "La facture de loyer part … jours avant l'échéance", "15");
        var exEnvoi = UIFactory.Text(body.transform, ExempleEnvoi(15), UITheme.Role.Aide, UITheme.TexteSecondaire);
        _dImpayeApres = LabeledInput(body.transform, "Sans règlement, la facture passe « Impayé » … jours après l'échéance", "15");
        var exImpaye = UIFactory.Text(body.transform, ExempleImpaye(15), UITheme.Role.Aide, UITheme.TexteSecondaire);
        // Revue 17 (B-12, lot G) : les deux exemples suivent le nombre tapé (avant : écrits pour 15 jours, faux avec 20).
        _dEnvoiAvant.onValueChanged.AddListener(t => exEnvoi.text = ExempleEnvoi(FacturationSuivi.Jours(t, 15)));
        _dImpayeApres.onValueChanged.AddListener(t => exImpaye.text = ExempleImpaye(FacturationSuivi.Jours(t, 15)));
        _dEcheanceAutres = LabeledInput(body.transform,
            "Les autres factures (charges, régularisation, dépôt) sont à payer … jours après leur date", "30");
        foreach (var f in new[] { _dEnvoiAvant, _dImpayeApres, _dEcheanceAutres })
            f.contentType = TMP_InputField.ContentType.IntegerNumber;
        UIFactory.Text(body.transform, "Un locataire peut avoir ses propres délais : fiche › Gestion du loyer › Initialiser.",
            UITheme.Role.Aide, UITheme.TexteSecondaire);
    }

    // ── Section Logo de la facture ─────────────────────────────────────────────

    void BuildLogo(Transform parent)
    {
        var body = UIFactory.Section(parent, "Logo de la facture", CoPetrole, CoPetroleL);
        UIFactory.Text(body.transform,
            "Le logo apparaît en haut des factures. Sans logo, le haut de la facture reste vide.",
            UITheme.Role.Aide, UITheme.TexteSecondaire);

        var previewBg = UIFactory.Panel("LogoPreview", body.transform, Color.white);
        UIFactory.Border(previewBg.gameObject);
        UIFactory.LE(previewBg.gameObject, minH: 130, prefH: 130);
        var imgGO = new GameObject("Img", typeof(RectTransform));
        imgGO.transform.SetParent(previewBg.transform, false);
        _logoPreview = imgGO.AddComponent<RawImage>();
        _logoPreview.raycastTarget = false;
        var irt = (RectTransform)imgGO.transform;
        irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(.5f, .5f);
        _logoAspect = imgGO.AddComponent<AspectRatioFitter>();
        _logoAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

        _logoInfo = UIFactory.Text(body.transform, "", UITheme.Role.Donnee, UITheme.TexteSecondaire);

        var row = UIFactory.HBox(body.transform, 8, false, "LogoBtns");
        var pick = UIFactory.Button(row.transform, "Choisir un logo…", CoPetroleL, CoPetrole, 40, UITheme.Role.Bouton);
        UIFactory.LE(pick.gameObject, flexW: 1);
        pick.onClick.AddListener(ChoisirLogo);
        // Retour du 25/10 : un client n'a pas à prendre le logo de CIPL ; « Retirer » = aucun logo.
        var reset = UIFactory.Button(row.transform, "Retirer le logo", UITheme.Carte, UITheme.TexteSecondaire, 40, UITheme.Role.Action);
        UIFactory.Border(reset.gameObject); UIFactory.LE(reset.gameObject, prefW: 240, flexW: 0);
        reset.onClick.AddListener(() => { R.logoPath = ""; R.sansLogo = true; ReglageService.Save(); RefreshLogo(); });
        _reserveAdmin.Add(row.gameObject);   // étape 9b : logo réservé à l'admin (décision du 11/10)
        // Revue 17 (D1-09) : dit à tous qui peut changer le logo ; en Drive partagé, le fichier suit les droits du Drive.
        UIFactory.Text(body.transform, "Seul un admin peut changer le logo. En mode « Drive partagé », ce sont les droits du Drive qui décident.",
            UITheme.Role.Aide, UITheme.TexteSecondaire);

        RefreshLogo();
    }

    void ChoisirLogo()
    {
#if UNITY_STANDALONE || UNITY_EDITOR
        var paths = SFB.StandaloneFileBrowser.OpenFilePanel(
            "Choisir un logo", "",
            new[] { new SFB.ExtensionFilter("Images", "png", "jpg", "jpeg") }, false);
        if (paths != null && paths.Length > 0 && !string.IsNullOrEmpty(paths[0]))
        {
            try
            {
                string dossier = Path.Combine(SaveLocationService.GetSaveRoot(), "Logo");
                Directory.CreateDirectory(dossier);
                string dest = Path.Combine(dossier, "logo" + Path.GetExtension(paths[0]));
                File.Copy(paths[0], dest, true);
                R.logoPath = DossiersDonnees.VersRelatif(dest);   // relatif : juste sur chaque PC du Drive partagé (étape 6b)
                ReglageService.Save();
                RefreshLogo();
            }
            catch (Exception e) { ConfirmDialog.Erreur("Logo : " + e.Message); }
        }
#endif
    }

    void RefreshLogo()
    {
        // 03/12 (« Le logo sort de l'application ») : sans logo choisi, aucun logo (avant : celui de la société familiale).
        string logo = DossiersDonnees.VersAbsolu(R.logoPath);
        var tex = !string.IsNullOrEmpty(logo) && File.Exists(logo) ? PhotoService.Charger(logo) : null;
        if (_logoPreview != null)
        {
            _logoPreview.texture = tex;
            _logoPreview.color = tex != null ? Color.white : new Color(1, 1, 1, 0);
        }
        if (_logoAspect != null && tex != null && tex.height > 0)
            _logoAspect.aspectRatio = (float)tex.width / tex.height;
        if (_logoInfo != null)
            _logoInfo.text = !string.IsNullOrEmpty(R.logoPath) ? "Logo personnalisé : " + Path.GetFileName(R.logoPath)
                           : "Aucun logo : cliquez sur « Choisir un logo… ».";
    }

    // ── Section RIB ────────────────────────────────────────────────────────────

    void BuildRibs(Transform parent)
    {
        var body = UIFactory.Section(parent, "RIB (comptes émetteurs)", CoBleu, CoBleuL);
        var listGO = UIFactory.VBox(body.transform, 8, 0, 0, 0, 0, "RibList");
        _ribList = listGO.transform;
        var add = UIFactory.Button(body.transform, "+  Ajouter un RIB", CoBleuL, CoBleu, 40, UITheme.Role.Bouton);
        add.onClick.AddListener(() => OpenRibForm(null));
        _reserveAdmin.Add(add.gameObject);   // étape 9b : RIB réservés à l'admin (décision du 11/10)
        RebuildRibList();
    }

    void RebuildRibList()
    {
        foreach (Transform c in _ribList) Destroy(c.gameObject);
        if (R.ribs.Count == 0)
            UIFactory.Text(_ribList, "Aucun RIB. Cliquez sur « Ajouter un RIB ».", UITheme.Role.Donnee, UITheme.TexteSecondaire);
        foreach (var rib in R.ribs)
        {
            var row = UIFactory.HBox(_ribList, 8, false, "RibRow");
            var rowBg = row.gameObject.AddComponent<Image>();
            rowBg.color = UITheme.Fond; rowBg.sprite = UIFactory.Rounded(); rowBg.type = Image.Type.Sliced;
            UIFactory.LE(row.gameObject, minH: 52);
            var pad = UIFactory.VBox(row.transform, 1, 10, 10, 6, 6, "info");
            UIFactory.LE(pad.gameObject, flexW: 1);
            string ribNom = string.IsNullOrWhiteSpace(rib.name) ? "(RIB sans nom)" : rib.name;
            UIFactory.Text(pad.transform, ribNom, UITheme.Role.Libelle, UITheme.TextePrincipal, true);
            UIFactory.Text(pad.transform, string.IsNullOrEmpty(rib.iban) ? "—" : rib.iban, UITheme.Role.Donnee, UITheme.TexteSecondaire);
            var rib2 = rib;
            if (!Admin) continue;   // étape 9b : lecture seule pour un utilisateur
            var edit = UIFactory.Button(row.transform, "Modifier", UITheme.Carte, UITheme.TextePrincipal, 34, UITheme.Role.Action);
            UIFactory.Border(edit.gameObject); UIFactory.LE(edit.gameObject, prefW: 90, flexW: 0);
            edit.onClick.AddListener(() => OpenRibForm(rib2));
            var del = UIFactory.Button(row.transform, "Supprimer", UITheme.AlerteClair, UITheme.AlerteTexte, 34, UITheme.Role.Action);
            UIFactory.LE(del.gameObject, prefW: 100, flexW: 0);
            del.onClick.AddListener(() =>
            {
                // Revue 16c (D6-07) : un RIB choisi pour les factures d'un locataire ne se supprime pas (ses factures
                // retombaient en silence sur le premier de la liste).
                var qui = LocatairesUtilisant(BatimentManager.Instance?.Batiments, i => i?.ribId, rib2.id);
                if (qui.Count > 0)
                {
                    ConfirmDialog.Erreur($"Ce RIB ne peut pas être supprimé : il est choisi pour les factures de {string.Join(", ", qui)}. "
                                         + "Choisissez-leur un autre RIB d'abord.");
                    return;
                }
                ConfirmDialog.Instance?.Show("Voulez-vous supprimer ce RIB ?", rib2.name,
                    () => { R.ribs.Remove(rib2); ReglageService.Save(); RebuildRibList(); }, "Supprimer");
            });
        }
    }

    /// Les locataires dont une facture (loyer, régularisation, refacturation, dépôt) référence `id` par `champ`
    /// (revue 16c, D6-07).
    public static List<string> LocatairesUtilisant(IEnumerable<Batiment> bats, Func<FactureInfo, string> champ, string id)
    {
        var res = new List<string>();
        if (string.IsNullOrEmpty(id)) return res;
        foreach (var b in bats ?? Enumerable.Empty<Batiment>())
            foreach (var l in b?.locataireDuBatiment ?? new List<Locataire>())
                if (l != null && !res.Contains(l.Name)
                    && new[] { "Loyer", "Regul", "Refac", "Depot" }.Any(t => champ(l.FactureInfoDe(t)) == id))
                    res.Add(l.Name);
        return res;
    }

    /// Retour du 25/10 : saisie contrôlée (RegleRib) ; un refus rouvre la fenêtre telle que remplie,
    /// la zone en cause en rouge. Un n° de RIB laissé vide se remplit d'après l'IBAN.
    void OpenRibForm(RibData existing, RibData saisie = null, string[] fautes = null)
    {
        var rib = existing ?? new RibData();
        var v = saisie ?? rib;
        Modal(existing == null ? "Nouveau RIB" : "Modifier le RIB", body =>
        {
            // Revue 17 (D6-21) : exemples neutres et non valides (clé IBAN fausse : RegleRib les refuse tels quels), plus le compte de CIPL.
            var fName = ModalField(body, "Nom du RIB (titre affiché dans la liste)", v.name, "Compte loyers");
            var fTit = ModalField(body, "Titulaire", v.titulaire, "SCI Exemple");
            var fDom = ModalField(body, "Domiciliation", v.domiciliation, "Banque, agence (guichet)");
            var fRib = ModalField(body, "RIB", v.rib, "12345 67890 00012345678 12");
            var fIban = ModalField(body, "IBAN", v.iban, "FR76 1234 5678 9012 3456 7890 123");
            var fBic = ModalField(body, "BIC", v.bic, "ABCDFRPPXXX");
            var zones = new EcransCloud.Zones();
            zones.Ajouter(RegleRib.ChampTitulaire, fTit); zones.Ajouter(RegleRib.ChampRib, fRib);
            zones.Ajouter(RegleRib.ChampIban, fIban); zones.Ajouter(RegleRib.ChampBic, fBic);
            zones.Montrer(fautes);
            return () =>
            {
                var lu = new RibData { name = fName.text, titulaire = fTit.text, domiciliation = fDom.text, rib = fRib.text, iban = fIban.text, bic = fBic.text };
                if (string.IsNullOrWhiteSpace(lu.rib)) lu.rib = RegleRib.RibDepuisIban(lu.iban) ?? "";
                string refus = RegleRib.Refus(lu.titulaire, lu.rib, lu.iban, lu.bic, out var champs);
                if (refus != null) { ConfirmDialog.Erreur(refus, () => OpenRibForm(existing, lu, champs)); return; }
                rib.name = lu.name; rib.titulaire = lu.titulaire; rib.domiciliation = lu.domiciliation;
                rib.rib = lu.rib; rib.iban = lu.iban; rib.bic = lu.bic;
                if (existing == null) R.ribs.Add(rib);
                ReglageService.Save(); RebuildRibList();
            };
        });
    }

    // ── Section Entêtes ────────────────────────────────────────────────────────

    void BuildEntetes(Transform parent)
    {
        var body = UIFactory.Section(parent, "Entêtes (modèles de texte)", CoAmbre, CoAmbreL);
        var listGO = UIFactory.VBox(body.transform, 8, 0, 0, 0, 0, "EnteteList");
        _enteteList = listGO.transform;
        var add = UIFactory.Button(body.transform, "+  Ajouter un entête", CoAmbreL, CoAmbre, 40, UITheme.Role.Bouton);
        add.onClick.AddListener(() => OpenEnteteForm(null));
        RebuildEnteteList();
    }

    void RebuildEnteteList()
    {
        foreach (Transform c in _enteteList) Destroy(c.gameObject);
        if (R.entetes.Count == 0)
            UIFactory.Text(_enteteList, "Aucun entête. Cliquez sur « Ajouter un entête ».", UITheme.Role.Aide, UITheme.TexteSecondaire);
        foreach (var ent in R.entetes)
        {
            var row = UIFactory.HBox(_enteteList, 8, false, "EnteteRow");
            var rowBg = row.gameObject.AddComponent<Image>();
            rowBg.color = UITheme.Fond; rowBg.sprite = UIFactory.Rounded(); rowBg.type = Image.Type.Sliced;
            UIFactory.LE(row.gameObject, minH: 52);
            var pad = UIFactory.VBox(row.transform, 1, 10, 10, 6, 6, "info");
            UIFactory.LE(pad.gameObject, flexW: 1);
            string entNom = string.IsNullOrWhiteSpace(ent.nom) ? "(entête sans nom)" : ent.nom;
            UIFactory.Text(pad.transform, entNom, UITheme.Role.Libelle, UITheme.TextePrincipal, true);
            var preview = (ent.texte ?? "").Replace("\n", " ");
            if (preview.Length > 70) preview = preview.Substring(0, 70) + "…";
            UIFactory.Text(pad.transform, preview, UITheme.Role.Donnee, UITheme.TexteSecondaire);
            var ent2 = ent;
            var edit = UIFactory.Button(row.transform, "Modifier", UITheme.Carte, UITheme.TextePrincipal, 34, UITheme.Role.Action);
            UIFactory.Border(edit.gameObject); UIFactory.LE(edit.gameObject, prefW: 90, flexW: 0);
            edit.onClick.AddListener(() => OpenEnteteForm(ent2));
            var del = UIFactory.Button(row.transform, "Supprimer", UITheme.AlerteClair, UITheme.AlerteTexte, 34, UITheme.Role.Action);
            UIFactory.LE(del.gameObject, prefW: 100, flexW: 0);
            del.onClick.AddListener(() =>
            {
                var qui = LocatairesUtilisant(BatimentManager.Instance?.Batiments, i => i?.enteteId, ent2.id);   // revue 16c, D6-07
                if (qui.Count > 0)
                {
                    ConfirmDialog.Erreur($"Cet entête ne peut pas être supprimé : il est choisi pour les factures de {string.Join(", ", qui)}. "
                                         + "Choisissez-leur un autre entête d'abord.");
                    return;
                }
                ConfirmDialog.Instance?.Show("Voulez-vous supprimer cet entête ?", ent2.nom,
                    () => { R.entetes.Remove(ent2); ReglageService.Save(); RebuildEnteteList(); }, "Supprimer");
            });
        }
    }

    void OpenEnteteForm(EnteteData existing)
    {
        var ent = existing ?? new EnteteData();
        Modal(existing == null ? "Nouvel entête" : "Modifier l'entête", body =>
        {
            var fNom = ModalField(body, "Nom du modèle", ent.nom, "Bail trimestriel…");
            UIFactory.Text(body.transform, "Texte  —  tape « / » pour insérer une variable", UITheme.Role.Libelle, UITheme.TexteSecondaire);
            var fTexte = UIFactory.Input(body.transform, "Conformément au bail…  (tape / pour une variable)", 120, true);
            fTexte.text = ent.texte ?? "";
            SlashAutocomplete.Attach(fTexte);
            return () =>
            {
                ent.nom = fNom.text; ent.texte = fTexte.text;
                if (existing == null) R.entetes.Add(ent);
                ReglageService.Save(); RebuildEnteteList();
            };
        });
    }

    // ── Section Listes de charges ──────────────────────────────────────────────

    Transform _listesList;

    void BuildListesCharges(Transform parent)
    {
        var body = UIFactory.Section(parent, "Listes de charges", CoTaupe, CoTaupeL);
        UIFactory.Text(body.transform,
            "Par défaut, toutes les charges forment une seule liste, régularisée à une date. "
            + "Une liste ajoutée ici (ex. « Taxe foncière ») est régularisée à part : on la choisit "
            + "en créant la charge, et chaque locataire à provision a pour elle sa propre date et sa propre provision.",
            UITheme.Role.Aide, UITheme.TexteSecondaire);
        var listGO = UIFactory.VBox(body.transform, 8, 0, 0, 0, 0, "ListesChargesList");
        _listesList = listGO.transform;
        var add = UIFactory.Button(body.transform, "+  Ajouter une liste de charges", CoTaupeL, CoTaupe, 40, UITheme.Role.Bouton);
        add.onClick.AddListener(() => OpenListeForm(null));
        RebuildListesCharges();
    }

    void RebuildListesCharges()
    {
        foreach (Transform c in _listesList) Destroy(c.gameObject);

        // Liste générale : toujours présente — renommable, jamais supprimable.
        LigneListe(ListesCharges.NomGenerale + "  (liste par défaut)",
            () => Modal("Renommer la liste par défaut", body =>
            {
                var fNom = ModalField(body, "Nom de la liste", ListesCharges.NomGenerale, ListesCharges.NomGeneraleDefaut);
                return () =>
                {
                    R.nomListeGenerale = string.IsNullOrWhiteSpace(fNom.text) ? ListesCharges.NomGeneraleDefaut : fNom.text.Trim();
                    ReglageService.Save(); RebuildListesCharges();
                };
            }),
            null);

        foreach (var l in R.listesCharges)
        {
            var l2 = l;
            LigneListe(string.IsNullOrWhiteSpace(l.nom) ? "(sans nom)" : l.nom,
                () => OpenListeForm(l2),
                () => SupprimerListe(l2));
        }
    }

    /// Refusée tant qu'un locataire à provision doit une charge de cette liste ; sinon
    /// avertissement, puis ses charges basculent dans la générale (l'historique reste).
    void SupprimerListe(ListeCharges liste)
    {
        if (ConfirmDialog.Instance == null) return;
        var bps = (BatimentManager.Instance?.BatimentPrefab ?? new List<BatimentPrefab>()).Where(bp => bp != null).ToList();
        var bats = bps.Select(bp => bp.getBatiment()).Where(b => b != null).ToList();

        var debiteurs = ListesCharges.Debiteurs(bats, liste.id);
        if (debiteurs.Count > 0)
        {
            // Revue 17 (D10-12, lot F) : un refus, au centre, avec un seul « OK » (avant : « Compris » et « Annuler » pour la même chose).
            ConfirmDialog.Erreur($"Impossible de supprimer « {liste.nom} ».\n\n"
                + "Ces locataires doivent encore des charges de cette liste :\n"
                + string.Join("\n", debiteurs.Take(8).Select(d => $"• {d.loc.Name} ({d.bat.Name}) : {string.Join(", ", d.dues.Select(c => c.nom))}"))
                + (debiteurs.Count > 8 ? "\n• …" : "")
                + "\n\nFaites la régularisation de cette liste et attendez son paiement avant de la supprimer.");
            return;
        }

        int nb = bats.Sum(b => b.charges?.Count(c => c != null && c.listeId == liste.id) ?? 0);
        ConfirmDialog.Instance.Show($"Supprimer la liste « {liste.nom} » ?",
            (nb > 0 ? $"Ses {nb} charge(s) passent dans « {ListesCharges.NomGenerale} » : elles restent dans l'historique des charges.\n\n"
                    : "Aucune charge n'est rangée dans cette liste.\n\n")
            + "Les dates et provisions saisies pour elle chez les locataires sont retirées.",
            // Sur le cloud : tous les bâtiments sont réservés le temps de l'opération (revue 16c, D2-08 : avant, on lisait
            // les verrous puis on écrivait N bâtiments sans en tenir aucun ; un collègue pouvait en prendre un entre-temps,
            // et la liste quittait les Réglages avec des charges encore rangées dedans). Tout ou rien, refus nommé sinon.
            () =>
            {
                bool tenu = true;
                EcritureCloud.Reserver(bats.Select(b => ("batiment", b.id, b.Name)).ToArray(), "réglages", async () =>
                {
                    try
                    {
                        foreach (var b in bats)
                        {
                            ListesCharges.BasculerVersGenerale(b, liste.id);
                            BatimentManager.Instance.SaveBatiment(b);
                        }
                        await EcritureCloud.Attendre();   // la liste ne quitte les Réglages qu'une fois les bâtiments écrits
                        // Revue 17 (D2-24, lot D) : Attendre finit aussi après un refus (« version », fiche supprimée) ou une coupure (fiche
                        // en attente de connexion) : la liste quittait alors les Réglages avec des charges encore rangées dedans.
                        if (SessionCloud.Active && bats.Any(x => !EcritureCloud.AJour(x)))
                        {
                            ConfirmDialog.Erreur($"La liste « {liste.nom} » n'est pas supprimée : un bâtiment n'a pas pu être enregistré. " +
                                                 "Dans les Réglages, rien n'est modifié : réessayez.");
                            return;
                        }
                        R.listesCharges.Remove(liste);
                        ReglageService.Save();
                        RebuildListesCharges();
                    }
                    finally { tenu = false; }
                }, () => tenu);
            }, "Supprimer");
    }

    /// Une ligne de la liste : nom, « Renommer », et « Supprimer » si `supprimer`
    /// n'est pas null. Marges intérieures, et boutons à la largeur de leur libellé :
    /// à largeur fixe, « Renommer » passait sur deux lignes à cette taille de texte.
    void LigneListe(string nom, Action renommer, Action supprimer)
    {
        var row = UIFactory.HBox(_listesList, 8, false, "ListeRow");
        row.padding = new RectOffset(14, 8, 6, 6);
        var bg = row.gameObject.AddComponent<Image>();
        bg.color = UITheme.Fond; bg.sprite = UIFactory.Rounded(); bg.type = Image.Type.Sliced;
        UIFactory.LE(row.gameObject, minH: 46);

        var t = UIFactory.Text(row.transform, nom, UITheme.Role.Libelle, UITheme.TextePrincipal, true);
        UIFactory.LE(t.gameObject, flexW: 1);

        var edit = UIFactory.Button(row.transform, "Renommer", UITheme.Carte, UITheme.TextePrincipal, 34, UITheme.Role.Action);
        UIFactory.Border(edit.gameObject);
        UIFactory.LargeurDuTexte(edit);
        edit.onClick.AddListener(() => renommer());

        // Supprimer une liste touche tous les bâtiments : admin seulement (étape 9b, décision du 11/10).
        if (supprimer == null || !Admin) return;
        var del = UIFactory.Button(row.transform, "Supprimer", UITheme.AlerteClair, UITheme.AlerteTexte, 34, UITheme.Role.Action);
        UIFactory.LargeurDuTexte(del);
        del.onClick.AddListener(() => supprimer());
    }

    void OpenListeForm(ListeCharges existing)
    {
        var liste = existing ?? new ListeCharges();
        Modal(existing == null ? "Nouvelle liste de charges" : "Renommer la liste", body =>
        {
            var fNom = ModalField(body, "Nom de la liste", liste.nom, "Taxe foncière…");
            return () =>
            {
                if (string.IsNullOrWhiteSpace(fNom.text)) return;
                liste.nom = fNom.text.Trim();
                if (existing == null) R.listesCharges.Add(liste);
                ReglageService.Save(); RebuildListesCharges();
            };
        });
    }

    // ── Section Textes fixes ───────────────────────────────────────────────────

    // ── TVA sur les loyers (02/11) : l'option du bailleur, par entreprise ; chaque bail peut déroger (Gestion du loyer) ──
    void BuildTva(Transform parent)
    {
        var body = UIFactory.Section(parent, "TVA sur les loyers", CoVert, CoVertL);
        _tvaSoumis = UIFactory.Toggle(body.transform, "Loyers soumis à TVA par défaut (option du bailleur ; chaque bail peut en décider autrement dans Gestion du loyer)", true);
        UIFactory.Text(body.transform, "Taux de TVA (%)", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _tvaTauxEntreprise = UIFactory.Input(body.transform, "20");
        // Revue 17 (D5-25, coutures ; décision du 09/11) : le régime de TVA de l'entreprise (débits ou encaissements) décide de la
        // mention proposée sur une facture ; avant, « débits » d'office pour tous (MentionTva.ParDefaut).
        UIFactory.Text(body.transform, "Mention TVA par défaut", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _mentionTvaDefaut = UIDropdown.Create(body.transform, MentionTva.Libelles.GetRange(MentionTva.Debits, 2), null, 0, null);
        UIFactory.Text(body.transform,
            "Chaque bail peut déroger dans Gestion du loyer (comme l'entreprise, oui, non) avec son propre taux, et chaque facture peut "
            + "changer le taux. Un bail exonéré est facturé sans TVA, avec la mention des Textes fixes, et ne part pas par la plateforme. "
            + "La mention par défaut est proposée sur une facture (loyer, régularisation, refacturation) tant que ce type de facture "
            + "n'a jamais été enregistré pour ce locataire ; chaque facture peut en changer."
            // Revue 17 (D6-23, coutures, reprise) : les deux cas du formulaire du dépôt (FactureDepotPanel.LoadIntoUI), que l'aide ne disait pas.
            + " Un décompte de sortie neuf la propose aussi ; le dépôt de garantie, sans TVA, propose « Aucune mention ».",
            UITheme.Role.Aide, UITheme.TexteSecondaire);
    }

    void BuildTextes(Transform parent)
    {
        var body = UIFactory.Section(parent, "Textes fixes", CoTaupe, CoTaupeL);
        UIFactory.Text(body.transform, "Lieu d'émission (« Toulouse, le 29 septembre 2026 » sur tous les documents ; vide : la date seule)",
            UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _lieuEmission = UIFactory.Input(body.transform, "Ville");
        UIFactory.Text(body.transform, "Phrase de retard / pénalités", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _phraseRetard = UIFactory.Input(body.transform, "En cas de retard…", 90, true);
        // Demande du 04/11 : la tournure de la phrase sur l'escompte, obligatoire (vide : la phrase d'usine revient).
        UIFactory.Text(body.transform, "Phrase sur l'escompte (obligatoire : vide, la phrase d'usine revient)", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _phraseEscompte = UIFactory.Input(body.transform, FactureEn16931.SansEscompte, 46, true);
        UIFactory.Text(body.transform, "Mention d'exonération de TVA (baux exonérés)", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _mentionExoneration = UIFactory.Input(body.transform, Tva.ExonerationDefaut, 46, true);
        UIFactory.Text(body.transform, "Bas de page (mentions société)", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _basDePage = UIFactory.Input(body.transform, "SAS au capital…", 90, true);

        // Phrases de BASE : une facture peut les remplacer pour elle seule, dans son
        // panneau. Changer la base ici touche toutes celles qui ne l'ont pas fait.
        UIFactory.Text(body.transform, "Mention « TVA payée sur les débits »", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _tvaDebits = UIFactory.Input(body.transform, FacturePdfService.TvaDebitDefaut, 46, true);
        SlashAutocomplete.Attach(_tvaDebits);
        UIFactory.Text(body.transform, "Mention « TVA payée sur les encaissements »", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        _tvaEncaissements = UIFactory.Input(body.transform, FacturePdfService.TvaEncaissementsDefaut, 46, true);
        SlashAutocomplete.Attach(_tvaEncaissements);

        // La phrase de retard et le bas de page s'impriment à l'identique sur les
        // quatre types de facture. Les phrases de l'explication du dépôt, elles, se
        // règlent dans le panneau de la facture de dépôt — elles appartiennent au
        // document, pas à l'entreprise.
        UIFactory.Text(body.transform,
            "Les mentions TVA sont les phrases de base : chaque facture choisit la sienne "
            + "et peut la reformuler pour elle seule. Les textes propres à un type de facture "
            + "(explication du dépôt de garantie…) se modifient dans le panneau de la facture concernée.",
            UITheme.Role.Aide, UITheme.TexteSecondaire);
    }

    // ── Section Modèles d'e-mail (décision du 31/10) ───────────────────────────
    // Chaque e-mail part de son modèle ; dans un formulaire de facture, le texte se modifie pour cette facture
    // seule (EmailService.Modele). Un essai part vers l'adresse d'expédition, avec des valeurs d'exemple.

    void BuildModelesEmail(Transform parent)
    {
        var body = UIFactory.Section(parent, "Modèles d'e-mail", CoTaupe, CoTaupeL);
        UIFactory.Text(body.transform,
            "Chaque e-mail part de son modèle. Dans un formulaire de facture, le texte se modifie pour cette facture "
            + "seule ; une facture dont on n'a pas changé le texte suit le modèle, même modifié plus tard. "
            + "« M'envoyer un essai » l'envoie à l'adresse d'expédition (Intégrations › E-mail), avec des valeurs d'exemple.",
            UITheme.Role.Aide, UITheme.TexteSecondaire);
        (_factureObjet, _factureCorps) = BlocModele(body.transform, "E-mail de facture (avec le PDF)",
            "Les quatre types de facture. Tapez « / » pour les variables.",
            EmailService.ObjetDefaut, EmailService.CorpsDefaut, true, RemplirFacture);
        // Revue 17 (D5-10, lot 13) : la régularisation et la refacturation suivent la même règle que le loyer.
        (_copieObjet, _copieCorps) = BlocModele(body.transform, "E-mail de facture — copie (facture transmise par la plateforme)",
            "Jusqu'au 31 août 2027, pour un loyer, une régularisation ou une refacturation qui part aussi par la plateforme agréée : "
            + "la facture électronique fait foi, cet e-mail en joint la copie PDF. Tapez « / » pour les variables.",
            EmailService.CopieObjetDefaut, EmailService.CopieCorpsDefaut, true, RemplirFacture);
        (_notifObjet, _notifCorps) = BlocModele(body.transform, "E-mail de notification — facture transmise par la plateforme",
            "À partir du 1er septembre 2027, un loyer, une régularisation ou une refacturation qui part par la plateforme agréée n'est "
            + "plus envoyé en PDF : ce message prévient le locataire, une fois la facture acceptée. D'ici là, c'est l'e-mail « copie » "
            + "ci-dessus qui part.",
            EmailService.NotifObjetDefaut, EmailService.NotifCorpsDefaut, true, RemplirFacture);
        (_rappelObjet, _rappelCorps) = BlocModele(body.transform, "Rappel d'impayé",
            "Le brouillon ouvert dans votre messagerie, que vous relisez avant de l'envoyer. {reste} : ce qui reste à "
            + "payer ; {retard} : la phrase de retard (Textes fixes).",
            EmailService.RappelObjetDefaut, EmailService.RappelCorpsDefaut, true, RemplirFacture,
            "Rappel d'impayé");   // Revue 17 (D6-08) : {reste} n'est proposé que dans le rappel, le seul qui le remplace
    }

    /// L'e-mail d'invitation d'un collègue, sur la page Utilisateurs (remarque du 31/10), avec ses propres variables.
    void BuildModeleInvitation(Transform parent)
    {
        var body = UIFactory.Section(parent, "E-mail d'invitation", CoTaupe, CoTaupeL);
        (_invitObjet, _invitCorps) = BlocModele(body.transform, "Invitation d'un collègue",
            "Le message envoyé quand vous invitez quelqu'un ci-dessus. Ses variables : {invitant}, {entreprise}, {code}, "
            + "{expire}, {lien.windows}, {mac} (la ligne du lien Mac, retirée tant que la version Mac n'existe pas).",
            UtilisateursCloud.InvitationObjetDefaut, UtilisateursCloud.InvitationCorpsDefaut, false,
            s => UtilisateursCloud.Remplir(s, "Agathe (essai)", string.IsNullOrWhiteSpace(_entrepriseNom.text) ? "votre entreprise" : _entrepriseNom.text.Trim(),
                                           "ESSAI-0000", DateTime.Today.AddDays(7)));
    }

    (TMP_InputField objet, TMP_InputField corps) BlocModele(Transform parent, string titre, string aide,
        string objetDefaut, string corpsDefaut, bool variables, Func<string, string> remplir, params string[] groupes)
    {
        UIFactory.Text(parent, titre, UITheme.Role.Libelle, UITheme.TexteSecondaire);
        UIFactory.Text(parent, aide, UITheme.Role.Aide, UITheme.TexteSecondaire);
        var objet = UIFactory.Input(parent, objetDefaut);
        var corps = UIFactory.Input(parent, corpsDefaut, 110, true);
        if (variables) { SlashAutocomplete.Attach(objet, groupes); SlashAutocomplete.Attach(corps, groupes); }
        var essai = UIFactory.Button(parent, "M'envoyer un essai", UITheme.Carte, UITheme.TextePrincipal, 42, UITheme.Role.Bouton);
        UIFactory.Border(essai.gameObject);
        var info = UIFactory.Text(parent, "", UITheme.Role.Aide, UITheme.TexteSecondaire);
        _essais.Add(essai);
        essai.onClick.AddListener(() => Essai(essai, info,
            remplir(FacturePdfService.Texte(objet.text, objetDefaut)), remplir(FacturePdfService.Texte(corps.text, corpsDefaut))));
        return (objet, corps);
    }

    /// Une facture d'exemple pour les essais (le rappel y voit 400 € restant à payer sur 1 000 €).
    static string RemplirFacture(string s) => FactureVarResolver.Resolve(s, new Locataire { Name = "Locataire d'exemple" }, null,
        new FactureContext
        {
            date = DateTime.Today, numero = "2026/10003", periode = "Loyer Février 2026",
            loyerHT = 833.33f, tva = 166.67f, ttc = 1000f, echeance = "01/02/2026", reste = 400f,
        });

    void Essai(Button bouton, TMP_Text info, string objet, string corps)
    {
        string manque = EmailService.CeQuiManque();
        if (manque != null) { Resultat(info, false, manque); return; }
        string destinataire = R.smtp.fromEmail;
        bouton.interactable = false;
        info.color = UITheme.TexteSecondaire;
        info.text = $"Envoi en cours vers {destinataire}…";
        StartCoroutine(AttendreEssai(EmailService.Envoyer(destinataire, "[Essai] " + objet, corps), bouton, info, destinataire));
    }

    IEnumerator AttendreEssai(EmailService.Envoi envoi, Button bouton, TMP_Text info, string destinataire)
    {
        while (!envoi.Termine) yield return null;
        bouton.interactable = true;
        if (envoi.Succes) Resultat(info, true, $"Essai envoyé à {destinataire} (regardez aussi les indésirables).");
        else Resultat(info, false, envoi.Erreur);
    }

    // ── Section Affichage ──────────────────────────────────────────────────────

    // Les boutons de taille sont reconstruits à chaque changement pour que le
    // palier courant reste visible : c'est le seul retour que l'écran donne.
    Transform _taillesRow;

    void BuildAffichage(Transform parent)
    {
        var body = UIFactory.Section(parent, "Taille de l'affichage", CoPetrole, CoPetroleL);
        UIFactory.Text(body.transform,
            "Agrandit ou réduit toute l'interface : texte, champs et boutons ensemble. Un clic montre le résultat ; « Enregistrer » le garde, "
            + "sinon l'ancienne taille revient à la fermeture des Réglages. Ce choix vaut pour ce PC seulement.",
            UITheme.Role.Aide, UITheme.TexteSecondaire);

        _taillesRow = UIFactory.HBox(body.transform, 8, false, "Tailles").transform;
        RefreshTailles();
    }

    void RefreshTailles()
    {
        if (_taillesRow == null) return;
        foreach (Transform t in _taillesRow) Destroy(t.gameObject);

        float courant = UIZoom.Facteur;
        foreach (float p in UIZoom.Paliers)
        {
            bool actif = Mathf.Abs(p - courant) < 0.01f;
            var b = UIFactory.Button(_taillesRow,
                Mathf.RoundToInt(p * 100f) + " %",
                actif ? CoPetrole : UITheme.Carte,
                actif ? Color.white : UITheme.TextePrincipal,
                40, UITheme.Role.Bouton);
            if (!actif) UIFactory.Border(b.gameObject);
            UIFactory.LE(b.gameObject, flexW: 1);

            float valeur = p;   // capture par copie, sinon tous les boutons posent le dernier palier
            b.onClick.AddListener(() => { UIZoom.Apercu(valeur); RefreshTailles(); });   // décision du 22/11 : aperçu, gardé par « Enregistrer »
        }
    }

    // ── Section Sauvegarde ─────────────────────────────────────────────────────

    void BuildSauvegarde(Transform parent)
    {
        var body = UIFactory.Section(parent, "Emplacement de sauvegarde", CoPetrole, CoPetroleL);
        _sectionSauvegarde = body.transform.parent.gameObject;
        _savePath = UIFactory.Text(body.transform, "", UITheme.Role.Donnee, UITheme.TexteSecondaire);

        var row = UIFactory.HBox(body.transform, 8, false, "SaveBtns");
        var change = UIFactory.Button(row.transform, "Changer l'emplacement", CoPetroleL, CoPetrole, 40, UITheme.Role.Bouton);
        UIFactory.LE(change.gameObject, flexW: 1);
        change.onClick.AddListener(() => FermetureGuard.ConfirmerPerteSaisies(
            "Changer d'emplacement", () => { if (SaveIO.ChangeLocation()) LoadIntoUI(); }));

        var open = UIFactory.Button(row.transform, "Ouvrir le dossier", UITheme.Carte, UITheme.TextePrincipal, 40, UITheme.Role.Action);
        UIFactory.Border(open.gameObject); UIFactory.LE(open.gameObject, prefW: 160, flexW: 0);
        open.onClick.AddListener(SaveIO.OpenFolder);

        var reset = UIFactory.Button(body.transform, "Réinitialiser (emplacement par défaut)", UITheme.Carte, UITheme.TexteSecondaire, 36, UITheme.Role.Action);
        UIFactory.Border(reset.gameObject);
        reset.onClick.AddListener(() => FermetureGuard.ConfirmerPerteSaisies(
            "Revenir à l'emplacement par défaut", () => { SaveIO.ResetToDefault(); LoadIntoUI(); }));
    }

    // ── Section Documents (étape 6b, maquette validée le 14/10) ───────────────

    Transform _docsBody;
    GameObject _sectionDocuments, _sectionSauvegarde;

    void BuildDocuments(Transform parent)
    {
        var body = UIFactory.Section(parent, "Documents", CoPetrole, CoPetroleL);
        _docsBody = body.transform;
        _sectionDocuments = body.transform.parent.gameObject;
    }

    void RefreshDocuments()
    {
        if (_docsBody == null) return;
        foreach (Transform c in _docsBody) Destroy(c.gameObject);
        var e = SessionCloud.Entreprise;
        if (e == null) return;
        bool admin = e.EstAdmin, drive = e.ModeDrive;

        // Rangement : choix de l'admin, en lecture pour les autres.
        UIFactory.Text(_docsBody, "Rangement des documents", UITheme.Role.Donnee, UITheme.TextePrincipal, true);
        var modes = UIFactory.HBox(_docsBody, 8, false, "Modes");
        PuceDoc(modes.transform, "Dans " + Marque.Nom, !drive, admin && drive ? () => Agir(DemarrageCloud.PasserEnCipl) : (Action)null);
        PuceDoc(modes.transform, "Drive partagé", drive, admin && !drive ? () => Agir(DemarrageCloud.PasserEnDrive) : (Action)null);
        UIFactory.LE(UIFactory.Rect("Espace", modes.transform).gameObject, flexW: 1);
        UIFactory.Text(_docsBody, drive
            ? "Les documents sont dans un dossier OneDrive, Google Drive ou SharePoint que vous partagez déjà. " + Marque.Nom + " y écrit, le Drive les recopie chez chacun. Le cloud de " + Marque.Nom + " en garde la copie de référence."
            : "Chaque ordinateur reçoit sa copie des documents depuis le cloud de " + Marque.Nom + ".", UITheme.Role.Aide, UITheme.TexteSecondaire);
        if (drive && admin) BoutonDoc(UIFactory.HBox(_docsBody, 8, false, "Partage").transform, "Changer le dossier partagé…", () => Agir(DemarrageCloud.PasserEnDrive));
        if (!admin) UIFactory.Text(_docsBody, "Seul un administrateur peut changer le rangement.", UITheme.Role.Aide, UITheme.TexteSecondaire);

        // Sur cet ordinateur.
        UIFactory.Text(_docsBody, "Sur cet ordinateur", UITheme.Role.Donnee, UITheme.TextePrincipal, true);
        string type = DemarrageCloud.TypeDossier(e.id);
        bool horsDrive = drive && type == DossierEntreprise.HorsDrive;
        string etat = !drive ? (DossierEntreprise.Meme(SaveLocationService.GetSaveRoot(), DemarrageCloud.DossierLocal(e)) ? "Dossier de " + Marque.Nom : "Choisi à la main")
                    : type == DossierEntreprise.DriveAuto ? "Trouvé automatiquement"
                    : type == DossierEntreprise.DriveMain ? "Choisi à la main"
                    : "Hors du Drive : ce PC reçoit lui-même les documents";
        var ligneEtat = UIFactory.HBox(_docsBody, 8, false, "Etat");
        ObjectifsTableau.Pastille(ligneEtat.transform, etat,
            horsDrive ? new Color32(0xFA, 0xEE, 0xDA, 0xFF) : new Color32(0xEA, 0xF3, 0xDE, 0xFF),
            horsDrive ? new Color32(0x63, 0x38, 0x06, 0xFF) : new Color32(0x27, 0x50, 0x0A, 0xFF));
        UIFactory.LE(UIFactory.Rect("Espace", ligneEtat.transform).gameObject, flexW: 1);
        UIFactory.Text(_docsBody, SaveLocationService.GetSaveRoot(), UITheme.Role.Aide, UITheme.TexteSecondaire);
        if (drive) UIFactory.Text(_docsBody, "Chaque ordinateur range le Drive à sa façon : " + Marque.Nom + " retrouve ce dossier tout seul.",
                                  UITheme.Role.Aide, UITheme.TexteSecondaire);
        var boutons = UIFactory.HBox(_docsBody, 8, false, "Boutons");
        if (drive)
        {
            BoutonDoc(boutons.transform, "Rechercher à nouveau", () => Agir(DemarrageCloud.RechercherDossier));
            BoutonDoc(boutons.transform, "Choisir à la main…", () => Agir(DemarrageCloud.ChoisirDossierPartage));
        }
        else BoutonDoc(boutons.transform, "Changer de dossier…", () => Agir(DemarrageCloud.ChangerDossierLocal));
        BoutonDoc(boutons.transform, "Ouvrir le dossier", SaveIO.OpenFolder);
        UIFactory.LE(UIFactory.Rect("Espace", boutons.transform).gameObject, flexW: 1);
    }

    /// Choix du mode : pleine couleur s'il est retenu ; cliquable seulement pour l'admin.
    void PuceDoc(Transform parent, string texte, bool choisi, Action clic)
    {
        var b = UIFactory.Button(parent, texte, choisi ? CoPetrole : UITheme.Carte, choisi ? Color.white : UITheme.TextePrincipal,
                                 34, UITheme.Role.Action, choisi);
        if (!choisi) UIFactory.Border(b.gameObject);
        UIFactory.LargeurDuTexte(b);
        if (clic != null) b.onClick.AddListener(() => clic());
    }

    void BoutonDoc(Transform parent, string texte, Action clic)
    {
        var b = UIFactory.Button(parent, texte, UITheme.Carte, UITheme.TextePrincipal, 38, UITheme.Role.Action, false);
        UIFactory.Border(b.gameObject);
        UIFactory.LargeurDuTexte(b);
        b.onClick.AddListener(() => clic());
    }

    /// Un changement de dossier relit l'entreprise : Réglages se ferme, ses valeurs venant de l'ancien dossier.
    void Agir(Action action) =>
        FermetureGuard.ConfirmerPerteSaisies("Changer le dossier des documents", () => { Close(); action(); });

    // ── Chargement / sauvegarde des valeurs ────────────────────────────────────

    void LoadIntoUI()
    {
        // Sur le cloud, la section Documents remplace l'emplacement de sauvegarde (étape 6b).
        if (_sectionDocuments != null) _sectionDocuments.SetActive(SessionCloud.Active);
        if (_sectionSauvegarde != null) _sectionSauvegarde.SetActive(!SessionCloud.Active);
        RefreshDocuments();
        _utilisateurs?.Rafraichir();
        _abonnement?.Rafraichir();
        _export?.Rafraichir();
        ConstruireOnglets();
        bool admin = Admin;
        foreach (var go in _reserveAdmin) if (go != null) go.SetActive(admin);
        _entrepriseNom.interactable = admin;   // étape 9c1 : onglet Entreprise en lecture pour un utilisateur
        _reglePar.gameObject.SetActive(!admin);
        _reglePar.text = $"Envoi des factures : par e-mail ({(string.IsNullOrEmpty(R.smtp.fromEmail) ? "adresse non réglée" : R.smtp.fromEmail)})"
                         + ". Réglé par l'administrateur.";
        _entrepriseNom.text = R.entrepriseNom ?? "";
        RefreshSiret();
        _dEnvoiAvant.text = R.envoiAvantJours.ToString();
        _dImpayeApres.text = R.impayeApresJours.ToString();
        _dEcheanceAutres.text = R.echeanceAutresJours.ToString();
        foreach (var f in new[] { _dEnvoiAvant, _dImpayeApres, _dEcheanceAutres }) f.interactable = admin;
        _calendrierInfo.gameObject.SetActive(!admin);
        _smtpHost.text = R.smtp.host;
        _smtpPort.text = R.smtp.port.ToString();
        _smtpFromEmail.text = R.smtp.fromEmail;
        _smtpFromName.text = R.smtp.fromName;
        _smtpUser.text = R.smtp.username;
        _smtpPwd.text = ReglageService.GetSmtpPassword();
        _testEmail.interactable = true;   // Réglages fermé pendant un test : l'attente s'est arrêtée avec le panneau
        _relierBouton.interactable = _relierAutre.interactable = true;
        _devine = _messagerie = _serveurAuto = "";
        _forceSmtp = _inconnu = false;
        AfficherEmail();
        Detecter();   // étape 16a : Google, Microsoft, ou le SMTP de la messagerie
        _feActiver.interactable = true;
        ChargerFE();  // étape 18a : la SCI est-elle reliée à Super PDP
        _lieuEmission.text = R.lieuEmission ?? "";   // Revue 17 (D3-01 reste) : vide = la date seule, pas la ville de CIPL
        _phraseRetard.text = R.phraseRetard;
        _phraseEscompte.text = FactureEn16931.Escompte(R.phraseEscompte);
        _tvaSoumis.isOn = R.loyersSoumisTva;   // 02/11
        _tvaTauxEntreprise.text = (R.tauxTva > 0f ? R.tauxTva : Tva.TauxDefaut).ToString("0.##", FacturePdfService.FrCulture);
        _mentionTvaDefaut.SetIndex(MentionTva.ParDefaut(R) - MentionTva.Debits, false);   // D5-25 : 0 = débits, 1 = encaissements
        _mentionExoneration.text = FacturePdfService.Texte(R.mentionTvaExoneration, Tva.ExonerationDefaut);
        _basDePage.text = R.basDePage;
        _tvaDebits.text = MentionTva.Base(R, MentionTva.Debits);
        _tvaEncaissements.text = MentionTva.Base(R, MentionTva.Encaissements);
        _factureObjet.text = FacturePdfService.Texte(R.factureObjet, EmailService.ObjetDefaut);
        _factureCorps.text = FacturePdfService.Texte(R.factureCorps, EmailService.CorpsDefaut);
        _copieObjet.text = FacturePdfService.Texte(R.copieObjet, EmailService.CopieObjetDefaut);
        _copieCorps.text = FacturePdfService.Texte(R.copieCorps, EmailService.CopieCorpsDefaut);
        _notifObjet.text = FacturePdfService.Texte(R.notifObjet, EmailService.NotifObjetDefaut);
        _notifCorps.text = FacturePdfService.Texte(R.notifCorps, EmailService.NotifCorpsDefaut);
        _rappelObjet.text = FacturePdfService.Texte(R.rappelObjet, EmailService.RappelObjetDefaut);
        _rappelCorps.text = FacturePdfService.Texte(R.rappelCorps, EmailService.RappelCorpsDefaut);
        _invitObjet.text = FacturePdfService.Texte(R.invitationObjet, UtilisateursCloud.InvitationObjetDefaut);
        _invitCorps.text = FacturePdfService.Texte(R.invitationCorps, UtilisateursCloud.InvitationCorpsDefaut);
        foreach (var b in _essais) b.interactable = true;   // Réglages fermé pendant un essai : l'attente s'est arrêtée avec le panneau
        if (_logoPreview != null) RefreshLogo();
        RebuildRibList();
        RebuildEnteteList();
        RebuildListesCharges();
        if (_savePath != null)
        {
            int nb = SaveIO.CountBatiments();
            string type = SaveLocationService.IsCustom() ? "personnalisé" : "défaut";
            _savePath.text = $"Emplacement actuel ({type}) · {nb} bâtiment(s) :\n{SaveLocationService.GetSaveRoot()}";
        }
    }

    // Revue 17 (D5-17, coutures) : un taux de TVA inhabituel (« 2 » tapé pour « 20 ») se confirme avant « Enregistrer » ; « Annuler » laisse
    // les Réglages ouverts avec la saisie, rien n'est enregistré. Avant : tout nombre positif devenait le taux de toutes les factures.
    void SaveFromUI() => Tva.ConfirmerTaux(TauxSaisi(), R.tauxTva, Enregistrer);

    float TauxSaisi() => SaisieNumerique.TryParse(_tvaTauxEntreprise.text, out float tauxTva) && tauxTva > 0f ? tauxTva : Tva.TauxDefaut;

    void Enregistrer()
    {
        UIZoom.Garder();   // décision du 22/11 : réglage de ce PC, gardé même si le serveur refuse le reste
        R.entrepriseNom = _entrepriseNom.text.Trim();
        EntrepriseService.Register(R.entrepriseNom, SaveLocationService.GetSaveRoot());
        if (Admin)   // étape 9a : envoi et secrets réglés par l'admin seulement
        {
            R.smtp = SmtpSaisi();
            R.envoiAvantJours     = FacturationSuivi.Jours(_dEnvoiAvant.text, 15);
            R.impayeApresJours    = FacturationSuivi.Jours(_dImpayeApres.text, 15);
            R.echeanceAutresJours = FacturationSuivi.Jours(_dEcheanceAutres.text, 30);
            ReglageService.SetSmtpPassword(_smtpPwd.text);
        }
        R.lieuEmission = _lieuEmission.text.Trim();
        R.phraseRetard = _phraseRetard.text;
        R.phraseEscompte = FactureEn16931.Escompte(_phraseEscompte.text);
        R.loyersSoumisTva = _tvaSoumis.isOn;   // 02/11
        R.tauxTva = TauxSaisi();
        R.mentionTvaParDefaut = MentionTva.Debits + _mentionTvaDefaut.Index;   // D5-25
        R.mentionTvaExoneration = _mentionExoneration.text;
        R.basDePage = _basDePage.text;
        R.mentionTvaDebits = _tvaDebits.text;
        R.mentionTvaEncaissements = _tvaEncaissements.text;
        R.factureObjet = _factureObjet.text;
        R.factureCorps = _factureCorps.text;
        R.copieObjet = _copieObjet.text;
        R.copieCorps = _copieCorps.text;
        R.notifObjet = _notifObjet.text;
        R.notifCorps = _notifCorps.text;
        R.rappelObjet = _rappelObjet.text;
        R.rappelCorps = _rappelCorps.text;
        R.invitationObjet = _invitObjet.text;
        R.invitationCorps = _invitCorps.text;
        if (ReglageService.Save()) UndoToast.Instance?.ShowInfo("Réglages enregistrés");   // refusé : le motif est déjà affiché
    }


    // ── Petit système de modal générique ───────────────────────────────────────

    /// Ouvre une modale centrée. `builder` reçoit le corps (VBox) et renvoie
    /// l'action à exécuter sur « Valider ».
    internal void Modal(string titre, Func<VerticalLayoutGroup, Action> builder, string valider = "Enregistrer")   // revue visuelle du 16/11 (V-06) : c'était « Valider »
    {
        var scrim = UIFactory.Rect("ModalScrim", transform.parent);
        UIFactory.Stretch(scrim);
        var scrimImg = scrim.gameObject.AddComponent<Image>();
        scrimImg.color = new Color(0, 0, 0, 0.45f);
        scrim.SetAsLastSibling();

        var cardImg = UIFactory.Panel("ModalCard", scrim, UITheme.Carte);
        UIFactory.Border(cardImg.gameObject);
        var card = (RectTransform)cardImg.transform;
        card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, .5f);
        card.sizeDelta = new Vector2(600, 100);
        var v = cardImg.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 10; v.padding = new RectOffset(18, 18, 16, 16);
        v.childControlWidth = true; v.childControlHeight = true;
        v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        v.childAlignment = TextAnchor.UpperLeft;
        var vcsf = cardImg.gameObject.AddComponent<ContentSizeFitter>();
        vcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        vcsf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        UIFactory.Bandeau(card, titre, UITheme.Primaire);   // revue visuelle du 16/11 (V-01)
        // Revue 17 (D10-01, lot F) : les champs dans un corps qui défile si la fenêtre dépasse l'écran ; titre et boutons fixes.
        var corps = UIFactory.VBox(v.transform, 10, 0, 0, 0, 0, "Corps");
        var onValidate = builder(corps);
        PlafondFenetre.Poser(card);

        var actions = UIFactory.HBox(v.transform, 10, false, "Actions");
        UIFactory.LE(actions.gameObject, minH: 46, prefH: 46);
        var (cancel, ok) = UIFactory.PiedFenetre(actions.transform, "Annuler", valider, UITheme.Primaire);   // revue visuelle du 16/11 (V-08)
        cancel.onClick.AddListener(() => Destroy(scrim.gameObject));
        ok.onClick.AddListener(() => { onValidate?.Invoke(); Destroy(scrim.gameObject); });
    }

    internal TMP_InputField ModalField(VerticalLayoutGroup body, string label, string value, string placeholder)
    {
        UIFactory.Text(body.transform, label, UITheme.Role.Libelle, UITheme.TexteSecondaire);
        var f = UIFactory.Input(body.transform, placeholder);
        f.text = value ?? "";
        return f;
    }
}
