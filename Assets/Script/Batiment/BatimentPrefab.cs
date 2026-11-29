using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BatimentPrefab : PrefabBatLoc
{
    // Caracterristque 
    public InputAndText nameOfTheBuiding;
    public InputAndText tailleBatimentText;
    public InputAndText tailleTerrainText;
    public InputAndText cadastralTxt;      // référence cadastrale (info générale bâtiment)
    public DateInputController acquisitionDate;   // date d'acquisition (saisie manuelle)

    [Header("En-tête fiche")]
    public TMP_Text txtTitreFiche;         // titre du bandeau = nom du bâtiment
    public TMP_Text avatarInitiales;       // initiales dans l'avatar du bandeau

    [Header("Rentabilité")]
    public RentabiliteGlobaleController rentabiliteGlobale;

    public MapController mapController;
    public ObjectivesManager objectivesManager;
    public TMP_Dropdown ParkingDropdown;



    public Button btnPLU;

    private Batiment batiment;

    [Header("Loyer total")]
    public TMP_Text txtLoyerTotalAnnuel;   // Affiché seulement si > 1 locataire
    public GameObject loyerTotalContainer; // Le GameObject parent (label + valeur)


    [Header("Locataire")]
    public List<Locataire> listLocataire = new List<Locataire>();
    public Dictionary<Locataire, LocatairePrefab> dictionnairelocataire = new Dictionary<Locataire, LocatairePrefab>();
    public GameObject locatairePrefab;
    public GameObject locataireContent;
    public MenuManager menulocataire;

    [Header("Vue résumé / fiche complète")]
    public BatimentSummaryView summaryView;   // la vue résumé (carte + liste + bande)
    public GameObject fichePanel;             // le Content Prefab existant (fiche détaillée)
    public Button btnRetourResume;            // dans la fiche : retour au résumé
    public GameObject vueLocatairePanel;      // vue plein écran des fiches locataires
    public Button btnRetourResumeLocataire;   // dans la vue locataire : retour au résumé

    [Header("Liste locataires (lignes cliquables)")]
    public Transform locataireRowContainer;
    public GameObject locataireRowPrefab;

    [Header("Sections repliables")]
    public CollapsibleSection[] sections; // assigner dans l'Inspector
    private bool[] _sectionStateSnapshot;

    [Header("Navigation")]
    public Button btnRetourMenu;


    /// Revue 16c (D7a-02) : la règle unique « compte dans le bâtiment » : ni archivé, ni parti. Le loyer total, la
    /// surface disponible, le nombre de lots et l'état du bâtiment passent par là. Revue 17 (D7a-05) : ni pas encore arrivé (un
    /// remplaçant compte à partir de son bail, l'ancien jusqu'à son départ) ; les lots, eux, gardent leurs occupants à venir
    /// (LotsBatiment.Occupes).
    public static IEnumerable<Locataire> EnPlace(IEnumerable<Locataire> lots)
        => (lots ?? Enumerable.Empty<Locataire>()).Where(l => l != null && !l.archive && !l.EstParti && !l.EstAVenir);   // Revue 17 (D7a-05)

    /// Revue 16c (D7a-03) : enregistrer ou modifier le bâtiment reconstruit toutes les fiches locataires ; une fiche en
    /// saisie y perdrait tout. Refus au centre, en nommant le locataire ; vrai si refusé.
    bool RefuserSiLocataireEnSaisie()
    {
        string nom = dictionnairelocataire.Values.FirstOrDefault(p => p != null && p.EnEdition)?.getName();
        if (nom == null) return false;
        ConfirmDialog.Erreur($"Enregistrez d'abord la fiche de « {nom} » : elle est en cours de saisie.");
        return true;
    }

    /// Revue 16c (D7a-08) : une fiche créée par « + Ajouter » n'entre dans le bâtiment qu'à son premier « Sauvegarder ».
    public void Inscrire(Locataire loc)
    {
        if (loc != null && !batiment.locataireDuBatiment.Contains(loc)) batiment.locataireDuBatiment.Add(loc);
    }

    /// Revue 17 (D7a-16, lot D, décision du 11/11) : une fiche créée par « + Ajouter », jamais enregistrée (absente du bâtiment), qui
    /// porte encore le nom par défaut (ou rien) : quitter vers le résumé l'abandonne. Un nom tapé la garde en saisie. Pure, testée.
    public static bool CreationAbandonnee(Locataire loc, Batiment bat, string nomSaisi)
        => loc != null && (bat?.locataireDuBatiment == null || !bat.locataireDuBatiment.Contains(loc))
           && (string.IsNullOrWhiteSpace(nomSaisi) || nomSaisi.Trim() == Data.NomParDefaut);

    /// Retire de l'écran les créations abandonnées, sans passer par le serveur (rien n'y est parti). Avant, la fiche restait en saisie
    /// toute la session : « Modifier » du bâtiment refusé et changements des collègues sur ce bâtiment retenus. Une fiche neuve
    /// n'a pas de verrou ; elle ne vit que dans la liste, le dictionnaire et l'onglet, retirés ici.
    void RetirerCreationsAbandonnees()
    {
        var abandonnees = dictionnairelocataire.Where(kv => kv.Value != null && kv.Value.EnEdition
            && CreationAbandonnee(kv.Key, batiment, kv.Value.nameOfLocataire != null && kv.Value.nameOfLocataire.inputModify != null
                                                    ? kv.Value.nameOfLocataire.inputModify.text : "")).ToList();
        if (abandonnees.Count == 0) return;
        foreach (var kv in abandonnees)
        {
            listLocataire.Remove(kv.Key);
            dictionnairelocataire.Remove(kv.Key);
            menulocataire.RemoveTabAndBuilding(kv.Value);
            Destroy(kv.Value.gameObject);
        }
        RefreshTailleBatiment();
        RefreshLoyerTotal();
        RebuildLocataireRows();
        UndoToast.Instance?.ShowInfo("Création du locataire abandonnée.");
    }

    /// Revue 17 (D7a-10 / D8-05, lot F) : le nombre de locataires qui comptent dans le bâtiment (ni archivés, ni partis, ni pas encore
    /// arrivés), pour la carte, la ligne du mode liste et l'en-tête de l'accueil : une seule règle (EnPlace).
    public int NbEnPlace() => EnPlace(listLocataire).Count();

public float GetLoyerTotal()
{
    float total = 0f;
    foreach (var loc in EnPlace(listLocataire))
        total += loc.loyerAnnuel;
    return total;
}

    float _depassementSignale;   // dernier dépassement annoncé, pour ne pas le répéter

    /// Surface encore disponible pour un lot dont l'occupant n'a rien saisi : ce qui
    /// reste du bâtiment une fois retirés les lots réellement saisis, partagé à parts
    /// égales entre ceux qui n'ont rien saisi (`tailleLot <= 0` = « pas encore défini »).
    ///
    /// Le bâtiment est la donnée SOURCE : c'est la surface qu'on saisit, et elle ne
    /// bouge jamais toute seule. Avant, il valait la somme des lots dès deux
    /// locataires — ajouter un locataire de 1500 m² à un bâtiment de 1250 m² en
    /// faisait un bâtiment de 2750 m², alors que c'est le lot du premier, hérité par
    /// défaut faute d'avoir pu être saisi, qui devait se réduire d'autant.
    public float TailleLotDisponible(Locataire pour)
        => LotsBatiment.Definis(batiment) ? LotsBatiment.Surface(batiment, pour)   // demande du 04/11 : celle de son lot
           : TailleLotDisponible(batiment.tailleBatiment, listLocataire, pour);

    /// La règle elle-même, sans l'écran : testable, et unique.
    public static float TailleLotDisponible(float tailleBatiment, IList<Locataire> lots, Locataire pour)
    {
        if (lots == null || lots.Count == 0) return tailleBatiment;
        if (pour != null && pour.tailleLot > 0f) return pour.tailleLot;

        float saisies = 0f;
        int auto = 0;
        foreach (var l in EnPlace(lots))   // revue 16c (D7a-02) : ni archivé, ni parti
        {
            if (l.tailleLot > 0f) saisies += l.tailleLot;
            else auto++;
        }
        float reste = Mathf.Max(0f, tailleBatiment - saisies);   // dépassement : voir TailleLotDepassement
        return auto > 1 ? reste / auto : reste;
    }

    /// Surface réellement occupée par un locataire : la sienne si elle est saisie,
    /// sinon sa part du disponible. Point de passage unique — tout ce qui affiche ou
    /// calcule une surface de lot doit passer par là.
    public float TailleLotEffective(Locataire loc)
        => loc == null ? 0f : LotsBatiment.Definis(batiment) ? LotsBatiment.Surface(batiment, loc)   // demande du 04/11
           : (loc.tailleLot > 0f ? loc.tailleLot : TailleLotDisponible(loc));

    /// De combien les lots saisis dépassent la surface du bâtiment (0 si tout rentre).
    /// Ne bloque rien : la saisie est respectée, l'écran avertit.
    public float TailleLotDepassement()   // avec des lots déclarés, la surface du bâtiment est leur somme (04/11)
        => LotsBatiment.Definis(batiment) ? 0f : TailleLotDepassement(batiment.tailleBatiment, listLocataire);

    public static float TailleLotDepassement(float tailleBatiment, IList<Locataire> lots)
    {
        if (lots == null) return 0f;
        float saisies = EnPlace(lots).Where(l => l.tailleLot > 0f).Sum(l => l.tailleLot);
        return Mathf.Max(0f, saisies - tailleBatiment);
    }

    /// Réaffiche les lots dont la surface découle du bâtiment. Ne touche PAS à
    /// `batiment.tailleBatiment` : elle n'appartient qu'à la saisie du bâtiment.
    /// `avertir` (Revue 17, B-10, lot F ; décision du 16/11) : le dépassement n'est annoncé qu'à l'enregistrement d'une surface (fiche
    /// du bâtiment, d'un locataire, lots), quand il apparaît ou change. Avant : à l'ouverture de l'entreprise, puis à chaque fiche
    /// reconstruite (ouverture et fermeture d'un formulaire de facture), parfois deux fois.
    public void RefreshTailleBatiment(bool avertir = false)
    {
        if (listLocataire == null) return;
        foreach (var loc in listLocataire)
        {
            if (loc == null || (loc.tailleLot > 0f && !LotsBatiment.Definis(batiment))) continue;   // surface saisie (sans lots) : on n'y touche pas
            if (dictionnairelocataire.TryGetValue(loc, out var locPrefab) && locPrefab != null)
                locPrefab.RefreshTailleLot(TailleLotEffective(loc));
        }

        // Avertissement une fois par dépassement : cette méthode est appelée à chaque
        // enregistrement, un toast à chaque fois serait insupportable.
        float trop = TailleLotDepassement();
        if (avertir && trop > 0.01f && Mathf.Abs(trop - _depassementSignale) > 0.01f)
        {
            // Retour du 01/11 : le message nomme les lots saisis, sinon on ne sait pas lequel corriger.
            var saisis = EnPlace(listLocataire).Where(l => l.tailleLot > 0f)
                .Select(l => $"{(string.IsNullOrEmpty(l.Name) ? "(sans nom)" : l.Name)} : {Montants.F(l.tailleLot, "0.##")} m²").ToList();
            ConfirmDialog.Erreur(
                $"Les surfaces saisies des locataires ({string.Join(", ", saisis)}) dépassent celle du bâtiment "
                + $"({Montants.F(batiment.tailleBatiment, "0.##")} m²) de {Montants.F(trop, "0.##")} m². Corrigez la surface du bâtiment ou celle d'un de ces lots.");
        }
        _depassementSignale = trop;
    }

    // ── Bascule vue résumé / fiche complète ──────────────────────────────────
    // La fiche est masquée via CanvasGroup (invisible mais ACTIVE) pour que
    // le MapController continue de charger la carte → vignette du résumé.

    private CanvasGroup _ficheGroup;
    private CanvasGroup FicheGroup
    {
        get
        {
            if (_ficheGroup == null && fichePanel != null)
            {
                _ficheGroup = fichePanel.GetComponent<CanvasGroup>();
                if (_ficheGroup == null)
                    _ficheGroup = fichePanel.AddComponent<CanvasGroup>();
            }
            return _ficheGroup;
        }
    }

    /// 24/11 : le libellé d'un état du parking dans le menu de la fiche complète.
    public static string LibelleParking(ParkingState p) => p switch
    {
        ParkingState.ParkingPrive => "Parking privé",
        ParkingState.ParkingEnCopropiete => "Parking en copropriété",
        _ => "Aucun"
    };

    public void ShowSummary()
    {
        RetirerCreationsAbandonnees();   // Revue 17 (D7a-16, lot D) : au retour au résumé
        if (FicheGroup != null)
        {
            FicheGroup.alpha = 0f;
            FicheGroup.interactable = false;
            FicheGroup.blocksRaycasts = false;
        }
        vueLocatairePanel?.SetActive(false);
        if (summaryView != null)
        {
            summaryView.gameObject.SetActive(true);
            summaryView.Refresh();
        }
    }

    public void ShowFiche()
    {
        if (summaryView != null) summaryView.gameObject.SetActive(false);
        vueLocatairePanel?.SetActive(false);
        if (FicheGroup != null)
        {
            FicheGroup.alpha = 1f;
            FicheGroup.interactable = true;
            FicheGroup.blocksRaycasts = true;
        }
    }

    // Met à jour le bandeau de la fiche (titre = nom du bâtiment, avatar = initiales)
    private void RefreshFicheHeader()
    {
        string nom = (batiment == null || string.IsNullOrWhiteSpace(batiment.Name)) ? "Sans nom" : batiment.Name;
        if (txtTitreFiche != null) txtTitreFiche.text = nom;
        if (avatarInitiales != null) avatarInitiales.text = Initiales(nom);
    }

    private static string Initiales(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "?";
        var p = s.Trim().Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length >= 2) return ("" + char.ToUpper(p[0][0]) + char.ToUpper(p[1][0]));
        string t = s.Trim();
        return t.Substring(0, Math.Min(2, t.Length)).ToUpper();
    }

    // Étape 5 : reconstruite après le changement d'un collègue, la fiche revient où l'on était.

    /// Vue montrée (0 résumé, 1 fiche, 2 locataires) et locataire sélectionné.
    public (int vue, string locataireId) Vue() =>
        (vueLocatairePanel != null && vueLocatairePanel.activeSelf ? 2
         : summaryView != null && summaryView.gameObject.activeSelf ? 0 : 1,
         menulocataire != null && menulocataire.Actif != null ? menulocataire.Actif.getID() : null);

    public void RetablirVue((int vue, string locataireId) v)
    {
        var loc = dictionnairelocataire.Values.FirstOrDefault(p => p != null && p.getID() == v.locataireId);
        if (loc != null) menulocataire.OnSelect(loc);
        if (v.vue == 2) ShowLocataireView(); else if (v.vue == 1) ShowFiche(); else ShowSummary();
    }

    public void ShowLocataireView()
    {
        if (summaryView != null) summaryView.gameObject.SetActive(false);
        if (FicheGroup != null)
        {
            FicheGroup.alpha = 0f;
            FicheGroup.interactable = false;
            FicheGroup.blocksRaycasts = false;
        }
        vueLocatairePanel?.SetActive(true);
    }

    // ── Liste des locataires (lignes compactes triées par urgence) ───────────

    public void RebuildLocataireRows()
    {
        if (locataireRowContainer == null || locataireRowPrefab == null) return;

        foreach (Transform child in locataireRowContainer)
            Destroy(child.gameObject);

        // Locataires archivés : hors de la liste, sauf avec « Anciens locataires ».
        int archives = listLocataire.Count(l => l.archive);
        var tries = listLocataire.Where(l => _voirAnciens || !l.archive)
                                 .OrderBy(TriUrgence).ThenBy(l => l.lotBatiment).ToList();
        foreach (var loc in tries)
        {
            var go = Instantiate(locataireRowPrefab, locataireRowContainer);
            var l = loc;
            go.GetComponent<LocataireRowUI>().Setup(l, TailleLotEffective(l), () =>   // revue 16c, D7a-07
            {
                ShowLocataireView();   // la ligne ouvre la fiche du locataire
                if (dictionnairelocataire.TryGetValue(l, out var prefab))
                {
                    menulocataire.SetTabVisible(prefab, true);   // archivé : onglet montré le temps de la consultation
                    menulocataire.OnSelect(prefab);
                }
            });
        }
        if (archives > 0)
        {
            // Bouton pastille (maquette validée le 07/10) : la case ronde du Toggle débordait
            // sur le bord de la carte. Clair fermé, foncé ouvert (▸ / ▾ absents de la police :
            // texte et « › » à la place).
            var ligne = UIFactory.HBox(locataireRowContainer, 0, false, "AnciensLocataires");
            ligne.padding = new RectOffset(4, 0, 4, 2);
            var b = UIFactory.Button(ligne.transform, _voirAnciens ? $"Masquer les anciens ({archives})" : $"Anciens locataires ({archives}) ›",
                _voirAnciens ? UITheme.Primaire : (Color)new Color32(0xF1, 0xEF, 0xE8, 0xFF),
                _voirAnciens ? Color.white : UITheme.TexteSecondaire, 32, UITheme.Role.Action, false);
            b.image.pixelsPerUnitMultiplier = 2.5f;
            UIFactory.Border(b.gameObject);
            UIFactory.LargeurDuTexte(b);
            b.onClick.AddListener(() => { _voirAnciens = !_voirAnciens; RebuildLocataireRows(); });
        }
        RefreshBatimentTabAlert();   // 29/11 : les lignes viennent d'être refaites, leurs pastilles aussi
    }

    bool _voirAnciens;   // filtre « Anciens locataires » de la liste

    /// Archive (ou réactive) un locataire parti : il sort de la liste, des onglets et des
    /// alertes, et reste consultable par « Anciens locataires » (décision du 01/10).
    public void Archiver(Locataire loc, bool archive)
    {
        if (loc == null) return;
        loc.archive = archive;   // enregistré par l'appelant (ApresDepart) : revue 16c (D7a-15), deux écritures pour une action
        if (dictionnairelocataire.TryGetValue(loc, out var prefab)) menulocataire.SetTabVisible(prefab, !archive);
        RebuildLocataireRows();
        if (archive)
        {
            ShowSummary();
            UndoToast.Instance?.ShowInfo($"« {loc.Name} » est archivé : il reste consultable par « Anciens locataires ».");
        }
    }

    // 0 = retard, 1 = à initialiser, 2 = bientôt, 3 = ok, 4 = parti, 5 = archivé
    private static int TriUrgence(Locataire loc)
    {
        if (loc.archive) return 5;
        if (loc.EstParti) return 4;
        if (!loc.LoyerInitialise) return 1;
        if (!loc.RevisionIndiceSuivie) return 3;   // paliers / sans révision : rien à réviser
        double jours = (loc.MoisDeRevision - DateTime.Now).TotalDays;
        if (jours < 0) return 0;
        if (jours <= 90) return 2;
        return 3;
    }

    public void RefreshLoyerTotal()
    {
        if (loyerTotalContainer == null) return;

        bool multiLocataire = listLocataire.Count > 1;
        loyerTotalContainer.SetActive(multiLocataire);

        if (multiLocataire && txtLoyerTotalAnnuel != null)
        {
            float total = GetLoyerTotal();
            txtLoyerTotalAnnuel.text = $"{Montants.F(total, "N2")} € / an";   // revue visuelle du 16/11 (V-20) : « 31 082,05 », avec le séparateur de milliers
        }
        rentabiliteGlobale?.Refresh();
        if (summaryView != null && summaryView.gameObject.activeSelf)
            summaryView.Refresh();
    }

    // Charge la date d'acquisition : valeur saisie si présente, sinon date d'achat
    // la plus ancienne (défaut pratique), sinon aujourd'hui.
    private void LoadDateAcquisition()
    {
        if (acquisitionDate == null || batiment == null) return;
        if (BatimentSummaryView.AcquisitionSaisie(batiment, out var d)) { acquisitionDate.ApplyDate(d); return; }
        // Revue 17 (D7a-06) : pas de date saisie : les cases restent vides, la date proposée (le plus ancien achat) n'est qu'un
        // affichage. Avant, elle était écrite au premier enregistrement (aujourd'hui, à défaut d'achat).
        DateTime m = DateTime.MaxValue;
        if (batiment.historiquesAchat != null)
            foreach (var a in batiment.historiquesAchat)
                if (FacturationSuivi.TryEcheance(a.dateAchat, out var da) && da < m) m = da;
        acquisitionDate.Vider(m != DateTime.MaxValue ? $"{m:dd / MM / yyyy} (premier achat)" : "—");
    }

    // Point d'alerte de l'onglet bâtiment : révision de loyer en retard (un
    // locataire) OU objectif obligatoire non fait (bâtiment ou locataire).
    public void RefreshBatimentTabAlert()
    {
        if (batiment == null) return;

        // Décision du 29/11 : une seule règle (Notifications), lue sur « À traiter », pour tout le chemin : l'onglet du bâtiment,
        // « Fiche complète » et la section Objectifs pour ce qui concerne le bâtiment lui-même, puis chaque locataire : sa ligne
        // dans le résumé, son onglet, les sections et les boutons de sa fiche. Avant : la révision en retard et les objectifs
        // obligatoires seulement, et rien entre l'onglet et le bouton.
        if (BatimentManager.Instance == null) return;
        var alertes = HomeAlertCollector.Collect(new[] { this });
        BatimentManager.Instance.menuManager?.SetTabAlert(this, Notifications.PourBatiment(alertes, listLocataire));

        NiveauNotif propre = Notifications.Pour(alertes, null);
        if (summaryView != null) Notifications.Montrer(summaryView.btnFicheComplete, propre, 18f, 7f);   // hors du coin : dedans, elle mordait sur « Fiche complète »
        Notifications.Section(objectivesManager, propre);

        foreach (var kv in dictionnairelocataire)
        {
            if (kv.Key == null || kv.Value == null) continue;
            menulocataire?.SetTabAlert(kv.Value, Notifications.PourLocataire(alertes, kv.Key));
            kv.Value.MontrerNotifications(alertes);
        }
        if (locataireRowContainer != null)
            foreach (var ligne in locataireRowContainer.GetComponentsInChildren<LocataireRowUI>(true))
            {
                var loc = listLocataire.Find(l => l != null && l.id == ligne.LocataireId);
                ligne.SetNotification(Notifications.PourLocataire(alertes, loc));
            }
    }

    public override void InitializeBatiment(Batiment newBatiment, bool NeedToModify)
    {
        foreach (var locPrefab in dictionnairelocataire.Values)
        {
            menulocataire.RemoveTabAndBuilding(locPrefab);
            Destroy(locPrefab.gameObject);
        }
        listLocataire.Clear();
        dictionnairelocataire.Clear();
        ParkingDropdown.ClearOptions();

        // ── Listeners — RemoveAllListeners AVANT d'ajouter ───────────────────
        btnPLU.onClick.RemoveAllListeners();
        btnPLU.onClick.AddListener(() =>
            // Revue 17 (D9-19, lot D) : GetAdress relançait un géocodage et une image Google à chaque ouverture du PLU.
            PLUOverlayPanel.Instance.OpenWithBatiment(mapController.Adresse, batiment.cadastral));

        btnRetourMenu.onClick.RemoveAllListeners();
        btnRetourMenu.onClick.AddListener(() =>
            BatimentManager.Instance.menuManager.OpenGeneralMenu());

        if (btnRetourResume != null)
        {
            btnRetourResume.onClick.RemoveAllListeners();
            btnRetourResume.onClick.AddListener(ShowSummary);
        }

        if (btnRetourResumeLocataire != null)
        {
            btnRetourResumeLocataire.onClick.RemoveAllListeners();
            btnRetourResumeLocataire.onClick.AddListener(ShowSummary);
        }
      



        // 24/11 : des libellés, dans l'ordre de l'énumération (la valeur enregistrée est le rang de l'option). Avant : ses noms,
        // « ParkingPrive », « ParkingEnCopropiete ».
        var options = ((ParkingState[])System.Enum.GetValues(typeof(ParkingState)))
            .Select(p => new TMP_Dropdown.OptionData(LibelleParking(p)))
            .ToList();

        ParkingDropdown.AddOptions(options);
        save.onClick.RemoveAllListeners();
        objectivesManager.AddNeObjectif.RemoveAllListeners();
        modifyBatiment.onClick.RemoveAllListeners();
        Delete.onClick.RemoveAllListeners();
        objectivesManager.AddNeObjectif.AddListener(() => updateListObjectif());
        save.onClick.AddListener(() => SaveBatiment());
        modifyBatiment.onClick.AddListener(() => EcritureCloud.ModifierSiLibre(this, "batiment", Modify));   // verrou d'abord (étape 4a)
       

        if (!NeedToModify)
        {
       
            string json = JsonUtility.ToJson(newBatiment);
            batiment = JsonUtility.FromJson<Batiment>(json);
            if (batiment.historiquesAchat == null)
                batiment.historiquesAchat = new List<AchatFinancement>();
            if (batiment.travaux == null)
                batiment.travaux = new List<TravauxFinancement>();
            if (batiment.charges == null)
                batiment.charges = new List<ChargeBatiment>();
            rentabiliteGlobale?.Init(this);
            mapController.SetAdress(batiment.adressBatiment);
            tailleBatimentText.ApplySave(LotsBatiment.SurfaceTotale(batiment).ToString());   // avec des lots : leur somme (04/11)
            CreerBoutonLots();
            tailleTerrainText.ApplySave(batiment.tailleTerrain.ToString());
            ParkingDropdown.value = (int)batiment.parkingEtat;
            ParkingDropdown.interactable = false;
            
            nameOfTheBuiding.ApplySave(batiment.Name.ToString());
            RefreshFicheHeader();
            cadastralTxt?.ApplySave(batiment.cadastral ?? "");
            LoadDateAcquisition();
            objectivesManager.LoadObjectives(batiment.objectifs);
            save.gameObject.SetActive(false);
            modifyBatiment.gameObject.SetActive(true);
            Delete.gameObject.SetActive(true);
            
            for(int i =0; i<batiment.locataireDuBatiment.Count; i++)
            {
                listLocataire.Add(batiment.locataireDuBatiment[i]);
              var locatPrefab= SpawnPrefabLocataireInPanel(batiment.locataireDuBatiment[i], locataireContent.transform, false);
                dictionnairelocataire.Add(batiment.locataireDuBatiment[i], locatPrefab);
                menulocataire.CreateTab(locatPrefab);
                if (batiment.locataireDuBatiment[i].archive) menulocataire.SetTabVisible(locatPrefab, false);

            }
            if (listLocataire.Count > 0)
                menulocataire.OnSelect((dictionnairelocataire.FirstOrDefault(kv => !kv.Key.archive).Value)
                                       ?? dictionnairelocataire.First().Value);
            RefreshTailleBatiment();
            RefreshLoyerTotal();
            RebuildLocataireRows();

            // Bâtiment existant → on arrive sur la vue résumé
            summaryView?.Init(this);
            ShowSummary();
        }
        else
        {

            string json = JsonUtility.ToJson(newBatiment);
            batiment = JsonUtility.FromJson<Batiment>(json);

            if (batiment.historiquesAchat == null)
                batiment.historiquesAchat = new List<AchatFinancement>();
            if (batiment.travaux == null)
                batiment.travaux = new List<TravauxFinancement>();
            if (batiment.charges == null)
                batiment.charges = new List<ChargeBatiment>();
            rentabiliteGlobale?.Init(this);

            // Nouveau bâtiment → direct sur la fiche en mode édition
            summaryView?.Init(this);
            ShowFiche();
            Modify();
        }

        Delete.onClick.AddListener(() =>
        {
            if (DepartLocataire.RefusSuppression(batiment) is string refus) { ConfirmDialog.Erreur(refus); return; }   // Revue 17 (D7a-09)
            ConfirmDialog.Instance.Show(
                "Supprimer le bâtiment",
                $"Supprimer « {batiment.Name} » et tous ses locataires ?",
                () =>
                {
                    // Clone AVANT suppression pour pouvoir restaurer
                    string backup = JsonUtility.ToJson(batiment);
                    string nom = batiment.Name;
                    // Racine au moment de la suppression. SaveFolder est recalculé à
                    // l'écriture : si l'utilisatrice change d'entreprise avant de cliquer
                    // « Annuler », la restauration écrirait le bâtiment de l'entreprise A
                    // dans le dossier de l'entreprise B.
                    string racineOrigine = SaveLocationService.GetSaveRoot();
                    // Retour du 01/11 : « Annuler » n'est proposé qu'une fois la suppression faite (sur le cloud, après
                    // l'accord du serveur) ; un refus laisse le bâtiment en place, sans message « supprimé ».
                    BatimentManager.Instance.DeleteBatiment(batiment.id, () =>
                        UndoToast.Instance.Show($"« {nom} » supprimé",
                            () =>
                            {
                                if (!string.Equals(SaveLocationService.GetSaveRoot(), racineOrigine,
                                                   System.StringComparison.OrdinalIgnoreCase))
                                {
                                    ConfirmDialog.Erreur(
                                        "Restauration impossible : l'entreprise active a changé depuis la suppression.");
                                    return;
                                }
                                BatimentManager.Instance.RestoreBatiment(backup);
                            }));
                });
        });

        TransfertEntrepriseUI.AjouterBouton(Delete, () => TransfertEntrepriseUI.OuvrirBatiment(this));
        Styler(transform);   // Revue 17 (D9-02, lot E) : couleurs et icônes posées une fois, fiches cachées comprises
    }

    /// Revue 17 (D9-02, lot E) : les scanners du Canvas ne visitent plus que l'écran affiché ; une fiche construite est donc
    /// colorée ici, une fois, pour ne pas « sauter » de couleur à son premier affichage.
    static void Styler(Transform t)
    {
        AppSectionColors.Styler(t);
        AppIconResizer.Styler(t);
    }



    private void updateListObjectif()
    {
        batiment.objectifs = objectivesManager.GetAllTheObjectif();
        BatimentManager.Instance.SaveBatiment(batiment);
        RefreshBatimentTabAlert();
    }


    public LocatairePrefab SpawnPrefabLocataireInPanel(Locataire data, Transform parent, bool needToModify)
    {
        var go = Instantiate(locatairePrefab, parent);
        var prefab = go.GetComponent<LocatairePrefab>();
        prefab.batimentPrefabOrigin = this;
        // Câbler automatiquement le ScrollAutoResize
        prefab.locataireScrollContent =locataireContent.GetComponent<ScrollAutoResize>();
        prefab.InitializeLocataire(data, needToModify);
        return prefab;
    }


    public LocatairePrefab Addlocataire(bool needToModify)
    {

        var data = new Locataire();

        // Horodate la fiche et y duplique les réglages de facture du locataire créé
        // juste avant (tous bâtiments confondus). À faire AVANT de construire la fiche :
        // le panneau lit ces valeurs à son ouverture.
        HeritageFacture.Appliquer(data, HeritageFacture.TousLesLocataires());
        // Demande du 04/11 : il prend le premier lot libre du bâtiment (à changer sur sa fiche). Le remplaçant d'un locataire
        // qui part reprend ensuite le lot de celui-ci (DepartLocataire.PreparerRemplacant).
        data.lotBatiment = LotsBatiment.Libres(batiment).FirstOrDefault()?.numero ?? 0;

        var prefab = SpawnPrefabLocataireInPanel(data, menulocataire.ContentPrefab.transform, needToModify);
        Styler(prefab.transform);   // Revue 17 (D9-02, lot E)
        listLocataire.Add(data);
        dictionnairelocataire.Add(data, prefab);
        // Revue 16c (D7a-08) : pas encore dans le bâtiment : « Sauvegarder » l'y inscrit (Inscrire). Avant, n'importe quel
        // autre enregistrement du bâtiment (photo, objectif, bail joint) persistait un « Nouveau » vide, ici et sur le cloud.

        RefreshTailleBatiment();
        RefreshLoyerTotal(); // ← ajouter
        RebuildLocataireRows();
        return prefab;


    }

    // ── Lots du bâtiment (demande du 04/11) ──────────────────────────────────

    Button _btnLots;

    /// Le bouton « Lots » à côté de la surface du bâtiment, aux couleurs du bouton du PLU : il ouvre la fenêtre des lots.
    void CreerBoutonLots()
    {
        if (_btnLots == null && tailleBatimentText != null)
        {
            var rangee = tailleBatimentText.transform.parent;
            var hlg = rangee.GetComponent<HorizontalLayoutGroup>();
            if (hlg != null) hlg.childForceExpandWidth = false;   // les deux champs gardent flexW 1 ; le bouton, sa largeur
            var boite = UIFactory.VBox(rangee, 0, 0, 0, 22, 0, "LotsBox");   // aligné sur la case des champs (56 px)
            UIFactory.LE(boite.gameObject, minH: 56, prefW: 120, flexW: 0);
            boite.transform.SetSiblingIndex(tailleBatimentText.transform.GetSiblingIndex() + 1);
            var img = btnPLU != null ? btnPLU.GetComponent<Image>() : null;
            var txt = btnPLU != null ? btnPLU.GetComponentInChildren<TMP_Text>(true) : null;
            _btnLots = UIFactory.Button(boite.transform, "Lots", img != null ? img.color : UITheme.PrimaireClair,
                                        txt != null ? txt.color : UITheme.Primaire, 34, txt != null ? txt.fontSize : UITheme.Role.Action, false);
            _btnLots.onClick.AddListener(() => LotsPanel.Ouvrir(this));
        }
        MajBoutonLots();
    }

    void MajBoutonLots()
    {
        var t = _btnLots != null ? _btnLots.GetComponentInChildren<TMP_Text>(true) : null;
        if (t != null) t.text = LotsBatiment.Definis(batiment) ? $"Lots ({batiment.lots.Count})" : "Lots";
    }

    /// Après l'enregistrement des lots (LotsPanel) : la surface du bâtiment (leur somme), celles des locataires, le bouton,
    /// puis le bâtiment est enregistré.
    public void ApresLots()
    {
        tailleBatimentText.ApplySave(LotsBatiment.SurfaceTotale(batiment).ToString());
        RefreshTailleBatiment(avertir: true);
        MajBoutonLots();
        RebuildLocataireRows();
        BatimentManager.Instance.SaveBatiment(batiment);
        summaryView?.Refresh();
    }

    /// Demande du 04/11 : un locataire occupe un lot du bâtiment ; sans lot libre, refus au centre, avec le choix (retour BM3) :
    /// « Retour » (rien ne s'ouvre) ou « Ajouter un lot » (la fenêtre des lots ; enregistrée avec un lot libre, `ajouter` suit :
    /// la fiche du nouveau locataire s'ouvre).
    /// Le remplaçant d'un locataire qui part (DepartLocataireUI) reprend son lot : il ne passe pas par là.
    public bool RefuserAjoutSansLotLibre(Action ajouter = null)
    {
        if (BatimentManager.RefuserAjout()) return true;   // Revue 17 (D7a-18, lot D) : hors ligne ou lecture seule, avant toute saisie
        string refus = LotsBatiment.RefusSansLotLibre(batiment);
        if (refus == null) return false;
        if (ConfirmDialog.Instance != null)
            ConfirmDialog.Instance.Show("Aucun lot libre", refus, () => LotsPanel.Ouvrir(this, ajouter), "Ajouter un lot", "Retour");
        else ConfirmDialog.Erreur(refus);
        return true;
    }

    /// Faux si rien n'a été fait (hors ligne, lecture seule : refus au centre, retour du 01/11).
    public bool DeleteLocataire(string id)
    {
        if (SessionCloud.Active && HorsLigne.Actif) { ConfirmDialog.Erreur(HorsLigne.Refus); return false; }
        if (SessionCloud.Active && AbonnementCloud.LectureSeule) { ConfirmDialog.Erreur(AbonnementCloud.Refus); return false; }
        var locataire = listLocataire.Find(b => b.id == id);
        listLocataire.RemoveAll(b => b.id == id);
        var tab = dictionnairelocataire[locataire];
        dictionnairelocataire.Remove(locataire);
        if (tab != null)
        {
            menulocataire.RemoveTabAndBuilding(tab);
            Destroy(tab.gameObject);
        }
      
        // Revue 16c (D7a-09) : son dossier (bail, factures, objectifs) part en corbeille, comme celui d'un bâtiment, et
        // revient avec « Annuler » ; sur le cloud, seulement après l'accord du serveur (comme D2-03). Sans ça, un dossier
        // orphelin interdisait ensuite tout renommage ou cession vers ce nom.
        string nomBat = getName(), nomLoc = locataire.Name, idLoc = locataire.id;
        if (SessionCloud.Active)
            EcritureCloud.ApresSuppressionLocataire(idLoc, () => BatimentManager.MettreDossierLocataireEnCorbeille(idLoc, nomBat, nomLoc));
        else BatimentManager.MettreDossierLocataireEnCorbeille(idLoc, nomBat, nomLoc);
        batiment.locataireDuBatiment.Remove(locataire);
        RefreshTailleBatiment();
        RefreshLoyerTotal(); // ← ajouter
        RebuildLocataireRows();
        BatimentManager.Instance.SaveBatiment(batiment);
        // Retour au résumé du bâtiment (demande du 30/09) : la vue locataires restait
        // vide quand on supprimait le dernier.
        ShowSummary();
        return true;
    }

    public void RestoreLocataire(string json)
    {
        var data = JsonUtility.FromJson<Locataire>(json);
        if (data == null) return;
        // Revue 17 (D8-09, lot D) : suppression refusée par le serveur puis fiche relue, le locataire est revenu : le restaurer
        // ferait un doublon du même identifiant (deux fiches à l'écran, enregistrement refusé).
        if (batiment.locataireDuBatiment.Exists(l => l != null && l.id == data.id))
        {
            UndoToast.Instance?.ShowInfo($"« {data.Name} » est toujours dans le bâtiment : rien à restaurer.");
            return;
        }

        var prefab = SpawnPrefabLocataireInPanel(data, menulocataire.ContentPrefab.transform, false);
        Styler(prefab.transform);   // Revue 17 (D9-02, lot E)
        listLocataire.Add(data);
        dictionnairelocataire.Add(data, prefab);
        BatimentManager.RestaurerDossierLocataire(data.id, getName(), data.Name);   // revue 16c, D7a-09
        batiment.locataireDuBatiment.Add(data);
        menulocataire.CreateTab(prefab);
        menulocataire.OnSelect(prefab);

        RefreshTailleBatiment();
        RefreshLoyerTotal();
        RebuildLocataireRows();
        BatimentManager.Instance.SaveBatiment(batiment);
        // « Annuler » ramène sur la fiche du locataire restauré (la suppression avait
        // basculé sur le résumé).
        ShowLocataireView();
    }


    public void SaveAfterModifyToDoListLocataire(bool silencieux = false)
    {
        RefreshTailleBatiment();
        RefreshLoyerTotal();
        RebuildLocataireRows();
        BatimentManager.Instance.SaveBatiment(batiment, silencieux);   // revue 16c, D2-04 : silencieux = écriture de fond
        RefreshBatimentTabAlert();
        // Le suivi de facturation dépend du loyer, du dépôt et de la périodicité :
        // il doit suivre CHAQUE enregistrement, pas seulement ceux qui viennent d'un
        // panneau de facture. Sinon régler le loyer ou le dépôt d'une fiche nouvelle
        // laissait un tableau vide jusqu'au redémarrage de l'application.
        LocataireSuiviInline.RefreshTous();
    }

    /// Ouvre la galerie photos de ce bâtiment (overlay de scène).
    public void OpenPhotos()
    {
        PhotoGalleryController.Instance?.Ouvrir(this);
    }

    public override void Modify()
    {
        if (RefuserSiLocataireEnSaisie()) return;   // revue 16c, D7a-03
        nameOfTheBuiding.Modify();
        // Toujours éditable : la surface du bâtiment est SA donnée, pas une somme.
        // Elle était verrouillée dès deux locataires, ce qui interdisait de la corriger
        // alors même que l'app venait de la remplacer par la somme des lots.
        if (!LotsBatiment.Definis(batiment)) tailleBatimentText.Modify();   // 04/11 : avec des lots, la surface est leur somme
        tailleTerrainText.Modify();
        cadastralTxt?.Modify();
        acquisitionDate?.ModifyDate();
        mapController.ModifyAdress();
        ParkingDropdown.interactable = true;
        save.gameObject.SetActive(true);
        modifyBatiment.gameObject.SetActive(false);
        Delete.gameObject.SetActive(true);
        _sectionStateSnapshot = new bool[sections.Length];
        for (int i = 0; i < sections.Length; i++)
            _sectionStateSnapshot[i] = sections[i].IsOpen;
        foreach (var s in sections) s.Open();
    }


    public override void SaveBatiment()
    {
        if (RefuserSiLocataireEnSaisie()) return;   // revue 16c, D7a-03

        // Revue 17 (D7a-06) : la date d'acquisition lue telle qu'affichée et contrôlée, comme celles du bail : vide, pas de date ;
        // incomplète ou invalide, refus, rien n'est enregistré. Avant : « 01/01/0001 » jamais touchée, l'ancienne sinon.
        DateTime? acquisition = null;
        if (acquisitionDate != null)
        {
            if (acquisitionDate.LireDate(out var acq)) acquisition = acq;
            else if (!acquisitionDate.Vide())
            { ConfirmDialog.Erreur("Date d'acquisition : saisissez une date complète (JJ/MM/AAAA), ou laissez-la vide."); return; }
        }

        // Revue 17 (D7a-14, lot D) : une surface illisible (« 1 250 m2 ») est refusée avant toute écriture et avant le renommage du
        // dossier ; la fiche reste en saisie. Avant, elle était enregistrée 0 sans un mot (les lots non saisis passaient à 0 m²).
        string refusNombre = (LotsBatiment.Definis(batiment) ? null : RefusNombre(tailleBatimentText.GetValue(), "surface du bâtiment"))
                             ?? RefusNombre(tailleTerrainText.GetValue(), "surface du terrain");
        if (refusNombre != null) { ConfirmDialog.Erreur(refusNombre); return; }

        // ── Nom : unicité imposée + dossier déplacé si le nom change ──────────────
        // Les dossiers sont nommés par le NOM : deux homonymes partageraient factures
        // et photos, et un renommage sans déplacement laisserait tout orphelin sous
        // l'ancien nom. Les deux cas sont donc bloqués AVANT d'écrire quoi que ce soit.
        string ancienNom = batiment.Name;
        string nouveauNom = nameOfTheBuiding.GetNewSave();

        if (!DossiersDonnees.MemeDossier(ancienNom, nouveauNom))
        {
            var mgr = BatimentManager.Instance;
            if (mgr != null)
                foreach (var autre in mgr.Batiments)
                {
                    if (autre == null || autre.id == batiment.id) continue;
                    if (!DossiersDonnees.MemeDossier(autre.Name, nouveauNom)) continue;

                    ConfirmDialog.Erreur(
                        $"Un bâtiment nommé « {autre.Name} » existe déjà. Choisissez un autre nom : " +
                        "les dossiers de factures et de photos portent le nom du bâtiment.");
                    nameOfTheBuiding.ApplySave(ancienNom);
                    return;
                }

            if (!DossiersDonnees.RenommerBatiment(ancienNom, nouveauNom, out string errRenom))
            {
                ConfirmDialog.Erreur(
                    $"Renommage impossible ({errRenom}). Fermez les fichiers ouverts de ce bâtiment et réessayez.");
                nameOfTheBuiding.ApplySave(ancienNom);
                return;
            }

            // Le dossier a bougé : les chemins de photos doivent suivre.
            string cover = batiment.coverPhoto;
            DossiersDonnees.ReporterPhotos(batiment.photos, ref cover, nouveauNom);
            batiment.coverPhoto = cover;
        }

        batiment.Name = nouveauNom;
        // La surface saisie fait foi ; les lots non définis se replient dessus.
        if (LotsBatiment.Definis(batiment)) tailleBatimentText.ApplySave(LotsBatiment.SurfaceTotale(batiment).ToString());   // 04/11
        else SaveCorrectlyFloat(ref batiment.tailleBatiment, tailleBatimentText.GetNewSave());
        RefreshTailleBatiment(avertir: true);
        SaveCorrectlyFloat(ref batiment.tailleTerrain, tailleTerrainText.GetNewSave());
        Debug.Log(batiment.tailleBatiment);
        batiment.adressBatiment = mapController.GetAdress();
        if (cadastralTxt != null) batiment.cadastral = cadastralTxt.GetNewSave();
        if (acquisitionDate != null)
        {
            batiment.dateAcquisitionISO = acquisition.HasValue ? acquisition.Value.ToString("yyyy-MM-dd") : "";
            LoadDateAcquisition();   // la date enregistrée, ou les cases vides et le premier achat
        }
        batiment.parkingEtat = (ParkingState)ParkingDropdown.value;
        ParkingDropdown.interactable = false;
        BatimentManager.Instance.menuManager.UpdateTabLabel(this, batiment.Name);
        BatimentManager.Instance.SaveBatiment(batiment);
        save.gameObject.SetActive(false);
        modifyBatiment.gameObject.SetActive(true);
        Delete.gameObject.SetActive(true);
        rentabiliteGlobale?.Refresh();
        if (_sectionStateSnapshot != null)
            for (int i = 0; i < sections.Length; i++)
                sections[i].SetOpen(_sectionStateSnapshot[i]);
        ApresEnregistrement();
        ShowFiche();   // après sauvegarde : rester sur la fiche complète (pas de retour au résumé)
        RefreshBatimentTabAlert();
    }

    /// Revue 17 (D9-N4 / D7a-N8, lot E ; décision du 16/11) : après « Sauvegarder », seul ce que la fiche du bâtiment a pu
    /// changer est réaffiché (nom, surfaces, cadastre, lots, en-tête, liste, résumé, sous-titre des fiches locataires). Avant :
    /// InitializeBatiment détruisait et recréait toutes les fiches locataires (737 ms pour 3 locataires, mesuré le 16/11), et le
    /// premier locataire était resélectionné. Désormais le locataire regardé, ses sections et son défilement restent tels quels.
    void ApresEnregistrement()
    {
        nameOfTheBuiding.ApplySave(batiment.Name);
        tailleBatimentText.ApplySave(LotsBatiment.SurfaceTotale(batiment).ToString());
        tailleTerrainText.ApplySave(batiment.tailleTerrain.ToString());
        cadastralTxt?.ApplySave(batiment.cadastral ?? "");
        ParkingDropdown.value = (int)batiment.parkingEtat;
        MajBoutonLots();
        RefreshFicheHeader();
        foreach (var kv in dictionnairelocataire)
            if (kv.Value != null) kv.Value.RefreshHeader(kv.Key);   // « bâtiment · lot » : le nom a pu changer
        RefreshTailleBatiment();
        RefreshLoyerTotal();
        RebuildLocataireRows();
        summaryView?.Refresh();
    }
   public override string getName()
    {
        return batiment.Name;
    }
    public override  string getID()
    {
        return batiment.id;
    }

    public Batiment getBatiment()
    {
        return batiment;
    }

   


}
