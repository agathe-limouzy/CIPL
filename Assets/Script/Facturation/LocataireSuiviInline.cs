using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Suivi de facturation d'UN locataire, intégré en bandeau pleine largeur dans la
/// fiche (option A) : sélecteur d'année, tableau des factures avec état
/// À venir/À faire/Envoyé/Impayé/Payé + actions ; la GameObject devient une carte titrée.
/// Seule vue du suivi depuis le 28/09 (la vue plein écran a été supprimée) : un clic sur
/// une créance du menu arrive ici, via MontrerPour.
public class LocataireSuiviInline : MonoBehaviour
{
    LocatairePrefab _fiche; Locataire _loc;
    int _year;
    Transform _tableBox, _yearRow;
    bool _built;

    static readonly Color Accent = UITheme.Hex("#9A5B2E");
    static readonly Color AccentClair = UITheme.Hex("#F3E7D9");
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    Transform _extBody, _extTitre;

    public void Setup(LocatairePrefab fiche) => Setup(fiche, null, null);

    // Coquille externe : `extBody` = Content (tableau) ; `extTitre` = bandeau de
    // titre cloné (sélecteur d'année ajouté à droite). Si null → chrome interne.
    public void Setup(LocatairePrefab fiche, Transform extBody, Transform extTitre)
    {
        _fiche = fiche;
        _tous.Add(this);
        // La coquille n'est fournie qu'au premier appel, par LocataireFacturationFields.
        // Les appels suivants (Load, après chaque enregistrement) arrivent sans elle :
        // l'écraser ferait reconstruire le décor interne PAR-DESSUS la section de la
        // fiche, au lieu de la remplir.
        if (extBody != null) _extBody = extBody;
        if (extTitre != null) _extTitre = extTitre;
        _year = DateTime.Today.Year;
        Refresh();
    }

    // Rafraîchit le tableau (après génération/modification d'une facture, ou après
    // l'enregistrement de la fiche) — et rattrape le cas où le locataire n'existait
    // pas encore au premier appel.
    //
    // À la création d'une fiche, la section est construite AVANT que le locataire
    // entre dans `listLocataire` : `GetLocataire()` renvoyait null, le bandeau se
    // masquait, et plus rien ne le rallumait — le suivi restait vide jusqu'au
    // redémarrage de l'application. Pire, la sortie se faisait avant `Build()`, donc
    // la coquille était perdue. Le locataire est donc relu à CHAQUE passage.
    public void Refresh()
    {
        _aReconstruire = true;

        // Un suivi masqué faute de locataire (fiche tout juste créée) doit pouvoir se
        // rallumer : désactivé, il ne reçoit plus LateUpdate, donc il resterait vide
        // pour toujours — le défaut corrigé plus tôt, qui reviendrait par la fenêtre.
        if (!gameObject.activeSelf && _fiche != null && _fiche.GetLocataire() != null)
            gameObject.SetActive(true);
    }

    bool _aReconstruire;

    // La reconstruction est DIFFÉRÉE, pour deux raisons mesurées sur un simple
    // « Modifier + Sauvegarder » (2,9 s au total) :
    //
    // • elle était faite pour les 8 suivis existants alors qu'UN SEUL est affiché —
    //   356 ms dont sept huitièmes de travail que personne ne voit ;
    // • elle était faite DEUX fois pour le suivi visible, une fois par l'enregistrement
    //   du bâtiment, une fois par la réinitialisation de la fiche qui suit.
    //
    // Marquer puis reconstruire une seule fois en fin d'image règle les deux. Un suivi
    // masqué garde sa marque et se reconstruit à sa réapparition.
    void LateUpdate()
    {
        if (!_aReconstruire || !gameObject.activeInHierarchy) return;
        _aReconstruire = false;
        Reconstruire();
    }

    void Reconstruire()
    {
        _loc = _fiche != null ? _fiche.GetLocataire() : null;
        if (_loc == null) { gameObject.SetActive(false); return; }
        if (!_built) Build();
        RebuildYears();
        RebuildTable();
    }

    // Rafraîchit tous les Suivis ouverts. Appelé depuis l'enregistrement du bâtiment,
    // point de passage unique des 18 chemins qui modifient un locataire : le loyer
    // (RevisionPanel) et le dépôt (pop-up de révision) alimentent le suivi sans
    // passer par un panneau de facture, et laissaient donc un tableau périmé — ou
    // vide, sur une fiche tout juste créée.
    // Revue 17 (D9-13, lot E) : les suivis construits, tenus ici (ajout dans Setup, retrait à la destruction). Avant, chaque
    // enregistrement les cherchait dans toute la mémoire (Resources.FindObjectsOfTypeAll : 19 ms pour SCI (JBC), ≈ 250 ms
    // pour 300 locataires, mesuré le 16/11).
    static readonly HashSet<LocataireSuiviInline> _tous = new HashSet<LocataireSuiviInline>();

    void OnDestroy() => _tous.Remove(this);

    static LocataireSuiviInline[] Tous() { _tous.RemoveWhere(s => s == null); return _tous.ToArray(); }

    public static void RefreshTous()
    {
        foreach (var s in Tous())
            if (s != null && s._fiche != null) s.Refresh();
    }

    // Rafraîchit le Suivi de la fiche concernée (appelé par les panneaux de facture).
    public static void RefreshFor(LocatairePrefab fiche)
    {
        if (fiche == null) return;
        foreach (var s in Tous())
            if (s != null && s._fiche == fiche) s.Refresh();
        fiche.RefreshParcours();   // le bandeau du départ suit les factures émises
        fiche.RafraichirAlertesFacturation();
    }

    // ── Arrivée depuis « Créances » ─────────────────────────────────────────────

    /// Amène la fiche sur son suivi, à l'année demandée (0 : garder l'année
    /// affichée). Appelé au clic sur une facture de « Créances », juste après la
    /// sélection de la fiche.
    public static void MontrerPour(LocatairePrefab fiche, int annee)
    {
        if (fiche == null) return;
        foreach (var s in Tous())
            if (s != null && s._fiche == fiche) { s.Montrer(annee); return; }
    }

    void Montrer(int annee)
    {
        if (isActiveAndEnabled) { StartCoroutine(MontrerApres(annee)); return; }
        if (annee > 0) { _year = annee; Refresh(); }   // masqué : au moins la bonne année à sa réapparition
    }

    IEnumerator MontrerApres(int annee)
    {
        // La fiche vient d'être sélectionnée : ses initialisations passent d'abord
        // (Setup remet l'année courante, qui écraserait celle demandée).
        yield return null;
        if (annee > 0 && annee != _year) { _year = annee; Refresh(); }
        yield return new WaitForEndOfFrame();   // tableau reconstruit (LateUpdate) et mis en page
        Canvas.ForceUpdateCanvases();
        AmenerEnHaut();
    }

    // Fait défiler la fiche pour que le haut du suivi arrive en haut de la vue.
    void AmenerEnHaut()
    {
        var sr = GetComponentInParent<ScrollRect>();
        if (sr == null || sr.content == null) return;
        var contenu = sr.content;
        var vue = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
        var coins = new Vector3[4];
        ((RectTransform)transform).GetWorldCorners(coins);                   // [1] = coin haut gauche
        float depuisLeHaut = contenu.rect.yMax - contenu.InverseTransformPoint(coins[1]).y;
        float max = Mathf.Max(0f, contenu.rect.height - vue.rect.height);
        sr.StopMovement();
        contenu.anchoredPosition = new Vector2(contenu.anchoredPosition.x, Mathf.Clamp(depuisLeHaut - 12f, 0f, max));
    }

    // ── Construction (la GameObject devient la carte) ───────────────────────────

    void Build()
    {
        _built = true;

        // Mode coquille externe (clone de section de scène) : on ne crée pas le
        // décor, on ajoute juste le sélecteur d'année dans le bandeau et le tableau
        // dans le corps fournis.
        if (_extBody != null)
        {
            if (_extTitre != null)
            {
                // Le HLG du bandeau cloné étire ses enfants en hauteur → les boutons
                // d'année rempliraient les 58px. On désactive l'étirement (les enfants
                // gardent leur hauteur, centrée verticalement).
                var hlg = _extTitre.GetComponent<HorizontalOrVerticalLayoutGroup>();
                if (hlg != null) { hlg.childForceExpandHeight = false; hlg.childControlHeight = true; hlg.childAlignment = TextAnchor.MiddleLeft; }
                var sp = UIFactory.Rect("Spacer", _extTitre);
                UIFactory.LE(sp.gameObject, flexW: 1);
                UIFactory.Text(_extTitre, "Année", UITheme.Role.Donnee, UITheme.TexteSecondaire);
                _yearRow = _extTitre;
            }
            var rows0 = UIFactory.VBox(_extBody, 6, 14, 14, 12, 14, "Rows");
            _tableBox = rows0.transform;
            return;
        }

        var img = gameObject.AddComponent<Image>();
        img.color = UITheme.Carte; img.sprite = UIFactory.Rounded(); img.type = Image.Type.Sliced;
        UIFactory.Border(gameObject);
        var v = gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(0, 0, 0, 0); v.spacing = 0;
        v.childControlWidth = true; v.childControlHeight = true;
        v.childForceExpandWidth = true; v.childForceExpandHeight = false;

        // Bande de titre : titre à gauche, sélecteur d'année à droite.
        var band = UIFactory.Panel("TitleBand", transform, AccentClair);
        UIFactory.LE(band.gameObject, minH: 44, prefH: 44, flexH: 0);
        var bh = band.gameObject.AddComponent<HorizontalLayoutGroup>();
        bh.padding = new RectOffset(16, 16, 4, 4); bh.spacing = 8;
        bh.childControlWidth = true; bh.childControlHeight = true;
        bh.childForceExpandWidth = false; bh.childForceExpandHeight = true;
        bh.childAlignment = TextAnchor.MiddleLeft;
        UIFactory.Text(bh.transform, "Suivi de facturation", UITheme.Role.Page, Accent, true);
        var spacer = UIFactory.Rect("Spacer", bh.transform);
        UIFactory.LE(spacer.gameObject, flexW: 1);
        UIFactory.Text(bh.transform, "Année", UITheme.Role.Donnee, UITheme.TexteSecondaire);
        _yearRow = bh.transform;   // les boutons année sont ajoutés à la suite (à droite)

        // Corps : le tableau.
        var body = UIFactory.VBox(transform, 8, 14, 14, 12, 14, "Body");
        var tbl = UIFactory.VBox(body.transform, 6, 0, 0, 0, 0, "Rows");
        _tableBox = tbl.transform;
    }

    /// Les années d'avant les boutons (plus de trois ans avant `anneeCourante`) où le locataire a une facture (par son échéance),
    /// la plus récente d'abord. Pure, testée.
    public static List<int> AnneesAnciennes(Locataire loc, int anneeCourante)
    {
        var res = new List<int>();
        if (loc?.facturesEtat == null) return res;
        foreach (var f in loc.facturesEtat)
            if (f != null && FacturationSuivi.TryEcheance(f.echeanceISO, out var d) && d.Year < anneeCourante - 3 && !res.Contains(d.Year))
                res.Add(d.Year);
        res.Sort((a, b) => b.CompareTo(a));
        return res;
    }

    void RebuildYears()
    {
        foreach (Transform c in _yearRow) if (c.GetComponent<Button>() != null) Destroy(c.gameObject);
        // Chip modèle = un bouton de filtre des « améliorations » (même sprite/forme).
        var src = (_fiche != null && _fiche.objectivesManager != null) ? _fiche.objectivesManager.filterAllButton : null;
        int cur = DateTime.Today.Year;
        // Revue 17 (D10-21, lot F ; décision du 16/11) : les factures d'avant la première année à bouton restent consultables par
        // un menu « Avant AAAA » ; l'année choisie s'y affiche, allumée. Sans facture ancienne, pas de menu.
        var anciennes = AnneesAnciennes(_loc, cur);
        if (anciennes.Count > 0)
        {
            var labels = new List<string> { $"Avant {cur - 3}" };
            var ids = new List<string> { "" };
            foreach (int a in anciennes) { labels.Add(a.ToString()); ids.Add(a.ToString()); }
            bool choisie = anciennes.Contains(_year);
            var menu = UIDropdown.Create(_yearRow, labels, ids, choisie ? ids.IndexOf(_year.ToString()) : 0,
                i => { if (i > 0 && int.TryParse(ids[i], out int a)) { _year = a; RebuildYears(); RebuildTable(); } }, 34);
            menu.name = "AnneesAnciennes";
            UIFactory.LE(menu.gameObject, prefW: 132, minW: 132, flexW: 0, minH: 34, prefH: 34, flexH: 0);
            if (choisie)
            {
                menu.GetComponent<Image>().color = UITheme.Hex("#A9741C");
                foreach (var t in menu.GetComponentsInChildren<TMP_Text>(true)) t.color = Color.white;
            }
        }
        for (int y = cur - 3; y <= cur + 1; y++)
        {
            int yy = y;
            bool on = y == _year;
            Button b;
            GameObject chip = null;
            if (src != null)
            {
                var go = Instantiate(src.gameObject, _yearRow);
                go.name = "Year" + y;
                go.SetActive(true);
                chip = go;
                b = go.GetComponent<Button>();
                var lbl = go.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null) { lbl.text = y.ToString(); lbl.color = on ? Color.white : UITheme.TextePrincipal; }
                var im = go.GetComponent<Image>();
                if (im != null) im.color = on ? UITheme.Hex("#A9741C") : UITheme.Hex("#E6E3DA");
                var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
                le.minWidth = 62; le.preferredWidth = 62; le.flexibleWidth = 0;
                le.minHeight = 34; le.preferredHeight = 34; le.flexibleHeight = 0;
                var rt = (RectTransform)go.transform; rt.localScale = Vector3.one; rt.sizeDelta = new Vector2(62, 34);
            }
            else
            {
                b = UIFactory.Button(_yearRow, y.ToString(), on ? UITheme.Hex("#A9741C") : UITheme.Hex("#E6E3DA"),
                    on ? Color.white : UITheme.TextePrincipal, 34, UITheme.Role.Action, false);
                UIFactory.LE(b.gameObject, prefW: 62, minW: 62, flexW: 0, minH: 34, prefH: 34, flexH: 0);
                chip = b.gameObject;
            }
            if (b != null) { b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { _year = yy; RebuildYears(); RebuildTable(); }); }
            // Pastille si l'année contient une facturation à faire / en attente / impayée.
            var pc = YearAlerteColor(yy);
            if (chip != null && pc.HasValue) AjouteYearPastille(chip, pc.Value);
        }
    }

    // Rouge si un impayé, ambre s'il y a du « à faire » / « en attente d'envoi »,
    // sinon rien (année sans action). Pastille posée en haut-droite du chip.
    Color? YearAlerteColor(int y)
    {
        if (_loc == null) return null;
        bool impaye = false, autre = false;
        foreach (var l in FacturationSuivi.LignesAffichees(_loc, y))
        {
            var e = FacturationSuivi.EtatDe(l, _loc);   // Revue 17 (D4-05, coutures) : avec les délais propres du locataire, comme la pastille d'état
            if (e == FacturationSuivi.Etat.Impaye) impaye = true;
            else if (e == FacturationSuivi.Etat.AFaire || e == FacturationSuivi.Etat.AttenteEnvoi) autre = true;
        }
        if (impaye) return UITheme.Alerte;
        if (autre) return UITheme.Hex("#A9741C");
        return null;
    }

    static void AjouteYearPastille(GameObject chip, Color c)
    {
        var p = UIFactory.Panel("Pastille", chip.transform, c);
        p.raycastTarget = false;
        var rt = (RectTransform)p.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 1f);
        rt.sizeDelta = new Vector2(10f, 10f);
        rt.anchoredPosition = new Vector2(-2f, -2f);
    }

    // ── Tableau ─────────────────────────────────────────────────────────────────

    void RebuildTable()
    {
        if (_tableBox == null || _loc == null) return;
        foreach (Transform c in _tableBox) Destroy(c.gameObject);

        // La ligne vient du prefab SuiviFactureRow, porté par la fiche (les deux vues
        // du suivi sont créées par code et ne peuvent pas recevoir de référence par
        // l'inspecteur). Sans lui, aucun tableau : on le dit, plutôt que d'afficher
        // une carte vide sans cause visible.
        var prefab = _fiche != null ? _fiche.suiviRowPrefab : null;
        if (prefab == null)
        {
            Debug.LogError("Suivi de facturation : le champ « suiviRowPrefab » n'est pas câblé "
                + "sur le prefab LocatairePrefab — le tableau ne peut pas être construit.");
            return;
        }

        var lignes = FacturationSuivi.LignesAffichees(_loc, _year);

        var card = UIFactory.Panel("Card", _tableBox, UITheme.Carte);
        UIFactory.Border(card.gameObject);
        var cv = card.gameObject.AddComponent<VerticalLayoutGroup>();
        // Explicite : le defaut d'Unity est TRUE, et un groupe qui « veut s'etendre »
        // propage un flexibleHeight jusqu'en haut de la hierarchie — c'est ce qui
        // creusait 104 px de blanc dans la section Loyer.
        cv.childForceExpandHeight = false;
        cv.spacing = 0; cv.padding = new RectOffset(0, 0, 0, 0);
        cv.childControlWidth = true; cv.childControlHeight = true; cv.childForceExpandWidth = true;
        card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Ligne(prefab, cv.transform).SetupEntete("Facture", "Échéance", "Montant TTC", "État", "Actions",
            UITheme.Hex("#EDEBE3"), UITheme.TexteSecondaire);

        if (lignes.Count == 0)
        {
            // Locataire incomplet : dire pourquoi le suivi est vide, et quoi faire.
            var etape = ParcoursLocataire.Prochaine(_loc);
            string vide = etape == ParcoursLocataire.Etape.Termine
                ? "Aucune facture pour cette année."
                : "Le suivi de facturation apparaîtra une fois le locataire complet. " + ParcoursLocataire.Consigne(etape);
            Ligne(prefab, cv.transform).SetupVide(vide, UITheme.Carte, UITheme.TexteSecondaire);
            return;
        }

        int i = 0;
        foreach (var l in lignes)
        {
            // Revue 17 (D4-05, coutures) : l'état qui décide des boutons (« Rappel »…) lit les délais propres du locataire, comme la
            // pastille (EtatAffiche) : avant, pastille « Envoyé » et bouton « Rappel » sur la même ligne.
            var etat = FacturationSuivi.EtatDe(l, _loc);
            bool clot = FacturationSuivi.EstGrisee(etat);   // reprise, franchise, hors bail → grisée
            var couleurs = new SuiviRowUI.Couleurs(
                clot ? UITheme.Hex("#F0EEE8") : ((i % 2 == 0) ? UITheme.Carte : UITheme.Hex("#F6F4EC")),
                clot ? UITheme.TexteSecondaire : UITheme.TextePrincipal,
                clot ? UITheme.Hex("#B7B6B0") : UITheme.TexteSecondaire);
            i++;
            var lgn = l;
            var row = Ligne(prefab, cv.transform);
            var affiche = FacturationSuivi.EtatAffiche(_loc, l);   // « Partiel » : réglée en partie (08/10)
            // Étape 18b : où en est la facture électronique (Plateforme, À renvoyer, Encaissée déclarée…).
            // BI8 (02/11) : une régul regroupée a plusieurs lignes pour UNE facture ; la facture électronique est portée par l'une
            // d'elles (même PDF), les autres reprennent sa pastille.
            string pastille = FactureElectronique.Pastille(l)
                ?? FacturationSuivi.MemeFacture(_loc, l.key).Select(FactureElectronique.Pastille).FirstOrDefault(p => p != null);
            string libelle = pastille == null ? Libelle(l) : $"{Libelle(l)}  <size=80%><color=#16697A>· {pastille}</color></size>";
            row.Setup(libelle, Ech(l.echeanceISO), MontantLigne(l, etat), couleurs,
                FacturationSuivi.EtatLibelle(affiche), EtatBg(affiche), EtatFg(affiche),
                // Ligne grisée (reprise, franchise, hors bail) : pastille statique, aucune action.
                !clot, () => OpenStatutMenu(lgn, (RectTransform)row.pastille.transform),
                Actions(l, etat),
                // Revue 17 (2c, décisions du 06/11, retours de BP1) : le bouton « Auto » à côté de la pastille, sur une ligne pas encore
                // partie ni grisée : allumé, CIPL gère la ligne ; éteint, elle est bloquée « À faire ».
                FacturationSuivi.AvecBoutonAuto(_loc, l) ? FacturationSuivi.AutoAllume(l) : (bool?)null,
                () => BasculerAuto(lgn));
            // Décision du 29/11 : dépôt initialisé « pas encore demandé » : un « ! » sur le « Générer » de sa ligne, tant que sa
            // facture n'est pas faite (FacturationAlertes.DepotADemander ; le reste du chemin suit par « À traiter »).
            if (l.key == FacturationSuivi.CleDepotInitial && FacturationAlertes.DepotADemander(_loc))
                foreach (var b in row.GetComponentsInChildren<Button>(true))
                {
                    var t = b.GetComponentInChildren<TMP_Text>(true);
                    if (t != null && t.text == "Générer") Notifications.Montrer(b, NiveauNotif.AVenir, 16f, 6f);
                }
        }
    }

    SuiviRowUI Ligne(GameObject prefab, Transform parent)
        => Instantiate(prefab, parent).GetComponent<SuiviRowUI>();

    // Actions de la ligne, dans l'ordre d'affichage — 4 au maximum (le prefab en
    // porte 4), ce que le pire cas atteint tout juste : PDF · Corriger · Rappel.
    List<(string libelle, Action onClick)> Actions(FactureEtat l, FacturationSuivi.Etat etat)
    {
        var a = new List<(string libelle, Action onClick)>();
        if (FacturationSuivi.EstGrisee(etat)) return a;   // reprise, franchise, hors bail : rien à faire
        string pdfAbs = FacturationSuivi.CheminPdf(l, _fiche.batimentPrefabOrigin.getName(), _loc.Name);
        // Sur le cloud, une facture émise ailleurs peut ne pas être encore arrivée ici (Drive) :
        // elle est lue depuis le cloud à l'ouverture (étape 6b).
        bool genere = !string.IsNullOrEmpty(pdfAbs) && (File.Exists(pdfAbs) || SessionCloud.Active);
        if (genere)
        {
            a.Add(("PDF", () => DocumentsCloud.Ouvrir(pdfAbs)));
            // Facture déjà partie → « Corriger » (crée une version corrigée, même numéro) ;
            // sinon « Refaire » (regénère).
            // La ligne est TOUJOURS transmise : elle désigne la période à ouvrir.
            // Sans elle, « Refaire » ouvrait le panneau sur la dernière période
            // mémorisée — on croyait refaire mars et on éditait avril.
            // Correction ou simple remplacement, c'est FactureEmission.Preparer qui
            // tranche, d'après le statut réel de la facture.
            // Revue 17 (D4-10, coutures) : la règle de l'émission elle-même, pour tous les types. Avant : « Corriger » pour un loyer
            // envoyé ou impayé seulement ; un loyer payé, une régularisation, une refacturation ou un dépôt partis affichaient
            // « Refaire » alors qu'une « corrigée(X) » allait partir. Un état posé à la main, sans PDF, n'arrive pas ici (`genere`).
            bool corrigeable = FactureEmission.SeraUneCorrection(_loc, l.key);
            a.Add((corrigeable ? "Corriger" : "Refaire", () => OuvrirGeneration(l.type, l)));
        }
        // La ligne désigne la période à ouvrir : cliquer « Générer » sur le loyer
        // d'octobre doit ouvrir le panneau sur octobre, et non sur la dernière
        // période éditée.
        else a.Add(("Générer", () => OuvrirGeneration(l.type, l)));

        // Facture impayée → option « rappel d'échéance » (brouillon email manuel).
        if (etat == FacturationSuivi.Etat.Impaye)
            a.Add(("Rappel", () => FactureRappelService.Demander(_loc, l, () =>
            {
                _fiche.batimentPrefabOrigin.SaveAfterModifyToDoListLocataire();
                RebuildTable();
            })));

        // Loyer payé sur bail NON commercial → possibilité d'émettre la quittance de loyer.
        // L'état « Payé » peut être forcé à la main sur une ligne JAMAIS émise : sans le
        // contrôle numéro + PDF, on éditait une quittance (un reçu) pour une facture
        // qui n'existe pas.
        bool reellementEmise = !string.IsNullOrEmpty(l.numero) && !string.IsNullOrEmpty(l.pdfPath);
        if (etat == FacturationSuivi.Etat.Paye && l.type == "Loyer"
            && !Locataire.EstBailCommercial(_loc.typeDeBail)
            && reellementEmise)
            a.Add(("Quittance", () => FactureQuittanceService.Emettre(_fiche, _loc, l)));
        return a;
    }

    // ── Menu de changement d'état ───────────────────────────────────────────────

    void OpenStatutMenu(FactureEtat ligne, RectTransform anchor)
    {
        var root = (FindObjectOfType<Canvas>()?.rootCanvas.transform) ?? transform;
        var scrim = UIFactory.Rect("StatutScrim", root);
        UIFactory.Stretch(scrim);
        scrim.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.01f);
        var sBtn = scrim.gameObject.AddComponent<Button>();
        scrim.SetAsLastSibling();
        sBtn.onClick.AddListener(() => Destroy(scrim.gameObject));

        var listBg = UIFactory.Panel("StatutList", scrim, UITheme.Carte);
        UIFactory.Border(listBg.gameObject);
        var vlg = listBg.gameObject.AddComponent<VerticalLayoutGroup>();
        // Explicite : le defaut d'Unity est TRUE, et un groupe qui « veut s'etendre »
        // propage un flexibleHeight jusqu'en haut de la hierarchie — c'est ce qui
        // creusait 104 px de blanc dans la section Loyer.
        vlg.childForceExpandHeight = false;
        vlg.spacing = 2; vlg.padding = new RectOffset(4, 4, 4, 4);
        vlg.childControlWidth = true; vlg.childControlHeight = true; vlg.childForceExpandWidth = true;
        listBg.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var lrt = (RectTransform)listBg.transform;
        lrt.anchorMin = lrt.anchorMax = Vector2.zero;
        lrt.sizeDelta = new Vector2(190, 0);

        Action<string> set = statut =>
        {
            // Décision du 17/11 : réglée par ses versements, elle ne repasse pas « Envoyé » ni « Impayé » d'ici (elle gardait ses versements :
            // « Partiel · reste — »). Elle se rouvre par « Paiement partiel… », en retirant un versement.
            if (FacturationSuivi.RefusQuitterPaye(_loc, ligne, statut) is string reglee) { Destroy(scrim.gameObject); ConfirmDialog.Erreur(reglee); return; }
            // Retour BN17 (décisions du 04/11) : « Payé » attend le remboursement de ce que nous devons (trop-perçu, avoir).
            float aRendre = FacturationSuivi.ARembourser(_loc, ligne.key);
            if (statut == "Paye" && aRendre > 0f && FacturationSuivi.EtatAffiche(_loc, ligne) == FacturationSuivi.Etat.ARembourser)
            {
                Destroy(scrim.gameObject);
                ConfirmDialog.Erreur($"Il reste {Montant(aRendre)} à rembourser au locataire : enregistrez d'abord le remboursement (« Remboursé… »).");
                return;
            }
            if (scrim != null) Destroy(scrim.gameObject);   // D4-02 : déjà fermé par la confirmation du départ
            AppliquerStatut(ligne, statut);
        };
        MenuItem(vlg.transform, "Payé", () => set("Paye"));
        // Retour BN17 (décisions du 04/11) : ce que nous devons au locataire (trop-perçu, avoir) se rembourse avant « Payé ».
        if (FacturationSuivi.EtatAffiche(_loc, ligne) == FacturationSuivi.Etat.ARembourser)
            MenuItem(vlg.transform, "Remboursé…", () =>
            {
                Destroy(scrim.gameObject);
                VersementsPanel.Rembourser(_fiche, ligne, () =>
                {
                    RebuildTable();
                    _fiche.RefreshParcours();
                    _fiche.RafraichirAlertesFacturation();
                });
            });
        // Paiement partiel (08/10) : les versements d'une facture émise.
        var etatLigne = FacturationSuivi.EtatDe(ligne, _loc);
        FacturationSuivi.Solde(_loc, ligne.key, out float total, out float paye);
        if (total > 0f && FacturationSuivi.Porteuse(_loc, ligne.key) != null
            && (etatLigne == FacturationSuivi.Etat.Envoye || etatLigne == FacturationSuivi.Etat.Impaye
                || (etatLigne == FacturationSuivi.Etat.Paye && paye > 0f)))
            MenuItem(vlg.transform, "Paiement partiel…", () =>
            {
                Destroy(scrim.gameObject);
                VersementsPanel.Ouvrir(_fiche, ligne, () =>
                {
                    RebuildTable();
                    _fiche.RefreshParcours();
                    _fiche.RafraichirAlertesFacturation();
                });
            });
        MenuItem(vlg.transform, "Impayé", () => set("Impaye"));
        MenuItem(vlg.transform, "Envoyé", () => set("Envoye"));
        // Revue 17 (D4-02, décision du 05/11 ; 2c, décisions du 06/11) : le menu ne dit que les faits. « À faire » et
        // « Automatique » sont devenus le bouton « Auto », à côté de la pastille, sur une ligne pas encore partie (BasculerAuto).
        // Une facture partie ne se dé-émet pas ; un « Payé » cliqué par erreur se défait par « Envoyé ». Seule sortie : le loyer
        // d'une période entièrement après le départ, parti, préparé ou mis à la main, se retire du suivi (DepartLocataire.Retirable,
        // relecture du 07/11) ; s'il est parti, la confirmation rappelle l'avoir à envoyer, selon ce qui a été réglé.
        if (DepartLocataire.Retirable(_loc, ligne))
            MenuItem(vlg.transform, "Retirer du suivi…", () =>
            {
                Destroy(scrim.gameObject);
                ConfirmDialog.Instance?.Show("Retirer ce loyer du suivi ?", DepartLocataire.ConfirmationRetrait(_loc, ligne),
                    () => set(""), "Retirer du suivi");
            });

        // Placement intelligent : sous l'ancre, ou au-dessus s'il manque de place en bas.
        UIFactory.PlacePopup(lrt, anchor);
    }

    // Écrit un statut choisi à la main (menu de la pastille, bouton « Auto »), enregistre et redessine le suivi.
    void AppliquerStatut(FactureEtat ligne, string statut)
    {
        // Le bâtiment porte les charges : sans lui, marquer « payé » ne les encaisserait pas.
        FacturationSuivi.SetStatut(_loc, ligne, statut,
            _fiche.batimentPrefabOrigin != null ? _fiche.batimentPrefabOrigin.getBatiment() : null);
        _fiche.batimentPrefabOrigin.SaveAfterModifyToDoListLocataire();
        FactureElectronique.Rattraper(_fiche.batimentPrefabOrigin, _loc);   // étape 18b : « Encaissée »
        RebuildTable();
        _fiche.RefreshParcours();   // « Payé » peut faire avancer le départ (archivage)
        _fiche.RafraichirAlertesFacturation();
    }

    // Revue 17 (2c, décisions du 06/11, retours de BP1) : clic sur le bouton « Auto ». Éteint, la ligne est bloquée « À faire » :
    // une facture préparée n'est plus proposée à l'envoi. Rallumé, CIPL reprend la main : une facture préparée repart en attente
    // d'envoi, sinon l'état suit les dates (FacturationSuivi.StatutApresBoutonAuto).
    void BasculerAuto(FactureEtat ligne)
    {
        var rec = _loc.facturesEtat?.FirstOrDefault(x => x.key == ligne.key);
        string avant = rec?.statut;
        bool preparee = rec != null && !string.IsNullOrEmpty(rec.numero) && !string.IsNullOrEmpty(rec.pdfPath);
        string statut = FacturationSuivi.StatutApresBoutonAuto(_loc, rec);
        AppliquerStatut(ligne, statut);
        // Revue 17 (2c, relecture du 07/11) : le message dit ce qui s'est passé, d'après l'état d'avant le clic.
        string facture = $"La facture « {ligne.libelle} »";
        if (statut == "AttenteEnvoi")
        {
            var envoi = FacturationSuivi.DateEnvoi(rec.type, rec.echeanceISO, _loc);
            string quand = envoi.HasValue && envoi.Value > DateTime.Today ? $"le {envoi.Value:dd/MM/yyyy}" : "au prochain lancement de " + Marque.Nom;
            UndoToast.Instance?.ShowInfo(rec.plateformeEtat == "refusee"
                ? $"{facture} repart en attente d'envoi, mais la plateforme l'a refusée : refaites-la avant l'envoi."
                : $"{facture} repart en attente d'envoi : elle vous sera proposée à l'envoi {quand}.");
        }
        else if (statut == "AFaire" && avant == "AttenteEnvoi")
            UndoToast.Instance?.ShowInfo($"{facture} est bloquée « À faire » : elle ne sera pas proposée à l'envoi.");
        else if (string.IsNullOrEmpty(statut) && avant == "AFaire" && preparee)
            UndoToast.Instance?.ShowInfo($"{facture} ne correspond plus à ce qui est dû (départ, montant ou périodicité changés) : "
                + "refaites-la (« Refaire », même numéro) pour l'envoyer.");
    }

    void MenuItem(Transform parent, string label, Action onClick)
    {
        var b = UIFactory.Button(parent, label, UITheme.Carte, UITheme.TextePrincipal, 34, UITheme.Role.Action, false);
        b.onClick.AddListener(() => onClick());
    }

    void OuvrirGeneration(string type, FactureEtat ligneCiblee = null)
    {
        // Parcours : aucune facture tant que général, bail, loyer et dépôt manquent.
        string bloque = ParcoursLocataire.FacturationBloquee(_loc);
        if (bloque != null) { ConfirmDialog.Erreur(bloque); return; }
        // Revue 17 (lot 6b, décision du 09/11) : un loyer parti puis retiré du suivi (départ annulé ou repoussé : « Refaire » revient)
        // ne se refait pas, son numéro et le PDF reçu seraient écrasés : il se remet « Envoyé » ou « Payé » par son état.
        // Décision du 26/11 (cas BS12) : sauf s'il a été annulé par un avoir : lui se refait, en facture neuve (ARefaireApresAvoir).
        if (FactureEmission.RefusRetire(_loc, ligneCiblee) is string retire) { ConfirmDialog.Erreur(retire); return; }
        // D5-20 (décision du 17/11, essai D5-N2) : une facture transmise par une autre entreprise ne se corrige jamais d'ici : refus dès le
        // clic, le formulaire ne s'ouvre pas (avant : il s'ouvrait, et le refus venait à « Corriger et envoyer », après celui du RIB).
        if (FactureElectronique.RefusOrigine(ligneCiblee, ligneCiblee?.libelle) is string origine) { ConfirmDialog.Erreur(origine); return; }
        switch (type)
        {
            case "Loyer": FactureLoyerPanel.OpenLoyer(_fiche, ligneCiblee); break;
            case "Regul": FactureRegulPanel.OpenRegul(_fiche, ligneCiblee); break;
            case "Refac": FactureRefacPanel.OpenRefac(_fiche, ligneCiblee); break;
            // Révision : l'année vient de la date de révision de la fiche. La ligne ne
            // sert qu'à reconnaître le dépôt initial (« depot-initial »).
            case "Depot": FactureDepotPanel.OpenDepot(_fiche, ligneCiblee); break;
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    /// Libellé de la ligne, augmenté de l'écart d'échéance quand il y en a un : une
    /// facture préparée garde la date imprimée sur son PDF, même si les modalités ont
    /// changé depuis. Sans cette mention, l'écart n'apparaissait nulle part et la date
    /// d'envoi, calculée sur l'ancienne échéance, semblait fausse.
    string Libelle(FactureEtat l)
    {
        // Revue 17 (D4-01, décision du 05/11, lot 6) : un loyer préparé au nom d'un autre que le titulaire de sa période (cession
        // saisie après) est retenu à l'envoi : la ligne le dit, et « Refaire » le refait au même numéro au nom du titulaire.
        if (l.statut == "AttenteEnvoi" && Cessions.HorsTitulaire(_loc, l))
            return $"{l.libelle}  <color=#854F0B>(préparé au nom de {l.acheteur}, la période est à {Cessions.Titulaire(_loc, l)} : à refaire)</color>";
        // Revue 17 (coutures, reste du lot 12) : retenue au lancement (préparée sans facture électronique alors qu'elle doit partir par
        // la plateforme le jour de son départ : FactureEnvoiAuto.Retenue) : la ligne le dit aussi, pas seulement le message du lancement.
        if (FactureEnvoiAuto.Retenue(_loc, l, DateTime.Today))
            return $"{l.libelle}  <color=#854F0B>(préparée sans facture électronique, elle doit partir par Super PDP : à refaire)</color>";
        var attendue = FacturationSuivi.EcheanceAttendue(_loc, l);
        return attendue.HasValue
            ? $"{l.libelle}  <color=#854F0B>(modalités : {attendue.Value:dd/MM} — refaire ?)</color>"
            : l.libelle;
    }

    // BI8 (02/11) : un avoir (montant négatif) s'affiche avec son signe ; « — » seulement sans montant.
    static string Montant(float v) => Math.Abs(v) > 0.004f ? v.ToString("#,##0.00", Fr) + " €" : "—";

    // Réglée en partie (08/10) : « reste 200,00 € », puis « sur 1 000,00 € » en petit — sur
    // une seule ligne, le texte (209 px) débordait la colonne de 140 ; deux lignes tiennent
    // dans la hauteur de ligne (33 px sur 46).
    string MontantLigne(FactureEtat l, FacturationSuivi.Etat etat)
    {
        FacturationSuivi.Solde(_loc, l.key, out float total, out float paye);
        // Retour BN17 (décisions du 04/11) : ce que nous devons au locataire : le trop-perçu d'une facture payée puis corrigée à
        // la baisse, ou ce qui reste d'un avoir ; la pastille dit « À rembourser ».
        bool emise = etat == FacturationSuivi.Etat.Envoye || etat == FacturationSuivi.Etat.Impaye || etat == FacturationSuivi.Etat.Paye;
        float aRendre = emise ? FacturationSuivi.ARembourser(_loc, l.key) : 0f;
        if (aRendre > 0f && total > 0f) return $"{Montant(l.montant)}\n<size=80%><color=#854F0B>trop-perçu {Montant(aRendre)}</color></size>";
        if (aRendre > 0f && Math.Abs(aRendre + total) > 0.005f)
            return $"reste {Montant(aRendre)}\n<size=80%><color=#5F5E5A>sur {Montant(total)}</color></size>";
        if (aRendre > 0f) return Montant(l.montant);
        // Décision du 24/11 (cas BS11) : une ligne qui n'est plus due (« Hors bail » après un retrait du suivi, période reprise,
        // franchise) affiche son montant seul. Avant : « reste 320,00 € sur 720,00 € » à côté de « Hors bail ».
        // Décision du 26/11 (cas BS12) : ni une ligne pas émise : un loyer retiré du suivi puis annulé par un avoir redevient « À faire »
        // avec les versements de la facture annulée (avant : « reste — sur 756,00 € » à côté de « À faire »). Grisée : jamais émise.
        if (!emise || paye <= 0f || etat == FacturationSuivi.Etat.Paye) return Montant(l.montant);
        return $"reste {Montant(total - paye)}\n<size=80%><color=#5F5E5A>sur {Montant(total)}</color></size>";
    }
    static string Ech(string iso) => DateTime.TryParse(iso, out var d) ? d.ToString("dd/MM/yyyy") : "—";

    static Color EtatBg(FacturationSuivi.Etat e)
    {
        switch (e)
        {
            case FacturationSuivi.Etat.AVenir: return UITheme.Fond;
            case FacturationSuivi.Etat.AFaire: return UITheme.AttentionClair;
            case FacturationSuivi.Etat.AttenteEnvoi: return UITheme.Hex("#EDE8F6");
            case FacturationSuivi.Etat.Envoye: return UITheme.Hex("#E6F1FB");
            case FacturationSuivi.Etat.Impaye: return UITheme.Hex("#FCEBEB");
            case FacturationSuivi.Etat.ARembourser:
            case FacturationSuivi.Etat.Partiel: return UITheme.Hex("#FFE8D6");
            case FacturationSuivi.Etat.Cloture:
            case FacturationSuivi.Etat.Franchise:
            case FacturationSuivi.Etat.HorsBail: return UITheme.Hex("#ECEAE3");
            default:                           return UITheme.PrimaireClair;
        }
    }

    static Color EtatFg(FacturationSuivi.Etat e)
    {
        switch (e)
        {
            case FacturationSuivi.Etat.AVenir: return UITheme.TexteSecondaire;
            case FacturationSuivi.Etat.AFaire: return UITheme.Hex("#854F0B");
            case FacturationSuivi.Etat.AttenteEnvoi: return UITheme.Hex("#6A5AA0");
            case FacturationSuivi.Etat.Envoye: return UITheme.Hex("#185FA5");
            case FacturationSuivi.Etat.Impaye: return UITheme.Erreur;
            case FacturationSuivi.Etat.ARembourser:
            case FacturationSuivi.Etat.Partiel: return UITheme.Hex("#B4520A");
            case FacturationSuivi.Etat.Cloture:
            case FacturationSuivi.Etat.Franchise:
            case FacturationSuivi.Etat.HorsBail: return UITheme.TexteSecondaire;
            default:                           return UITheme.Primaire;
        }
    }

}
