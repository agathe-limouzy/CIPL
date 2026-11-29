using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Vue résumé d'un bâtiment : carte d'identité (vignette, pilules, infos clés)
/// + liste des locataires + bande financière (loyers, cash flow, rendement).
public class BatimentSummaryView : MonoBehaviour
{
    [Header("Carte bâtiment")]
    public RawImage vignetteCarte;     // miroir de la carte satellite de la fiche
    public TMP_Text txtNom;
    public TMP_Text txtAdresse;
    public TMP_Text txtPiluleSurface;
    public TMP_Text txtPiluleLots;
    public TMP_Text txtPiluleParking;
    public TMP_Text txtAcquis;
    public TMP_Text txtTerrain;
    public TMP_Text txtTravaux;
    public TMP_Text txtObjectifs;
    public TMP_Text txtLoyerAnnuel;    // Loyers /an (cellule verte de la grille)
    public TMP_Text txtInvesti;        // Investi total (achats + travaux)
    public TMP_Text txtRendement;      // Rendement net %
    public TMP_Text txtCadastre;       // Référence cadastrale
    public TMP_Text txtPiluleEtat;     // pilule d'état (vacance)
    public Button btnFicheComplete;

    [Header("Locataires")]
    public TMP_Text txtTitreLocataires;
    public Button btnAjouterLocataire;
    public Transform rowContainer;     // rempli par BatimentPrefab.RebuildLocataireRows

    [Header("Bande financière")]
    public TMP_Text txtFinances;
    public Button btnDetailsFinanciers;

    private BatimentPrefab _bp;

    /// Là où vivent les cartes de la vue. Depuis l'ajout du défilement (28/09),
    /// c'est « Viewport/Content » et non plus la vue elle-même. Le chercher ici, à
    /// un seul endroit : dans le menu général, cinq chemins écrits en dur avaient
    /// vidé l'écran le jour où la structure a changé.
    Transform Contenu => transform.Find("Viewport/Content") ?? transform;

    // Tableau de bord ajouté par code : carte « À traiter » (par bâtiment) + KPI agrandis.
    private Transform _aTraiterCard, _aTraiterRows;
    private TMP_Text _aTraiterTitre;
    private bool _kpiEnlarged;

    // Tuiles KPI crème (remplacent la grille plate InfoGrid) + ligne d'infos secondaires.
    private bool _kpiBuilt;
    private TMP_Text _tLoyer, _tInvesti, _tRend, _tCash, _secInfo, _tDepense, _tGagne;

    // « À traiter » + « Locataires » sur une même ligne (2 colonnes).
    private bool _twoColBuilt;
    private GameObject _countBadge;
    private TMP_Text _countTxt;
    static readonly Color NotesAccent = UITheme.Hex("#5C6E85"), NotesClair = UITheme.Hex("#E7ECF2");
    static readonly Color IdentityAccent = UITheme.Primaire, IdentityClair = UITheme.Hex("#D6ECE3");
    bool _locBandBuilt;

    public void Init(BatimentPrefab bp)
    {
        _bp = bp;

        btnFicheComplete.onClick.RemoveAllListeners();
        btnFicheComplete.onClick.AddListener(() => _bp.ShowFiche());

        if (btnDetailsFinanciers != null)
        {
            btnDetailsFinanciers.onClick.RemoveAllListeners();
            btnDetailsFinanciers.onClick.AddListener(() => _bp.ShowFiche());
        }

        if (btnAjouterLocataire != null)
        {
            btnAjouterLocataire.onClick.RemoveAllListeners();
            btnAjouterLocataire.onClick.AddListener(() =>
            {
                void Ajouter()
                {
                    _bp.ShowLocataireView();
                    var prefab = _bp.Addlocataire(true);
                    _bp.menulocataire.CreateTab(prefab);
                    _bp.menulocataire.OnSelect(prefab);
                }
                // Demande du 04/11 : un lot libre d'abord ; créé depuis le refus, la fiche s'ouvre ensuite (retour BM3).
                if (_bp.RefuserAjoutSansLotLibre(Ajouter)) return;
                Ajouter();
            });
        }

        // La vignette suit la carte de la fiche (même texture)
        if (_bp.mapController != null)
        {
            _bp.mapController.AdressUpdate.RemoveListener(RefreshVignette);
            _bp.mapController.AdressUpdate.AddListener(RefreshVignette);
        }

        Refresh();
    }

    public void Refresh()
    {
        if (_bp == null) return;
        var bat = _bp.getBatiment();
        if (bat == null) return;

        EnsureKpiTiles();

        Set(txtNom, string.IsNullOrEmpty(bat.Name) ? "Sans nom" : bat.Name);
        Set(txtAdresse, string.IsNullOrEmpty(bat.adressBatiment) ? "Adresse non renseignée" : bat.adressBatiment);

        // Pilules
        Set(txtPiluleSurface, $"{Montants.F(bat.tailleBatiment, "F0")} m²");
        int nbLots = LotsBatiment.Definis(bat) ? bat.lots.Count   // 04/11 : les lots déclarés
                     : BatimentPrefab.EnPlace(bat.locataireDuBatiment).Count();   // revue 16c, D7a-02
        Set(txtPiluleLots, nbLots > 1 ? $"{nbLots} lots" : $"{nbLots} lot");
        Set(txtPiluleParking, LabelParking(bat.parkingEtat));

        // Grille d'infos
        Set(txtAcquis, DateAcquisition(bat));
        Set(txtTerrain, bat.tailleTerrain > 0 ? $"{Montants.F(bat.tailleTerrain, "F0")} m²" : "—");
        Set(txtTravaux, ResumeTravaux(bat));
        Set(txtObjectifs, ResumeObjectifs(bat));

        // Loyer /an mis en avant + pilule état
        float loyerTotal = _bp.GetLoyerTotal();
        Set(txtLoyerAnnuel, loyerTotal > 0 ? $"{Montants.F(loyerTotal, "N0")} € / an" : "—");
        if (txtLoyerAnnuel != null)
            txtLoyerAnnuel.color = loyerTotal > 0 ? UITheme.Primaire : UITheme.TexteSecondaire;
        Set(txtPiluleEtat, EtatPilule(bat, out bool occupe));
        if (txtPiluleEtat != null)
        {
            ColorUtility.TryParseHtmlString(occupe ? "#E1F5EE" : "#FAEEDA", out var bgc);
            ColorUtility.TryParseHtmlString(occupe ? "#085041" : "#633806", out var txc);
            var bg = txtPiluleEtat.transform.parent.GetComponent<Image>();
            if (bg != null) bg.color = bgc;
            txtPiluleEtat.color = txc;
            var etatIcon = txtPiluleEtat.transform.parent.Find("Icon");
            if (etatIcon != null)
            {
                var ei = etatIcon.GetComponent<Image>();
                if (ei != null) ei.color = txc;
            }
        }
        Set(txtTitreLocataires,
            $"Locataires   <size=70%><color=#5F5E5A>{nbLots} lot{(nbLots > 1 ? "s" : "")} · <nobr>{Montants.F(loyerTotal, "N0")} € / an</nobr></color></size>");   // BY3 (19/11) : « an » passait seul à la ligne à 175 %

        // Bande financière : loyers · cash flow · rendement
        CalculFinances(bat, loyerTotal, out double cashFlowMois, out double rendementNet, out bool aDesCredits, out double investTotal);

        // Tuiles KPI (crème ambré, gros chiffres) + ligne d'infos secondaires.
        if (_tLoyer != null)
        {
            _tLoyer.text = loyerTotal > 0 ? $"{Montants.F(loyerTotal, "N0")} €" : "—";
            _tLoyer.color = loyerTotal > 0 ? UITheme.Primaire : UITheme.TexteSecondaire;
            _tInvesti.text = investTotal > 0 ? $"{Montants.F(investTotal, "N0")} €" : "—";

            // Dépensé/an = service de la dette annuel (loyers − cash-flow annuel).
            // Total gagné = cash-flow net cumulé depuis l'acquisition.
            double cashFlowAn = cashFlowMois * 12d;
            double depenseAn = loyerTotal - cashFlowAn;
            float annees = AnneesDepuisAcquisition(bat);
            double gagneTotal = cashFlowAn * annees;
            if (_tDepense != null)
            {
                _tDepense.text = depenseAn > 0.5f ? $"{Montants.F(depenseAn, "N0")} €" : (loyerTotal > 0 ? "0 €" : "—");
                _tDepense.color = UITheme.Alerte;
            }
            if (_tGagne != null)
            {
                _tGagne.text = annees > 0f ? $"{(gagneTotal >= 0 ? "+" : "")}{Montants.F(gagneTotal, "N0")} €" : "—";
                _tGagne.color = gagneTotal >= 0 ? UITheme.Primaire : UITheme.Alerte;
            }

            _tRend.text = rendementNet != 0 ? $"{Montants.F(rendementNet, "F1")} %" : "—";
            _tRend.color = ColSign(rendementNet);
            _tCash.text = (aDesCredits || cashFlowMois != 0)
                ? $"{(cashFlowMois >= 0 ? "+" : "")}{Montants.F(cashFlowMois, "N0")} €" : "—";
            _tCash.color = cashFlowMois >= 0 ? UITheme.Primaire : UITheme.Alerte;
            _secInfo.text =
                $"Acquis {DateAcquisition(bat)}    ·    Terrain {(bat.tailleTerrain > 0 ? $"{Montants.F(bat.tailleTerrain, "F0")} m²" : "—")}"
                + $"    ·    Cadastre {(string.IsNullOrWhiteSpace(bat.cadastral) ? "—" : bat.cadastral)}"
                + $"    ·    Travaux {ResumeTravaux(bat)}    ·    Objectifs {ResumeObjectifs(bat)}";
        }

        // Grille : investi · rendement · cadastre
        Set(txtInvesti, investTotal > 0 ? $"{Montants.F(investTotal, "N0")} €" : "—");
        Set(txtRendement, rendementNet != 0 ? $"{Montants.F(rendementNet, "F1")} %" : "—");
        if (txtRendement != null)
            txtRendement.color = ColSign(rendementNet);
        Set(txtCadastre, string.IsNullOrWhiteSpace(bat.cadastral) ? "—" : bat.cadastral);
        string signe = cashFlowMois >= 0 ? "+" : "";
        string couleurCF = cashFlowMois >= 0 ? "#0F6E56" : "#D85A30";
        string finances = $"Loyers  <b>{Montants.F(loyerTotal, "N0")} € / an</b>";
        if (aDesCredits || cashFlowMois != 0)
            finances += $"      Cash flow  <b><color={couleurCF}>{signe}{Montants.F(cashFlowMois, "N0")} € / mois</color></b>";
        if (rendementNet > 0)
            finances += $"      Rendement  <b>{Montants.F(rendementNet, "F1")} %</b>";
        Set(txtFinances, finances);

        EnlargeKpisOnce();
        EnsureATraiterCard();
        EnsureTwoColRow();
        EnsureLocatairesBand();
        // Étape 13b-3 : « Bâtiment d'exemple · Supprimer l'exemple », en tête. Après les Ensure… :
        // ils placent leurs cartes par position (« après la carte identité »).
        BatimentExemple.Bandeau(Contenu, _bp);
        RefreshATraiter();
        // 24/11 : au PREMIER affichage d'un bâtiment, la mise en page se fait dans la même image (aucune ancienne ligne à attendre) :
        // avant, les deux cartes s'affichaient puis s'allongeaient trois images plus tard. Les passes différées restent, pour la suite.
        if (isActiveAndEnabled && !_remplie) { Canvas.ForceUpdateCanvases(); MesurerATraiter(); Remplir(); }
        if (isActiveAndEnabled) StartCoroutine(RemplirLaVue());

        RefreshVignette();
    }

    // ── KPI agrandis (l'utilisatrice : « les informations sont trop petites ») ──
    // Autosize borné (comme le ResumeBox) : les gros montants restent lisibles sans déborder.
    void EnlargeKpisOnce()
    {
        if (_kpiEnlarged) return;
        _kpiEnlarged = true;
        BigValue(txtLoyerAnnuel); BigValue(txtInvesti); BigValue(txtRendement);

        // Carte de présentation agrandie (nom + vignette + hauteur de carte).
        if (txtNom != null && !txtNom.enableAutoSizing) txtNom.fontSize = UITheme.Role.Page;
        if (txtAdresse != null && !txtAdresse.enableAutoSizing && txtAdresse.fontSize < 17) txtAdresse.fontSize = UITheme.Role.SousTitre;
        if (vignetteCarte != null)
        {
            var vle = vignetteCarte.GetComponent<LayoutElement>();
            if (vle != null) { vle.minWidth = 235; vle.preferredWidth = 235; vle.minHeight = 150; vle.preferredHeight = 150; }
            // La hauteur de la carte est pilotée par son LayoutElement (fixe) → l'agrandir
            // pour laisser respirer la vignette agrandie.
            var carte = vignetteCarte.transform.parent != null ? vignetteCarte.transform.parent.parent : null;
            var cle = carte != null ? carte.GetComponent<LayoutElement>() : null;
            if (cle != null && cle.preferredHeight < 215) { cle.minHeight = 215; cle.preferredHeight = 215; }
        }
    }

    static void BigValue(TMP_Text t)
    {
        if (t == null) return;
        t.enableAutoSizing = true; t.fontSizeMin = UITheme.Role.Libelle; t.fontSizeMax = UITheme.Role.ChiffreCle;
    }

    // ── Tuiles KPI crème (remplacent la grille plate InfoGrid) ──────────────────
    void EnsureKpiTiles()
    {
        if (_kpiBuilt || vignetteCarte == null) return;
        var carte = vignetteCarte.transform.parent != null ? vignetteCarte.transform.parent.parent : null;
        if (carte == null) return;
        _kpiBuilt = true;

        // Grille plate d'origine masquée. La ligne d'infos secondaires reste DANS la
        // carte identité ; les tuiles KPI deviennent une RANGÉE à part (sur le beige),
        // comme la maquette — sinon elles s'écrasent dans la hauteur de la carte.
        var infoGrid = carte.Find("InfoGrid");
        int idx = infoGrid != null ? infoGrid.GetSiblingIndex() : carte.childCount;
        if (infoGrid != null) infoGrid.gameObject.SetActive(false);

        _secInfo = UIFactory.Text(carte, "", UITheme.Role.Donnee, UITheme.TexteSecondaire);
        _secInfo.margin = new Vector4(18f, 0f, 18f, 12f);   // revue visuelle du 16/11 (V-30) : la marge de la rangée du haut (la photo), pas le bord de la carte
        _secInfo.transform.SetSiblingIndex(idx);

        // Rangée de tuiles KPI, insérée dans VueResume juste après la carte identité.
        var row = UIFactory.HBox(Contenu, 10, false, "KpiRow");
        row.childControlWidth = true; row.childForceExpandWidth = true;
        row.childControlHeight = true; row.childForceExpandHeight = true;
        row.childAlignment = TextAnchor.MiddleLeft;
        UIFactory.LE(row.gameObject, minH: 82, prefH: 82, flexH: 0);
        _tLoyer = KpiTile(row.transform, "Loyers / an");
        _tDepense = KpiTile(row.transform, "Dépensé / an");
        _tInvesti = KpiTile(row.transform, "Investi");
        _tGagne = KpiTile(row.transform, "Total gagné");
        _tRend = KpiTile(row.transform, "Rendement net");
        _tCash = KpiTile(row.transform, "Cash flow / mois");
        row.transform.SetSiblingIndex(1);   // CarteBatiment(0) → KpiRow(1)

        // Bande financière du bas devenue redondante avec la tuile « Cash flow ».
        Contenu.Find("BandeFinanciere")?.gameObject.SetActive(false);
    }

    public static TMP_Text KpiTile(Transform parent, string label)
    {
        // Fond clair net (crème blanche) + cadre ambre franc → la tuile se détache
        // du beige de la page (avant : crème #FBF5E8 quasi invisible sur le fond).
        // Root = liseré ambre ARRONDI (comme la carte « À traiter ») + fond crème
        // inséré de 4 px à gauche → le liseré épouse les coins arrondis du cadre.
        var tile = UIFactory.Panel("Kpi", parent, UITheme.Hex("#BA7517"));
        var brd = UIFactory.Border(tile.gameObject, UITheme.Hex("#C9A96A"));
        brd.effectDistance = new Vector2(1.5f, -1.5f);
        // Revue visuelle du 16/11 (V-29) : largeur préférée nulle : les tuiles d'une rangée se partagent la place à parts égales
        // (avant : chacune partait de la largeur de son texte, et la rangée était inégale).
        UIFactory.LE(tile.gameObject, flexW: 1, minW: 0, prefW: 0, minH: 66, prefH: 66);
        var bg = UIFactory.Panel("CardBg", tile.transform, UITheme.Carte);
        bg.raycastTarget = false;
        bg.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;   // pas dans le VLG
        var bgrt = (RectTransform)bg.transform;
        bgrt.anchorMin = Vector2.zero; bgrt.anchorMax = Vector2.one;
        bgrt.offsetMin = new Vector2(4, 0); bgrt.offsetMax = Vector2.zero;  // liseré 4 px à gauche
        bg.transform.SetSiblingIndex(0);
        var v = tile.gameObject.AddComponent<VerticalLayoutGroup>();
        // Explicite : le defaut d'Unity est TRUE, et un groupe qui « veut s'etendre »
        // propage un flexibleHeight jusqu'en haut de la hierarchie — c'est ce qui
        // creusait 104 px de blanc dans la section Loyer.
        v.childForceExpandHeight = false;
        v.padding = new RectOffset(14, 12, 8, 8); v.spacing = 3;
        v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true;
        v.childAlignment = TextAnchor.MiddleLeft;
        var l = UIFactory.Text(v.transform, label, UITheme.Role.EnTete, UITheme.Hex("#8A5E14"));
        l.enableWordWrapping = false; l.overflowMode = TextOverflowModes.Ellipsis;
        var val = UIFactory.Text(v.transform, "—", UITheme.Role.ChiffreCle, UITheme.TextePrincipal, true);
        // Autosize plafonné au rôle : il ne sert qu'à rétrécir un montant trop long
        // pour sa tuile, jamais à grossir au-delà de l'échelle.
        val.enableAutoSizing = true; val.fontSizeMin = UITheme.Role.Libelle; val.fontSizeMax = UITheme.Role.ChiffreCle;
        val.enableWordWrapping = false; val.overflowMode = TextOverflowModes.Ellipsis;
        return val;
    }

    // ── Carte « À traiter » propre au bâtiment (fait de la fiche résumé un vrai
    //    tableau de bord : ce qui demande l'attention ici, d'un coup d'œil) ──────
    void EnsureATraiterCard()
    {
        if (_aTraiterCard != null || _bp == null) return;

        // Même visuel que la carte « À traiter » du menu : root = liseré gris-bleu
        // (RoundedRect) + « CardBg » crème inséré (liseré de 8 px à gauche).
        var card = UIFactory.Panel("CarteATraiter", Contenu, NotesAccent);
        UIFactory.Border(card.gameObject);
        _aTraiterCard = card.transform;
        // Après la carte identité (0) et la rangée KPI (1).
        _aTraiterCard.SetSiblingIndex(2);
        var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
        // Mêmes marges que le menu : la bande de titre « flotte » (marge crème
        // au-dessus + à droite ; à gauche = liseré 8 px + gouttière → 28).
        vlg.padding = new RectOffset(28, 16, 10, 12); vlg.spacing = 4;
        vlg.childControlWidth = true; vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
        // Pas de ContentSizeFitter : la hauteur vient de la rangée qui la porte.

        // Fond crème inséré (comme « CardBg » du menu) : stretch, liseré de 8 px à
        // gauche, ignoré par le VLG. Premier enfant → rendu derrière bande + lignes.
        var bg = UIFactory.Panel("CardBg", _aTraiterCard, UITheme.Carte);
        bg.raycastTarget = false;
        bg.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var bgrt = (RectTransform)bg.transform;
        bgrt.anchorMin = Vector2.zero; bgrt.anchorMax = Vector2.one;
        bgrt.offsetMin = new Vector2(8, 0); bgrt.offsetMax = Vector2.zero;
        bg.transform.SetSiblingIndex(0);

        // Bande de titre (famille « notes » gris-bleu, 58 / 22 — comme les en-têtes app).
        var band = UIFactory.Panel("TitleBand", _aTraiterCard, NotesClair);
        UIFactory.LE(band.gameObject, minH: 58, prefH: 58, flexH: 0);
        var bh = band.gameObject.AddComponent<HorizontalLayoutGroup>();
        bh.padding = new RectOffset(16, 16, 4, 4); bh.spacing = 8;
        bh.childControlWidth = true; bh.childControlHeight = true;
        bh.childForceExpandWidth = false; bh.childForceExpandHeight = false;   // sinon le badge s'étire (ovale)
        bh.childAlignment = TextAnchor.MiddleLeft;
        // Icône (comme le menu : « sec_target », gris-bleu). Nommée « Icon » sous
        // « TitleBand » → AppIconResizer l'agrandit à 34 comme partout.
        var ic = UIFactory.Rect("Icon", band.transform);
        var ii = ic.gameObject.AddComponent<Image>();
        var icSp = FindSprite("sec_target");
        if (icSp != null) ii.sprite = icSp;
        ii.color = NotesAccent; ii.preserveAspect = true; ii.raycastTarget = false;
        UIFactory.LE(ic.gameObject, prefW: 22, minW: 22, prefH: 22, minH: 22, flexW: 0);

        _aTraiterTitre = UIFactory.Text(band.transform, "À traiter", UITheme.Role.Section, NotesAccent, true);
        UIFactory.LE(_aTraiterTitre.gameObject, flexW: 1);

        // Badge compteur rouge (pastille 26×20, exactement comme le « NbBadge » du menu).
        var badge = UIFactory.Panel("Count", band.transform, UITheme.Alerte);
        UIFactory.LE(badge.gameObject, minW: 26, prefW: 26, minH: 20, prefH: 20, flexW: 0, flexH: 0);
        var cbh = badge.gameObject.AddComponent<HorizontalLayoutGroup>();
        cbh.childAlignment = TextAnchor.MiddleCenter;
        cbh.childControlWidth = true; cbh.childControlHeight = true;
        cbh.childForceExpandWidth = false; cbh.childForceExpandHeight = false;
        _countTxt = UIFactory.Text(badge.transform, "", UITheme.Role.Pastille, Color.white, true);
        _countTxt.alignment = TextAlignmentOptions.Center;
        _countBadge = badge.gameObject;

        // Marges outer déjà fournies par le VLG racine (28/16) → pas de double indent.
        // En-têtes de colonnes fixes, puis les lignes dans un défilement plafonné (07/10 : avec
        // tous les objectifs non faits, la carte agrandissait tout le résumé).
        _tuilesATraiter = new TuilesATraiter(_aTraiterCard, RefreshATraiter);   // tuiles de filtre (07/10)
        _aTraiterEntete = UIFactory.VBox(_aTraiterCard, 0, 0, 0, 2, 0, "Entete").transform;
        var defil = UIFactory.Rect("RowsDefilement", _aTraiterCard);
        _aTraiterDefil = defil.gameObject.AddComponent<ScrollRect>();
        _aTraiterDefil.horizontal = false; _aTraiterDefil.vertical = true; _aTraiterDefil.scrollSensitivity = 28;
        _aTraiterDefil.movementType = ScrollRect.MovementType.Clamped;
        _aTraiterHauteur = UIFactory.LE(defil.gameObject, minH: ATRAITER_MAX, prefH: ATRAITER_MAX, flexH: 0);
        var viewport = UIFactory.Rect("Viewport", defil);
        UIFactory.Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        // 30/10 : une surface transparente capte la molette aussi dans les vides entre les sections (sinon elle se perdait sur le fond).
        if (viewport.GetComponent<Graphic>() == null) viewport.gameObject.AddComponent<Image>().color = Color.clear;
        var rows = UIFactory.VBox(viewport, 4, 0, 0, 0, 4, "Rows");
        var crt = (RectTransform)rows.transform;
        crt.anchorMin = new Vector2(0, 1); crt.anchorMax = new Vector2(1, 1); crt.pivot = new Vector2(.5f, 1);
        crt.offsetMin = Vector2.zero; crt.offsetMax = Vector2.zero;
        rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        _aTraiterDefil.viewport = viewport; _aTraiterDefil.content = crt;
        _aTraiterRows = rows.transform;
    }

    const float ATRAITER_MAX = 300f;   // environ 8 lignes, puis la liste défile
    TuilesATraiter _tuilesATraiter;
    Transform _aTraiterEntete;
    ScrollRect _aTraiterDefil;
    LayoutElement _aTraiterHauteur;

    // Hauteur de la liste = son contenu, plafonnée ; défilement coupé quand tout tient (la
    // molette fait alors défiler le résumé). Mesurée à l'image suivante, largeur connue.
    System.Collections.IEnumerator AjusterATraiter()
    {
        yield return null;
        MesurerATraiter();
    }

    void MesurerATraiter()
    {
        if (_aTraiterRows == null || _aTraiterHauteur == null) return;
        var rt = (RectTransform)_aTraiterRows;
        LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        float contenu = LayoutUtility.GetPreferredHeight(rt);
        _aTraiterDefil.enabled = contenu > ATRAITER_MAX + 1f;
        if (!_aTraiterDefil.enabled) rt.anchoredPosition = Vector2.zero;
        float h = Mathf.Min(contenu, ATRAITER_MAX);
        if (Mathf.Abs(_aTraiterHauteur.preferredHeight - h) < 1f) return;
        _aTraiterHauteur.minHeight = _aTraiterHauteur.preferredHeight = h;
        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)_aTraiterCard);
    }

    /// Revue visuelle (V-32) : à 100 %, « À traiter » et « Locataires » s'arrêtaient 135 px au-dessus du bas de l'écran. Leur
    /// rangée prend la hauteur qui reste dans la vue ; rien quand le contenu la dépasse déjà (la page défile, comme avant).
    /// La hauteur gagnée va à la liste des locataires (flexible, voir EnsureTwoColRow).
    public static float HauteurPourRemplir(float vue, float contenu, float rangee)
        => contenu < vue - 1f ? rangee + (vue - contenu) : -1f;

    System.Collections.IEnumerator RemplirLaVue()
    {
        yield return null; yield return null;   // après AjusterATraiter, qui mesure sa liste à l'image suivante
        Remplir();
    }

    bool _remplie;   // 24/11 : la rangée a déjà reçu sa hauteur une fois (le premier affichage la calcule sans attendre : Refresh)

    void Remplir()
    {
        var contenu = Contenu as RectTransform;
        var vue = contenu != null ? contenu.parent as RectTransform : null;
        var rangee = contenu != null ? contenu.Find("RowTraiterLoc") as RectTransform : null;
        if (vue == null || rangee == null) return;
        var le = rangee.GetComponent<LayoutElement>() ?? rangee.gameObject.AddComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = -1f;   // d'abord la hauteur naturelle
        LayoutRebuilder.ForceRebuildLayoutImmediate(contenu);
        float h = HauteurPourRemplir(vue.rect.height, LayoutUtility.GetPreferredHeight(contenu), LayoutUtility.GetPreferredHeight(rangee));
        le.minHeight = le.preferredHeight = h;
        LayoutRebuilder.MarkLayoutForRebuild(contenu);
        _remplie = true;
    }

    void OnEnable() { StartCoroutine(RemplirLaVue()); }

    // La fenêtre change de taille (ou la taille de l'affichage) : la hauteur à remplir aussi.
    void OnRectTransformDimensionsChange() { if (isActiveAndEnabled) StartCoroutine(RemplirLaVue()); }

    // « À traiter » (gauche) + « Locataires » (droite) sur une même rangée.
    void EnsureTwoColRow()
    {
        if (_twoColBuilt || _aTraiterCard == null) return;
        var loc = Contenu.Find("CarteLocataires");
        if (loc == null) return;
        _twoColBuilt = true;

        var row = UIFactory.HBox(Contenu, 12, false, "RowTraiterLoc");
        // La rangée donne sa hauteur aux deux cartes : même sommet, même hauteur (celle
        // de la plus grande). Avant, chaque carte se dimensionnait seule par un
        // ContentSizeFitter dans une rangée qui ne contrôlait pas les hauteurs : placées
        // par leur sommet puis redimensionnées autour de leur centre, elles ne
        // tombaient jamais au même endroit (« pas aligné à chaque fois »).
        row.childControlWidth = true; row.childForceExpandWidth = false;
        row.childControlHeight = true; row.childForceExpandHeight = true;
        row.childAlignment = TextAnchor.UpperLeft;
        row.transform.SetSiblingIndex(2);   // après la carte identité (0) et les KPI (1)

        _aTraiterCard.SetParent(row.transform, false);
        var leA = _aTraiterCard.GetComponent<LayoutElement>() ?? _aTraiterCard.gameObject.AddComponent<LayoutElement>();
        leA.flexibleWidth = 1f; leA.minWidth = 280;

        loc.SetParent(row.transform, false);
        var leL = loc.GetComponent<LayoutElement>() ?? loc.gameObject.AddComponent<LayoutElement>();
        leL.flexibleWidth = 1f; leL.minWidth = 280;
        // La hauteur gagnée à côté d'« À traiter » va à la liste : plus de locataires visibles.
        var liste = loc.Find("ScrollListe")?.GetComponent<LayoutElement>();
        if (liste != null) liste.flexibleHeight = 1f;
    }

    void RefreshATraiter()
    {
        if (_aTraiterCard == null || _bp == null) return;

        var alertes = HomeAlertCollector.Collect(new[] { _bp });
        // « Seulement si utile » : agréger les alertes n'a de sens qu'à partir de
        // 2 locataires. À 0 ou 1 locataire la carte ferait doublon avec la fiche du
        // locataire (ou n'aurait rien à agréger) → toujours masquée, même s'il existe
        // une alerte propre au bâtiment.
        int nommes = _bp.listLocataire?.Count(l => l != null && !string.IsNullOrEmpty(l.Name)) ?? 0;
        bool utile = alertes.Count > 0 && nommes >= 2;

        _aTraiterCard.gameObject.SetActive(utile);
        if (utile)
        {
            foreach (Transform c in _aTraiterRows) Destroy(c.gameObject);
            if (_aTraiterEntete != null) foreach (Transform c in _aTraiterEntete) Destroy(c.gameObject);
            if (_countTxt != null) _countTxt.text = alertes.Count.ToString();
            if (_countBadge != null) _countBadge.SetActive(alertes.Count > 0);
            ATraiterHeader();
            var auj = DateTime.Today;
            _tuilesATraiter?.Maj(alertes, auj);
            foreach (var a in alertes)
                if (_tuilesATraiter == null || _tuilesATraiter.Garde(a, auj)) ATraiterRow(a);
            if (isActiveAndEnabled) StartCoroutine(AjusterATraiter());
        }
    }

    // Donne au titre « Locataires » une bande de fond (comme « À traiter »), mais en
    // vert (famille identité = locataires) au lieu du gris-bleu (notes).
    void EnsureLocatairesBand()
    {
        if (_locBandBuilt || txtTitreLocataires == null) return;
        var rowEntete = txtTitreLocataires.transform.parent as RectTransform;   // RowEntete
        if (rowEntete == null) return;
        _locBandBuilt = true;

        var img = rowEntete.GetComponent<Image>() ?? rowEntete.gameObject.AddComponent<Image>();
        img.color = IdentityClair;
        // Reprend le sprite arrondi de la bande « À traiter » pour un rendu identique.
        var atBand = _aTraiterCard != null ? _aTraiterCard.Find("TitleBand") : null;
        var atImg = atBand != null ? atBand.GetComponent<Image>() : null;
        if (atImg != null && atImg.sprite != null) { img.sprite = atImg.sprite; img.type = Image.Type.Sliced; }

        var le = rowEntete.GetComponent<LayoutElement>() ?? rowEntete.gameObject.AddComponent<LayoutElement>();
        le.minHeight = 58; le.preferredHeight = 58; le.flexibleHeight = 0f;
        var hlg = rowEntete.GetComponent<HorizontalLayoutGroup>();
        if (hlg != null)
        {
            hlg.padding = new RectOffset(16, 16, 4, 4);
            hlg.childAlignment = TextAnchor.MiddleLeft;
        }
        var icon = rowEntete.Find("Icon");
        if (icon != null) { var ii = icon.GetComponent<Image>(); if (ii != null) ii.color = IdentityAccent; }
    }

    // En-têtes de colonnes reproduits À L'IDENTIQUE du « ColHeader » du menu :
    // padding (4,8), spacing 10 ; spacer 4 · Type 170 gauche · Description flex ·
    // Locataire 170 droite ; rôle En-tête (colonne « Bâtiment » retirée : un seul bâtiment).
    void ATraiterHeader()
    {
        var hb = UIFactory.HBox(_aTraiterEntete != null ? _aTraiterEntete : _aTraiterRows, 10, false, "ColHeader");
        hb.padding = new RectOffset(4, 8, 0, 0);
        hb.childControlWidth = true; hb.childForceExpandWidth = false;
        hb.childControlHeight = true; hb.childForceExpandHeight = false;
        hb.childAlignment = TextAnchor.MiddleLeft;
        UIFactory.LE(hb.gameObject, minH: 24, prefH: 24, flexH: 0);

        var sp = UIFactory.Rect("Col", hb.transform);                 // aligne avec la pastille
        UIFactory.LE(sp.gameObject, minW: 4, prefW: 4, flexW: 0);
        HeaderCol(hb.transform, "Type", 170, 170, TextAlignmentOptions.Left);
        HeaderCol(hb.transform, "Description", DescriptionMin, 0, TextAlignmentOptions.Left);   // flex
        HeaderCol(hb.transform, "Locataire", LocataireMin, LocatairePref, TextAlignmentOptions.Right);   // mêmes largeurs que les lignes (BY3)
    }

    // BY3 (19/11) : largeurs des colonnes Description et Locataire d'« À traiter », en-tête et lignes.
    public const float DescriptionMin = 80f, LocataireMin = 120f, LocatairePref = 350f;

    void HeaderCol(Transform parent, string label, float min, float pref, TextAlignmentOptions align)
    {
        var t = UIFactory.Text(parent, label, UITheme.Role.EnTete, UITheme.TexteSecondaire, false, align);
        t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Ellipsis;
        if (pref > 0) UIFactory.LE(t.gameObject, minW: min, prefW: pref, flexW: 0);
        else UIFactory.LE(t.gameObject, flexW: 1, minW: min);
    }

    static Sprite FindSprite(string spriteName)
    {
        foreach (var s in Resources.FindObjectsOfTypeAll<Sprite>())
            if (s != null && s.name == spriteName) return s;
        return null;
    }

    // Clic sur une ligne de « À traiter » (retour du 06/10 : tout ouvrait la vue locataire,
    // même un objectif du bâtiment). Objectif → sa fiche puis sa fenêtre ; sinon la fiche
    // du locataire concerné, ou celle du bâtiment.
    void OuvrirAlerte(HomeAlert a)
    {
        if (_bp == null || a == null) return;
        if (a.kind == HomeAlert.Kind.Objectif && a.objectif != null)
        {
            ObjectifPanel.OuvrirAlerte(a);
            return;
        }
        if (a.locataire != null && _bp.dictionnairelocataire.TryGetValue(a.locataire, out var lp) && lp != null)
        {
            _bp.ShowLocataireView();
            _bp.menulocataire.OnSelect(lp);
        }
        else _bp.ShowFiche();
    }

    void ATraiterRow(HomeAlert a)
    {
        // Visuel IDENTIQUE au « À traiter » du menu : on réutilise le même prefab de ligne.
        var prefab = GeneralMenuPanel.Instance != null ? GeneralMenuPanel.Instance.alertRowPrefab : null;
        if (prefab != null)
        {
            var go = Instantiate(prefab, _aTraiterRows);
            var ui = go.GetComponent<HomeAlertRowUI>();
            if (ui != null)
            {
                ui.Setup(a, OuvrirAlerte);
                if (ui.txtBatiment != null) ui.txtBatiment.gameObject.SetActive(false);   // colonne Bâtiment inutile
                // Revue visuelle du 16/11 (V-36) : la place de la colonne masquée revient au nom du locataire (« Locataire BJ6 (révision… » était coupé à 170).
                var celluleLoc = ui.txtLocataire != null ? ui.txtLocataire.GetComponent<LayoutElement>() ?? ui.txtLocataire.transform.parent.GetComponent<LayoutElement>() : null;
                // BY3 (19/11) : 350 en minimum forçait la ligne à 566 dans une carte de 458 (175 %) : la description tombait à 0 sous la
                // pastille et le nom sortait de la carte. 350 quand la place le permet, jusqu'à LocataireMin ; la description garde DescriptionMin.
                if (celluleLoc != null && celluleLoc.preferredWidth > 0f) { celluleLoc.minWidth = LocataireMin; celluleLoc.preferredWidth = LocatairePref; }
                var celluleRappel = ui.txtRappel != null ? ui.txtRappel.GetComponent<LayoutElement>() : null;
                if (celluleRappel != null) celluleRappel.minWidth = Mathf.Max(celluleRappel.minWidth, DescriptionMin);
            }
            return;
        }

        // Repli (si le prefab n'est pas disponible) : ligne compacte maison.
        var row = UIFactory.HBox(_aTraiterRows, 10, false, "Row");
        UIFactory.LE(row.gameObject, minH: 34);
        row.childControlWidth = true; row.childForceExpandWidth = false;
        row.childAlignment = TextAnchor.MiddleLeft;

        // Liseré d'urgence.
        var dot = UIFactory.Panel("Dot", row.transform, a.pastille);
        UIFactory.LE(dot.gameObject, minW: 5, prefW: 5, flexW: 0, minH: 22, prefH: 22);

        // Pastille « Type » (fond pastel + texte foncé, comme dans « À traiter » du menu).
        var pill = UIFactory.Panel("Type", row.transform, a.typeBg);
        var ph = pill.gameObject.AddComponent<HorizontalLayoutGroup>();
        // Explicite : le defaut d'Unity est TRUE, et un groupe qui « veut s'etendre »
        // propage un flexibleHeight jusqu'en haut de la hierarchie — c'est ce qui
        // creusait 104 px de blanc dans la section Loyer.
        ph.childForceExpandHeight = false;
        ph.padding = new RectOffset(10, 10, 2, 2); ph.childAlignment = TextAnchor.MiddleCenter;
        ph.childControlWidth = true; ph.childControlHeight = true; ph.childForceExpandWidth = false;
        UIFactory.LE(pill.gameObject, minW: 92, prefW: 92, flexW: 0, minH: 26, prefH: 26);
        var pt = UIFactory.Text(pill.transform, a.typeTodo ?? "", UITheme.Role.Pastille, a.typeTexte, true);
        pt.enableWordWrapping = false; pt.overflowMode = TextOverflowModes.Ellipsis;

        // Rappel (détail) + locataire.
        var rap = UIFactory.Text(row.transform, a.nomRappel ?? "", UITheme.Role.Donnee, UITheme.TextePrincipal);
        rap.enableWordWrapping = false; rap.overflowMode = TextOverflowModes.Ellipsis;
        UIFactory.LE(rap.gameObject, flexW: 1, minW: 60);
        if (!string.IsNullOrEmpty(a.nomLocataire))
        {
            var loc = UIFactory.Text(row.transform, a.nomLocataire, UITheme.Role.Donnee, UITheme.TexteSecondaire,
                false, TextAlignmentOptions.Right);
            loc.enableWordWrapping = false; loc.overflowMode = TextOverflowModes.Ellipsis;
            UIFactory.LE(loc.gameObject, prefW: 140, minW: 60, flexW: 0);
        }
    }

    private void RefreshVignette()
    {
        if (vignetteCarte == null || _bp == null || _bp.mapController == null) return;
        var mapImg = _bp.mapController.mapImage;
        if (mapImg != null && mapImg.texture != null)
        {
            vignetteCarte.texture = mapImg.texture;
            vignetteCarte.color = Color.white;
            return;
        }
        // Retour de BW6 (13/11) : la carte de la fiche ne se charge qu'une fois la fiche complète ouverte (MapController.Update
        // attend qu'elle soit active) : en attendant, la vignette de l'accueil (même adresse, une requête par session, en cache).
        MapThumbnailService.Charge(this, _bp.getBatiment()?.adressBatiment, tex =>
        {
            if (vignetteCarte == null || tex == null) return;
            var carte = _bp != null && _bp.mapController != null ? _bp.mapController.mapImage : null;
            if (carte != null && carte.texture != null) return;   // la carte de la fiche est arrivée entre-temps : elle reste
            vignetteCarte.texture = tex;
            vignetteCarte.color = Color.white;
        });
    }

    // ── Calculs ───────────────────────────────────────────────────────────────

    private static void CalculFinances(Batiment bat, float loyerAnnuel,
        out double cashFlowMois, out double rendementNet, out bool aDesCredits, out double investTotal)
    {
        ComposantesFinancieres(bat, out _, out double mensAn, out double chargesAn, out investTotal, out _);
        aDesCredits = mensAn > 0d;
        cashFlowMois = (loyerAnnuel - mensAn) / 12d;                         // financement
        rendementNet = investTotal > 0 ? (loyerAnnuel - chargesAn) / investTotal * 100d : 0d;   // net de charges
    }

    // Composantes financières brutes d'un bâtiment (mutualisées entre la fiche et le
    // menu global) : loyers annuels, service de la dette annuel (mensualités×12),
    // charges d'exploitation de l'année en cours, coût de revient, cash-flow cumulé.
    // Tout en `double` : les montants d'acquisition et d'emprunt dépassent couramment
    // le million, où un `float` ne représente plus le centime.
    public static void ComposantesFinancieres(Batiment bat, out double loyers,
        out double mensualitesAn, out double chargesAn, out double investi, out double gagne)
    {
        loyers = 0d;
        foreach (var l in BatimentPrefab.EnPlace(bat.locataireDuBatiment)) loyers += l.loyerAnnuel;   // revue 16c, D7a-02

        investi = 0d; double mens = 0d;
        if (bat.historiquesAchat != null)
            foreach (var a in bat.historiquesAchat)
            {
                investi += a.prixAchat + a.fraisNotaire + a.fraisAgence;
                if (a.emprunt && a.dureeMois > 0)   // revue 16c (D7b-05) : 0 une fois le prêt remboursé
                    mens += RentabiliteCalculator.MensualiteEnCours(a.montantEmprunte, a.tauxInteretAnnuel, a.dureeMois,
                                                                   RentabiliteCalculator.Date(a.dateAchat), System.DateTime.Today);
            }
        if (bat.travaux != null)
            foreach (var t in bat.travaux)
            {
                investi += t.coutTotal;
                if (t.emprunt && t.dureeMois > 0)
                    mens += RentabiliteCalculator.MensualiteEnCours(t.montantEmprunte, t.tauxInteretAnnuel, t.dureeMois,
                                                                   RentabiliteCalculator.Date(t.dateDebutTravaux), System.DateTime.Today);
            }
        mensualitesAn = mens * 12d;

        chargesAn = 0d;
        if (bat.charges != null)
        {
            int an = DateTime.Today.Year;
            foreach (var c in bat.charges)
                if (FacturationSuivi.TryEcheance(c.dateISO, out var d) && d.Year == an)
                    chargesAn += c.cout;
        }

        gagne = (loyers - mensualitesAn) * AnneesDepuisAcquisition(bat);
    }

    // Années (fractionnaires) écoulées depuis l'acquisition (date manuelle, sinon
    // achat le plus ancien). Sert au calcul du « Total gagné » cumulé.
    /// Revue 17 (D7a-06) : la date d'acquisition saisie ; une année avant 1900 (« 01/01/0001 » des bâtiments enregistrés sans
    /// date) n'en est pas une.
    public static bool AcquisitionSaisie(Batiment bat, out DateTime d)
        => FacturationSuivi.TryEcheance(bat?.dateAcquisitionISO, out d) && d.Year >= 1900;

    public static float AnneesDepuisAcquisition(Batiment bat)
    {
        DateTime acq;
        if (!AcquisitionSaisie(bat, out acq))
        {
            acq = DateTime.Today;
            if (bat.historiquesAchat != null)
                foreach (var a in bat.historiquesAchat)
                    if (FacturationSuivi.TryEcheance(a.dateAchat, out var d) && d < acq) acq = d;
        }
        return Mathf.Max(0f, (float)(DateTime.Today - acq).TotalDays / 365.25f);
    }

    public static string DateAcquisition(Batiment bat)
    {
        // Date saisie manuellement prioritaire, sinon date d'achat la plus ancienne.
        if (AcquisitionSaisie(bat, out var manuelle))   // Revue 17 (D7a-06)
            return manuelle.ToString("dd/MM/yyyy");
        if (bat.historiquesAchat == null || bat.historiquesAchat.Count == 0) return "—";
        DateTime plusAncienne = DateTime.MaxValue;
        foreach (var a in bat.historiquesAchat)
            if (FacturationSuivi.TryEcheance(a.dateAchat, out var d) && d < plusAncienne)
                plusAncienne = d;
        return plusAncienne == DateTime.MaxValue ? "—" : plusAncienne.ToString("dd/MM/yyyy");
    }

    private static string ResumeTravaux(Batiment bat)
    {
        if (bat.travaux == null || bat.travaux.Count == 0)
            return bat.travauxEnCours ? "En cours" : "Aucun";

        // Le plus récent avec description
        var dernier = bat.travaux[bat.travaux.Count - 1];
        string desc = string.IsNullOrEmpty(dernier.description) ? "Travaux" : dernier.description;
        if (desc.Length > 24) desc = desc.Substring(0, 24) + "…";

        if (FacturationSuivi.TryEcheance(dernier.dateDebutTravaux, out var debut) && dernier.dureeMois > 0)
        {
            var fin = debut.AddMonths(dernier.dureeMois);
            if (fin > DateTime.Now)
                return $"{desc} — fin {fin:MM/yyyy}";
        }
        return bat.travauxEnCours ? $"{desc} (en cours)" : $"{bat.travaux.Count} enregistrés";
    }

    private static string ResumeObjectifs(Batiment bat)
    {
        var items = bat.objectifs?.items;
        int aFaire = 0, obligatoires = 0;
        if (items != null)
            foreach (var o in items)
            {
                if (o.Fait) continue;
                if (o.importance == Objective.Importance.Obligatoire) obligatoires++;
                else aFaire++;
            }

        if (aFaire == 0 && obligatoires == 0) return "Aucun en cours";
        string s = $"{aFaire} à faire";
        if (obligatoires > 0)
            s += $" · <color=#D85A30>{obligatoires} obligatoire{(obligatoires > 1 ? "s" : "")}</color>";
        return s;
    }

    private static string EtatPilule(Batiment bat, out bool occupe)
    {
        occupe = false;
        var locs = BatimentPrefab.EnPlace(bat.locataireDuBatiment).ToList();   // revue 16c, D7a-02
        int total = locs?.Count ?? 0;
        if (total == 0) return "Vacant";                       // aucun lot loué

        int vacant = 0;
        foreach (var l in locs)
            if (string.IsNullOrEmpty(l.Name)) vacant++;

        if (vacant >= total) return "Vacant";                  // tous les lots vides
        if (vacant > 0) return vacant > 1 ? $"{vacant} lots vacants" : "1 lot vacant";

        occupe = true;                                          // tous occupés
        return "Occupé";
    }

    private static string LabelParking(ParkingState p) => p switch
    {
        ParkingState.ParkingPrive => "Parking privé",
        ParkingState.ParkingEnCopropiete => "Parking copro",
        _ => "Sans parking"
    };

    private static void Set(TMP_Text t, string v) { if (t != null) t.text = v; }

    // Vert si positif, terracotta si négatif, gris si nul.
    private static Color ColSign(double v) => v > 0 ? UITheme.Primaire : v < 0 ? UITheme.Alerte : UITheme.TexteSecondaire;
}
