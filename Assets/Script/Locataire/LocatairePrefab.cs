using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LocatairePrefab : PrefabBatLoc
{
    public ScrollAutoResize locataireScrollContent;
    public InputAndText nameOfLocataire;
    public InputAndText siret;
    public InputAndText codeComptableTxt;
    public InputAndText emailLocataireTxt;
    public InputAndText telephoneLocataireTxt;
    public InputAndText mapController;
    public InputAndText lotBatimentTxt;
    public InputAndText tailleLotTxt;
    public TMP_Dropdown typedeBailDropDown;

    public DateInputController dateDebutBail;
    public DateInputController dateFinBail;
    public InputAndText depotDeGarantieTxt;
    public InputAndText tauxDeRentabilité;

    [Header("Loyer")]
    public LoyerSummaryUI loyerSummary;

    // Ligne du tableau de suivi de facturation. Elle est portée ici parce que les deux
    // vues du suivi sont créées par code (AddComponent / new GameObject) et ne peuvent
    // donc pas recevoir de référence par l'inspecteur ; la fiche, elle, est un prefab.
    [Header("Facturation")]
    public GameObject suiviRowPrefab;

    [Header("Bail")]
    public BailFileUI bailFile;
    public GameObject badgeBail;     // pastille "Renouvellement à prévoir" / "Bail expiré"
    public TMP_Text badgeBailTxt;
    public Image badgeBailBg;

    [Header("En-tête fiche")]
    public Image headerAvatarBg;
    public TMP_Text headerInitiales;
    public TMP_Text headerNom;
    public TMP_Text headerSousTitre;
    public Button headerBtnResume;   // bouton "← Résumé" dans la bande titre

    public ObjectivesManager objectivesManager;
    public string id;
    public BatimentPrefab batimentPrefabOrigin;

    public Button pappersBtn;
    public InputAndText Commentaire;
    private LocataireFacturationFields facturationFields;
    private LocataireBailFields bailFields;

    // Parcours de création : Général → Bail → Loyer → Dépôt (voir ParcoursLocataire).
    // `_enCreation` : fiche créée dans cette session, les écrans s'enchaînent seuls.
    private ParcoursLocataireUI _parcours;
    private ParcoursDepartUI _departUI;   // bouton « Départ du locataire » + bandeau du départ
    private bool _enCreation, _enModification, _loyerInitialiseAvant;
    // Le locataire affiché. À la création, la fiche est construite AVANT que le
    // bâtiment ne l'ajoute à sa liste (BatimentPrefab.Addlocataire) : GetLocataire()
    // renvoie alors null, et le bandeau du parcours restait caché.
    private Locataire _locAffiche;

    [Header("Sections repliables")]
    public CollapsibleSection[] sections;
    private bool[] _sectionStateSnapshot;


    // ─────────────────────────────────────────────────────────────────────────


    /// Le locataire de cette fiche, ou null si elle n'est rattachée à aucun bâtiment.
    ///
    /// Le cas existe pour de bon : `Resources.FindObjectsOfTypeAll` ramène aussi le
    /// PREFAB d'asset, jamais instancié, dont `batimentPrefabOrigin` est nul. Exploser
    /// ici faisait tomber l'appelant — vu sur la mise à jour des résumés d'entreprise.
    public Locataire GetLocataire()
        => batimentPrefabOrigin != null && batimentPrefabOrigin.listLocataire != null
            ? batimentPrefabOrigin.listLocataire.Find(b => b.id == id)
            : null;

    /// Appelé par le RevisionPanel après initialisation ou révision


    public void RefreshRevisionAlert(Locataire loc)
    {
        // Décision du 29/11 : le point de l'onglet du locataire, comme tout le reste du chemin, vient de la règle unique
        // (Notifications), posée par le bâtiment (RefreshBatimentTabAlert → MontrerNotifications ci-dessous).
        batimentPrefabOrigin.RefreshBatimentTabAlert();
        RefreshBailAlert(loc);
    }

    /// Décision du 29/11 : les sections de cette fiche où une action attend (pastille sur l'icône, contour coloré) et le bouton à
    /// cliquer (« Réviser » du loyer, « Réviser » du dépôt, boutons de facturation), d'après « À traiter » (Notifications).
    public void MontrerNotifications(List<HomeAlert> alertes)
    {
        var loc = GetLocataire();
        if (loc == null) return;
        NiveauNotif loyer = Notifications.Pour(alertes, loc, Notifications.Zone.Loyer),
                    depot = Notifications.Pour(alertes, loc, Notifications.Zone.Depot),
                    suivi = Notifications.Pour(alertes, loc, Notifications.Zone.Suivi);
        // Décision du 29/11 (soir) : fiche à finir : l'étape qui attend (loyer ou dépôt) allume sa section et son « Initialiser ».
        var etape = ParcoursLocataire.Prochaine(loc);
        var aFinir = Notifications.Parcours(loc);
        bool loyerAInitialiser = etape == ParcoursLocataire.Etape.Loyer && aFinir != NiveauNotif.Aucun;
        if (loyerAInitialiser && aFinir > loyer) loyer = aFinir;
        // Vu en Play le 29/11 : un dépôt à INITIALISER n'allume pas le suivi (il est vide tant que la fiche n'est pas finie) ;
        // seule une révision du dépôt, qui se facture depuis le suivi, l'allume.
        NiveauNotif depotAFacturer = depot;
        if (etape == ParcoursLocataire.Etape.Depot && aFinir > depot) depot = aFinir;
        if (loyerSummary != null)
        {
            Notifications.Section(loyerSummary, loyer);
            Notifications.Montrer(loyerSummary.btnOuvrirRevision, loyerAInitialiser ? NiveauNotif.Aucun : loyer, 16f, 6f);   // au coin : dans le bouton, elle mordait sur le mot
            Notifications.Montrer(loyerSummary.transform.Find("titre/BtnModalites"), loyerAInitialiser ? aFinir : NiveauNotif.Aucun, 16f, 6f);
        }
        // Étapes « Général » et « Bail » d'une fiche à finir : elles se font par « Modifier », en tête de fiche.
        bool parModifier = aFinir != NiveauNotif.Aucun && (etape == ParcoursLocataire.Etape.General || etape == ParcoursLocataire.Etape.Bail);
        Notifications.Montrer(modifyBatiment, parModifier ? aFinir : NiveauNotif.Aucun, 16f, 6f);
        if (siret != null) Notifications.Section(siret, etape == ParcoursLocataire.Etape.General ? aFinir : NiveauNotif.Aucun);
        var bail = Notifications.Pour(alertes, loc, Notifications.Zone.Bail);
        if (etape == ParcoursLocataire.Etape.Bail && aFinir > bail) bail = aFinir;
        if (badgeBail != null) Notifications.Section(badgeBail.transform, bail);
        Notifications.Section(objectivesManager, Notifications.Pour(alertes, loc, Notifications.Zone.Objectifs));
        // La révision du dépôt se fait dans sa section (« Réviser ») et se facture depuis le suivi : les deux sont montrées.
        facturationFields?.MontrerNotifications(depot, depotAFacturer > suivi ? depotAFacturer : suivi);
        // Décisions du 29/11 (soir) : les deux bandeaux de la fiche, sur leur « Continuer » : la fiche à finir, et le départ.
        GetComponent<ParcoursLocataireUI>()?.MontrerNotification(Notifications.Parcours(loc));
        GetComponent<ParcoursDepartUI>()?.MontrerNotification(Notifications.Pour(alertes, loc, Notifications.Zone.Depart));
    }

    /// Badge de la section Bail : visible quand le bail se termine dans moins de
    /// 9 mois (ambre) ou est déjà expiré (terracotta) ; sinon, quand le preneur peut
    /// donner congé pour une échéance triennale proche (ambre). Toujours avec les
    /// dates qui comptent (voir Locataire.TexteFinDeBail).
    public void RefreshBailAlert(Locataire loc)
    {
        if (badgeBail == null) return;
        bool proche = Locataire.RenouvellementProche(loc, out int jours);
        DateTime sortie = default, limite = default;
        bool resiliation = !proche && Locataire.ResiliationProche(loc, out sortie, out limite);
        badgeBail.SetActive(proche || resiliation);
        if (resiliation)
        {
            ColorUtility.TryParseHtmlString("#B26A0C", out var ambre);
            if (badgeBailTxt != null)
            {
                // La date limite d'abord : c'est elle qui compte (après, le preneur ne peut plus partir).
                badgeBailTxt.text = $"Résiliation possible — congé jusqu'au {limite:dd/MM/yyyy} (sortie le {sortie:dd/MM/yyyy})";
                badgeBailTxt.color = Color.white;
            }
            if (badgeBailBg != null) badgeBailBg.color = ambre;
            return;
        }
        if (!proche) return;

        bool expire = jours < 0;
        // Pastille pleine couleur + texte blanc pour bien la faire ressortir :
        // rouge si le bail est expiré (urgent), ambre soutenu si renouvellement à prévoir.
        Color bgc;
        ColorUtility.TryParseHtmlString(expire ? "#A32D2D" : "#B26A0C", out bgc);
        if (badgeBailTxt != null)
        {
            badgeBailTxt.text = Locataire.TexteFinDeBail(loc, DateTime.Today);
            badgeBailTxt.color = Color.white;
        }
        if (badgeBailBg != null)
            badgeBailBg.color = bgc;
    }

    public void OnEnable()
    {
        // (Re)configure le défilement quand la fiche devient visible : au premier
        // affichage le layout n'est pas encore stabilisé, la plage scrollable
        // n'était donc pas recalculée (il fallait Modifier+Save pour un re-init).
        EnsureScrollable();
        locataireScrollContent?.SetDirty();
    }

    /// La surface du lot à enregistrer. Une surface non saisie (0) s'affiche avec la valeur proposée, le disponible
    /// du bâtiment : rendue telle quelle, elle reste non définie et continue de suivre le bâtiment. Une surface déjà
    /// saisie n'est pas une proposition : TailleLotDisponible la rend telle quelle, et l'enregistrement la remettait
    /// à 0 depuis le 22/09 (constaté le 01/11 : 800 m² effacés en réenregistrant la fiche).
    public static float SurfaceAEnregistrer(float avant, float saisie, float proposee)
        => avant <= 0f && Mathf.Abs(saisie - proposee) < 0.01f ? 0f : saisie;

    /// Revue 17 (D7a-15, lot D, décision du 11/11) : le refus au centre pour un SIRET ou un IBAN faux, seulement quand le champ vient
    /// d'être modifié (différent de la valeur enregistrée) et n'est pas vide : une fiche ancienne au SIRET faux, non touché,
    /// s'enregistre toujours. Une faute dans le SIREN faisait suivre une autre société (Pappers, BODACC, facture électronique).
    public static string RefusSiretIban(string siretAvant, string siretSaisi, string ibanAvant, string ibanSaisi)
    {
        if (Modifie(siretAvant, siretSaisi) && RegleAbonnement.VerifierSiret(siretSaisi) != null)
            return "Ce SIRET n'est pas valide (clé de contrôle). Corrigez-le ou videz le champ.";
        if (Modifie(ibanAvant, ibanSaisi) && !RegleRib.IbanValide(ibanSaisi))
            return "Cet IBAN n'est pas valide (clé de contrôle). Corrigez-le ou videz le champ.";
        return null;
    }

    static bool Modifie(string avant, string saisi) => !string.IsNullOrWhiteSpace(saisi) && saisi.Trim() != (avant ?? "").Trim();

    // ── Demande du 04/11 : le lot se choisit parmi ceux du bâtiment ──────────

    UIDropdown _choixLot;

    /// À la place du numéro de lot : la liste des lots libres du bâtiment (plus le sien) ; la surface suit le lot choisi.
    void OuvrirChoixLot()
    {
        FermerChoixLot();
        var t = lotBatimentTxt.textSaved.transform;
        _choixLot = UIDropdown.Create(t.parent, new List<string>(), new List<string>(), 0, _ => MajSurfaceDuLot(), 36);
        _choixLot.transform.SetSiblingIndex(t.GetSiblingIndex() + 1);
        lotBatimentTxt.textSaved.gameObject.SetActive(false);
        lotBatimentTxt.inputModify.gameObject.SetActive(false);
        MajChoixLot(GetLocataire() ?? _locAffiche);
    }

    void MajChoixLot(Locataire loc)
    {
        if (_choixLot == null) return;
        var bat = batimentPrefabOrigin.getBatiment();
        var labels = new List<string>(); var ids = new List<string>();
        foreach (var lot in LotsBatiment.Libres(bat, loc)) { labels.Add(LotsBatiment.Libelle(bat, lot)); ids.Add(lot.numero.ToString()); }
        int n = loc?.lotBatiment ?? 0;
        if (n > 0 && !ids.Contains(n.ToString()))   // son numéro, pris par un autre ou pas déclaré : gardé tant qu'on n'en change pas
        {
            var lot = LotsBatiment.Lot(bat, loc);
            labels.Add(lot != null ? LotsBatiment.Libelle(bat, lot) : $"Lot {n} · pas dans les lots du bâtiment");
            ids.Add(n.ToString());
        }
        labels.Add("Aucun lot"); ids.Add("0");
        _choixLot.SetOptions(labels, ids, n.ToString());
        MajSurfaceDuLot();
    }

    int LotChoisi() => int.TryParse(_choixLot?.SelectedId, out var n) ? n : 0;

    void MajSurfaceDuLot()
    {
        var lot = batimentPrefabOrigin.getBatiment().lots?.Find(x => x != null && x.numero == LotChoisi());
        tailleLotTxt.ApplySave((lot?.surface ?? 0f).ToString());
    }

    /// Le lot choisi, s'il a changé, doit exister et être libre (null : il l'est, ou rien n'a changé).
    string RefusLot(Locataire loc)
    {
        int n = LotChoisi();
        var bat = batimentPrefabOrigin.getBatiment();
        if (n <= 0 || n == loc.lotBatiment || LotsBatiment.Libres(bat, loc).Any(x => x.numero == n)) return null;
        var occ = LotsBatiment.Occupants(bat, n).Where(o => o.id != loc.id).Select(o => $"« {LotsBatiment.Nom(o)} »").ToList();
        return occ.Count > 0 ? $"Le lot {n} est déjà occupé par {string.Join(", ", occ)} : choisissez-en un autre."
                             : $"Le lot {n} n'est pas dans les lots du bâtiment : choisissez-en un dans la liste, ou créez-le dans « Lots ».";
    }

    void FermerChoixLot()
    {
        if (_choixLot == null) return;
        Destroy(_choixLot.gameObject);
        _choixLot = null;
        lotBatimentTxt.ShowSaveElement();
    }

    public void RefreshTailleLot(float value)
    {
        // Revue 16c (D7a-16) : une fiche en saisie garde son champ ouvert (un enregistrement voisin le refermait).
        if (EnEdition) tailleLotTxt.ApplyValue(value.ToString());
        else tailleLotTxt.ApplySave(value.ToString());
    }

    // ── En-tête de fiche (avatar + nom + bâtiment · lot) ─────────────────────

    // Retour BN15 (décision du 04/11) : une cession prévue se voit dans l'en-tête, en pastille orange comme l'étiquette de la
    // liste (dans le sous-titre, en petit, elle passait inaperçue). Après le bloc du nom, juste avant les boutons.
    void PastilleCession(Locataire loc)
    {
        var bloc = headerSousTitre != null ? headerSousTitre.transform.parent : null;
        var entete = bloc != null ? bloc.parent : null;
        if (entete == null) return;
        var ancienne = entete.Find("PastilleCession");
        if (ancienne != null) { ancienne.name = "PastilleCession (retirée)"; ancienne.gameObject.SetActive(false); Destroy(ancienne.gameObject); }
        string texte = Cessions.TexteEntete(loc);
        if (texte == null) return;
        ObjectifsTableau.Pastille(entete, texte, UITheme.AttentionClair, UITheme.AttentionTexte, UITheme.Role.Donnee);
        var p = entete.GetChild(entete.childCount - 1);
        p.name = "PastilleCession";
        p.SetSiblingIndex(bloc.GetSiblingIndex() + 1);
    }

    public void RefreshHeader(Locataire loc)
    {
        if (loc == null) return;
        string nom = string.IsNullOrEmpty(loc.Name) ? "Nouveau locataire" : loc.Name;

        if (headerBtnResume != null && batimentPrefabOrigin != null)
        {
            headerBtnResume.onClick.RemoveAllListeners();
            headerBtnResume.onClick.AddListener(batimentPrefabOrigin.ShowSummary);
        }

        if (headerNom != null) headerNom.text = nom;
        if (headerInitiales != null) headerInitiales.text = Initiales(nom);
        if (headerSousTitre != null)
        {
            string batNom = batimentPrefabOrigin != null ? batimentPrefabOrigin.getName() : "";
            // Décision du 24/11 : une seule ligne, coupée par « … ». À 175 %, « bâtiment · Lot N » passait sur deux lignes et chevauchait le nom.
            headerSousTitre.enableWordWrapping = false; headerSousTitre.overflowMode = TextOverflowModes.Ellipsis;
            // Son cadre (16 de haut dans le prefab) est plus bas que sa ligne (16,8) : en mode « … », TextMeshPro n'affichait alors RIEN.
            // Une marge négative de 2 en haut et en bas lui rend la place, sans déplacer le bandeau.
            headerSousTitre.margin = new Vector4(0f, -2f, 0f, -2f);
            headerSousTitre.text = string.IsNullOrEmpty(batNom)
                ? $"Lot {loc.lotBatiment}"
                : $"{batNom} · Lot {loc.lotBatiment}";
            PastilleCession(loc);   // retour BN15 (décision du 04/11) : la cession prévue, en pastille orange
        }
        if (headerAvatarBg != null)
        {
            bool due = LoyerSummaryUI.EstRevisionDue(loc);
            headerAvatarBg.color = due ? UITheme.AlerteClair : UITheme.PrimaireClair;
            if (headerInitiales != null)
                headerInitiales.color = due ? UITheme.AlerteTexte : UITheme.Primaire;
        }
    }

    private static string Initiales(string nom)
    {
        var mots = nom.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (mots.Length == 0) return "?";
        if (mots.Length == 1) return mots[0].Substring(0, Mathf.Min(2, mots[0].Length)).ToUpper();
        return (mots[0].Substring(0, 1) + mots[1].Substring(0, 1)).ToUpper();
    }

    public override void InitializeLocataire(Locataire newLocataire, bool NeedToModify)
    {
        // Section Bail (liste des types, durée, années fermes, fin calculée).
        if (bailFields == null) bailFields = gameObject.AddComponent<LocataireBailFields>();
        bailFields.EnsureBuilt(this);
        bailFields.Load(newLocataire);


        id = newLocataire.id;
        loyerSummary.Init(this);
        bailFile?.Init(this);
        RefreshHeader(newLocataire);

        if (facturationFields == null) facturationFields = gameObject.AddComponent<LocataireFacturationFields>();
        facturationFields.EnsureBuilt(this);
        BuildSiretRow();

        if (_parcours == null) _parcours = gameObject.AddComponent<ParcoursLocataireUI>();
        _parcours.EnsureBuilt(this);
        BrancherParcoursSurSaisie();
        _locAffiche = newLocataire;
        _loyerInitialiseAvant = newLocataire.LoyerInitialise;




        // Listeners boutons
        save.onClick.RemoveAllListeners();
        objectivesManager.AddNeObjectif.RemoveAllListeners();
        modifyBatiment.onClick.RemoveAllListeners();
        Delete.onClick.RemoveAllListeners();

        save.onClick.AddListener(() => SaveLocataire());
        modifyBatiment.onClick.AddListener(() => EcritureCloud.ModifierSiLibre(this, "locataire", Modify));   // verrou d'abord (étape 4a)
        objectivesManager.AddNeObjectif.AddListener(() => updateListObjectif());
        // Objectifs du locataire : la liste de la fiche EST celle du locataire (comme
        // BatimentPrefab). Sans ce chargement, la fiche partait d'une liste vide et
        // updateListObjectif la recopiait sur le locataire : ajouter un objectif depuis la
        // fiche effaçait les autres (constaté le 06/10).
        if (newLocataire.objectifs == null) newLocataire.objectifs = new ObjectiveList();
        if (newLocataire.objectifs.items == null) newLocataire.objectifs.items = new List<Objective>();
        objectivesManager.LoadObjectives(newLocataire.objectifs);
        pappersBtn.onClick.RemoveAllListeners();
        pappersBtn.onClick.AddListener(OnPappersClick);
        // Le bouton « résumé société » a disparu : le résumé se met à jour seul au
        // lancement, pour TOUS les locataires (PappersSync). Une information à jour
        // uniquement là où l'on avait pensé à cliquer ne valait pas grand-chose.

        if (!NeedToModify)
        {
            // ── Chargement locataire existant ────────────────────────────────
            nameOfLocataire.ApplySave(newLocataire.Name);
            codeComptableTxt.ApplySave(newLocataire.codeCompatable);
            emailLocataireTxt.ApplySave(newLocataire.emailLocataire);
            telephoneLocataireTxt.ApplySave(newLocataire.telephoneLocataire);
            mapController.ApplySave(newLocataire.adresseLocataire);
            FermerChoixLot();   // 04/11 : la liste des lots d'une saisie abandonnée
            lotBatimentTxt.ApplySave(newLocataire.lotBatiment.ToString());
            tailleLotTxt.ApplySave(batimentPrefabOrigin.TailleLotEffective(newLocataire).ToString());

            loyerSummary.Refresh(newLocataire);
            RefreshRevisionAlert(newLocataire);

            dateDebutBail.ApplyDate(newLocataire.DateDebutBail);
            dateFinBail.ApplyDate(newLocataire.DateFinBail);
            depotDeGarantieTxt.ApplySave(newLocataire.depotDeGarantie.ToString());
            tauxDeRentabilité.ApplySave(newLocataire.tauxDeRentabilité.ToString());
            siret.ApplySave(newLocataire.siretNumber);
            Commentaire.ApplySave(newLocataire.commentaire);
            facturationFields.Load(newLocataire);

     
            save.gameObject.SetActive(false);
            modifyBatiment.gameObject.SetActive(true);
            Delete.gameObject.SetActive(true);
            _enModification = false;
        }
        else
        {
            // ── Nouveau locataire : le parcours commence (Général, puis Bail) ──
            _enCreation = true;
            loyerSummary.Refresh(newLocataire);
            // Cartes Dépôt / Facturation / Suivi à l'état de CE locataire : sans ce
            // chargement, la carte Dépôt gardait « Réviser » au lieu d'« Initialiser ».
            facturationFields.Load(newLocataire);
            // Remplaçant d'un locataire parti (06/10) : lot, surface et début du bail sont
            // déjà connus (DepartLocataire.PreparerRemplacant) — les afficher, sinon la
            // fiche partait vide et « Sauvegarder » perdait le lot repris.
            if (newLocataire.lotBatiment > 0) lotBatimentTxt.ApplySave(newLocataire.lotBatiment.ToString());
            if (newLocataire.tailleLot > 0) tailleLotTxt.ApplySave(batimentPrefabOrigin.TailleLotEffective(newLocataire).ToString());
            if (FacturationSuivi.TryEcheance(newLocataire.dateDebutBailISO, out var debutRepris)) dateDebutBail.ApplyDate(debutRepris);
            Modify();
        }
        RefreshParcours();

        Delete.onClick.AddListener(() =>
        {
            var loc = batimentPrefabOrigin.listLocataire.Find(b => b.id == id);
            string nom = string.IsNullOrEmpty(loc?.Name) ? "ce locataire" : loc.Name;
            if (DepartLocataire.RefusSuppression(loc) is string refus) { ConfirmDialog.Erreur(refus); return; }   // Revue 17 (D7a-09)

            ConfirmDialog.Instance.Show(
                "Supprimer le locataire",
                $"Supprimer « {nom} » ?",
                () =>
                {
                    string backup = JsonUtility.ToJson(loc);
                    var bp = batimentPrefabOrigin;
                    string idBat = bp.getID();
                    if (!bp.DeleteLocataire(id)) return;   // refus (hors ligne, lecture seule) : rien à annuler

                    // Revue 17 (D8-09, lot D) : la fiche du bâtiment est retrouvée par son identifiant au moment du clic. Relue
                    // entre-temps (changement d'un collègue, rechargement), l'ancienne était détruite : « Annuler » ne restaurait rien.
                    UndoToast.Instance.Show($"« {nom} » supprimé", () =>
                    {
                        var bpNow = BatimentManager.Instance != null
                            ? BatimentManager.Instance.BatimentPrefab.Find(p => p != null && p.getID() == idBat) : null;
                        if (bpNow == null)
                        {
                            ConfirmDialog.Erreur($"Restauration de « {nom} » impossible : la fiche du bâtiment a été rechargée entre-temps.");
                            return;
                        }
                        bpNow.RestoreLocataire(backup);
                    });
                });
        });
        TransfertEntrepriseUI.AjouterBouton(Delete, () => TransfertEntrepriseUI.OuvrirLocataire(this));
        // Après « Transférer » : le bouton du départ se place juste avant lui.
        if (_departUI == null) _departUI = gameObject.AddComponent<ParcoursDepartUI>();
        _departUI.EnsureBuilt(this);
        RefreshParcours();
        EnsureScrollable();
        locataireScrollContent?.SetDirty();
    }

    // Rend la fiche défilable verticalement : son contenu dépasse la fenêtre depuis
    // l'ajout des champs RIB / facturation. Idempotent (appelé à chaque ouverture).
    private void EnsureScrollable()
    {
        if (locataireScrollContent == null) return;
        var content = locataireScrollContent.GetComponent<RectTransform>();
        var scr = locataireScrollContent.GetComponentInParent<ScrollRect>();
        var vlg = content.GetComponent<VerticalLayoutGroup>();
        if (vlg != null)
        {
            vlg.childForceExpandHeight = false;
            // La fiche s'arrête avant la barre de la page (10 px, posée à 4 px du bord ci-dessous) : par-dessus,
            // elle prenait les clics destinés à la barre du commentaire (constaté le 29/10).
            if (vlg.padding.right != 18)   // par la propriété : la mise en page est recalculée
                vlg.padding = new RectOffset(vlg.padding.left, 18, vlg.padding.top, vlg.padding.bottom);
        }
        var csf = content.GetComponent<ContentSizeFitter>() ?? content.gameObject.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(0.5f, 1);

        if (scr != null)
        {
            scr.vertical = true;
            scr.movementType = ScrollRect.MovementType.Clamped;
            scr.scrollSensitivity = 40f;
            // Barre de défilement toujours visible, contre le bord droit de la zone de défilement
            // (29/10 : 26 px de retrait laissaient un grand vide une fois la fiche arrêtée avant elle).
            var vbar = scr.verticalScrollbar;
            if (vbar != null)
            {
                scr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
                vbar.gameObject.SetActive(true);
                var vrt = (RectTransform)vbar.transform;
                vrt.anchorMin = new Vector2(1, 0);
                vrt.anchorMax = new Vector2(1, 1);
                vrt.pivot = new Vector2(1, 1);
                vrt.sizeDelta = new Vector2(10, 0);
                vrt.anchoredPosition = new Vector2(-4, 0);
                var barImg = vbar.GetComponent<Image>();
                if (barImg != null) barImg.color = new Color(0f, 0f, 0f, 0.08f);
                if (vbar.handleRect != null)
                {
                    var hImg = vbar.handleRect.GetComponent<Image>();
                    if (hImg != null) hImg.color = new Color(0.30f, 0.30f, 0.30f, 0.9f);
                }
            }
        }

        // Le layout (CSF/TMP) n'est pas stabilisé sur la même frame : on force un
        // recalcul sur les 2 frames suivantes pour que la plage scrollable soit
        // correcte dès le premier affichage.
        if (isActiveAndEnabled) StartCoroutine(RecomputeScrollNextFrames());
    }

    private System.Collections.IEnumerator RecomputeScrollNextFrames()
    {
        yield return null;
        yield return new WaitForEndOfFrame();
        if (locataireScrollContent == null) yield break;
        var content = locataireScrollContent.GetComponent<RectTransform>();
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        Canvas.ForceUpdateCanvases();
    }

    public void SaveLocataire()
    {
        var locataire = batimentPrefabOrigin.listLocataire.Find(b => b.id == id);
        var index = batimentPrefabOrigin.listLocataire.IndexOf(locataire);

        // Le bail d'abord (années fermes au-delà de la durée…) : s'il ne tient pas
        // debout, rien n'est enregistré et la fiche reste en modification.
        string erreurBail = bailFields != null ? bailFields.Verifier() : null;
        if (erreurBail != null) { ConfirmDialog.Erreur(erreurBail); return; }

        // Création : le parcours exige Général (le nom) puis Bail (les dates) avant tout
        // enregistrement — un bail jamais saisi partait au « 01/01/0001 », et le loyer
        // ou le dépôt n'avaient alors rien de juste sur quoi s'appuyer.
        if (_enCreation)
        {
            string nomSaisi = nameOfLocataire.GetValue();
            if (string.IsNullOrWhiteSpace(nomSaisi) || nomSaisi.Trim() == Data.NomParDefaut)
            { ConfirmDialog.Erreur(ParcoursLocataire.Consigne(ParcoursLocataire.Etape.General)); return; }
        }
        // Les dates du bail sont lues telles qu'affichées et contrôlées à CHAQUE enregistrement, plus seulement à la
        // création (revue 16c, D7a-06) : une date tapée invalide ou effacée était remplacée en silence par l'ancienne, une
        // fin avant le début passait, et une date tapée sans quitter la case pouvait être perdue.
        {
            bool debutLu = dateDebutBail.LireDate(out var debut), finLue = dateFinBail.LireDate(out var fin);
            string refus = Locataire.VerifierDatesBail(debutLu, finLue, debut, fin);
            if (refus != null)
            {
                ConfirmDialog.Erreur(_enCreation && !(debutLu && finLue) ? ParcoursLocataire.Consigne(ParcoursLocataire.Etape.Bail)
                                     : _enCreation ? "Étape 2 — Bail : " + refus : refus);
                return;
            }
            dateDebutBail.ApplyDate(debut);
            dateFinBail.ApplyDate(fin);
        }

        // Demande du 04/11 : le lot choisi doit être libre (un collègue a pu y rattacher un autre locataire entre-temps).
        if (_choixLot != null)
        {
            string refusLot = RefusLot(locataire);
            if (refusLot != null) { MajChoixLot(locataire); ConfirmDialog.Erreur(refusLot); return; }
        }

        // Revue 17 (D7a-14, lot D) : un nombre illisible (lot « 2B », surface « 120 m2 », taux) est refusé avant toute écriture et avant
        // le renommage du dossier ; la fiche reste en saisie. Avant, il était enregistré 0 sans un mot.
        string refusNombre = (_choixLot == null
                                 ? RefusNombre(lotBatimentTxt.GetValue(), "numéro du lot", entier: true) ?? RefusNombre(tailleLotTxt.GetValue(), "surface du lot")
                                 : null)
                             ?? RefusNombre(tauxDeRentabilité.GetValue(), "taux de rentabilité");
        if (refusNombre != null) { ConfirmDialog.Erreur(refusNombre); return; }

        // Revue 17 (D7a-15, lot D, décision du 11/11) : SIRET et IBAN contrôlés quand ils viennent d'être modifiés.
        string refusIdentifiant = RefusSiretIban(locataire.siretNumber, siret.GetValue(), locataire.ribLocataireIban,
                                                 facturationFields != null ? facturationFields.IbanSaisi : null);
        if (refusIdentifiant != null) { ConfirmDialog.Erreur(refusIdentifiant); return; }

        // ── Nom : unicité DANS CE BÂTIMENT + dossier déplacé si le nom change ─────
        // Le dossier du locataire vit à l'intérieur de celui de son bâtiment : deux
        // locataires homonymes dans DEUX bâtiments différents ne se gênent donc pas et
        // restent autorisés. Seul un doublon au sein du même bâtiment est refusé.
        string ancienNomLoc = locataire.Name;
        // Revue 16c (D7a-10) : le nom est LU pour les contrôles et le champ ne se referme qu'une fois le nom accepté : un refus
        // (doublon, dossier bloqué) le laisse en saisie avec le nom tapé, comme le reste de la fiche.
        string nouveauNomLoc = nameOfLocataire.GetValue();
        string nomBat = batimentPrefabOrigin.getName();

        if (!DossiersDonnees.MemeDossier(ancienNomLoc, nouveauNomLoc))
        {
            foreach (var autre in batimentPrefabOrigin.listLocataire)
            {
                if (autre == null || autre.id == locataire.id) continue;
                if (!DossiersDonnees.MemeDossier(autre.Name, nouveauNomLoc)) continue;

                ConfirmDialog.Erreur(
                    $"Un locataire nommé « {autre.Name} » existe déjà dans ce bâtiment. " +
                    "Choisissez un autre nom : le dossier de factures porte le nom du locataire.");
                return;
            }

            if (!DossiersDonnees.RenommerLocataire(nomBat, ancienNomLoc, nouveauNomLoc, out string errLoc))
            {
                ConfirmDialog.Erreur(
                    $"Renommage impossible ({errLoc}). Fermez les fichiers ouverts de ce locataire et réessayez.");
                return;
            }
        }

        nameOfLocataire.GetNewSave();   // accepté : le champ se referme sur le nom
        locataire.Name = nouveauNomLoc;
        locataire.codeCompatable = codeComptableTxt.GetNewSave();
        locataire.emailLocataire = emailLocataireTxt.GetNewSave();
        locataire.telephoneLocataire = telephoneLocataireTxt.GetNewSave();
        locataire.adresseLocataire = mapController.GetNewSave();

        if (_choixLot != null)   // demande du 04/11 : le lot choisi dans la liste ; la surface est la sienne
        {
            locataire.lotBatiment = LotChoisi();
            FermerChoixLot();
            lotBatimentTxt.ApplySave(locataire.lotBatiment.ToString());
            tailleLotTxt.ApplySave(batimentPrefabOrigin.TailleLotEffective(locataire).ToString());
        }
        else
        {
            SaveCorrectlyInt(ref locataire.lotBatiment, lotBatimentTxt.GetNewSave());

            // Surface du lot : toujours saisissable. Si la valeur rendue est encore
            // celle qui était proposée (le disponible du bâtiment), on la laisse « non
            // définie » (0) — ainsi elle continue de suivre le bâtiment quand un autre
            // locataire prend sa part, au lieu de figer un chiffre jamais choisi.
            float saisie = locataire.tailleLot;
            SaveCorrectlyFloat(ref saisie, tailleLotTxt.GetNewSave());
            // Retour du 01/11 : un champ vidé veut dire « la surface suit de nouveau le bâtiment » (avant, le vide gardait
            // l'ancienne valeur et seul « 0 » marchait).
            if (string.IsNullOrWhiteSpace(tailleLotTxt.GetNewSave())) saisie = 0f;
            locataire.tailleLot = SurfaceAEnregistrer(locataire.tailleLot, saisie, batimentPrefabOrigin.TailleLotDisponible(locataire));
        }
        batimentPrefabOrigin.RefreshTailleBatiment(avertir: true);   // Revue 17 (B-10, lot F) : la surface du lot vient d'être enregistrée

        bailFields?.Save(locataire);
        // Revue 17 (D7a-19, suite du 12/11) : début corrigé avant toute facture partie : le premier bail suit, la facturation aussi.
        var debutSaisi = dateDebutBail.saveThedate();
        locataire.dateDebutPremierBailISO = DepartLocataire.PremierBailApres(locataire, debutSaisi);
        locataire.DateDebutBail = debutSaisi;
        locataire.DateFinBail = dateFinBail.saveThedate();

        SaveCorrectlyFloat(ref locataire.tauxDeRentabilité, tauxDeRentabilité.GetNewSave());
        string siretAvant = locataire.siretNumber;   // Revue 17 (D7a-24, lot D) : voir PappersSync.SiretChange plus bas
        locataire.siretNumber = siret.GetNewSave();
        locataire.commentaire = Commentaire.GetNewSave();
        facturationFields?.Save(locataire);

        batimentPrefabOrigin.menulocataire.UpdateTabLabel(this, locataire.Name);
        batimentPrefabOrigin.listLocataire[index] = locataire;

        save.gameObject.SetActive(false);
        modifyBatiment.gameObject.SetActive(true);
        Delete.gameObject.SetActive(true);

        batimentPrefabOrigin.Inscrire(locataire);   // revue 16c (D7a-08) : entre dans le bâtiment à son premier enregistrement
        batimentPrefabOrigin.SaveAfterModifyToDoListLocataire();

        if (_sectionStateSnapshot != null)
            for (int i = 0; i < sections.Length; i++)
                sections[i].SetOpen(_sectionStateSnapshot[i]);

        loyerSummary.Refresh(locataire);
        RefreshRevisionAlert(locataire);

        InitializeLocataire(locataire, false);

        // Le SIRET vient peut-être d'être saisi ou corrigé : on rafraîchit le résumé
        // d'entreprise tout de suite, plutôt que d'attendre le prochain lancement.
        // Même chemin que la mise à jour du démarrage, donc même règle.
        // Revue 17 (D7a-24, lot D) : seulement si le SIREN a changé ; avant, chaque « Sauvegarder » appelait le BODACC et le serveur.
        if (PappersSync.SiretChange(siretAvant, locataire.siretNumber)) StartCoroutine(PappersSync.Un(batimentPrefabOrigin, locataire));
        locataireScrollContent?.SetDirty();

        // Création : Général et Bail sont faits, l'écran du loyer s'ouvre (étape 3).
        if (_enCreation) ContinuerParcours();
    }

    // ── Parcours de création (Général → Bail → Loyer → Dépôt) ────────────────

    public void RefreshParcours()
    {
        var loc = GetLocataire() ?? _locAffiche;
        if (_parcours != null && loc != null) _parcours.Refresh(loc, EtapeAffichee(loc), _enCreation, _enModification);
        if (_departUI != null && loc != null) _departUI.Refresh(loc, _enModification);
    }

    /// Alertes et pastilles de la carte Facturation, recalculées après une facture émise
    /// ou un changement d'état du suivi (elles restaient figées jusqu'à la réouverture
    /// de la fiche — retour du 05/10 : « montant à corriger » encore affiché après correction).
    public void RafraichirAlertesFacturation()
    {
        facturationFields?.RefreshAlertes(GetLocataire());
        // Tests du 29/11 (H1) : les cartes automatiques du tableau d'objectifs (« Facturer le loyer », « Réviser le loyer »)
        // suivent aussi ; avant, elles restaient jusqu'au réaffichage de la fiche.
        GetComponentInChildren<ObjectivesManager>(true)?.RefreshList();
        // 29/11 : et les pastilles du chemin (onglet, ligne, sections, boutons), puisque « À traiter » vient peut-être de changer.
        if (batimentPrefabOrigin != null) batimentPrefabOrigin.RefreshBatimentTabAlert();
    }

    /// Le départ vient de changer (saisi, annulé, étape franchie, archivé) : on
    /// enregistre et on réaffiche la fiche, son suivi et la liste du bâtiment.
    public void ApresDepart()
    {
        var loc = GetLocataire();
        if (loc == null) return;
        batimentPrefabOrigin.SaveAfterModifyToDoListLocataire();
        InitializeLocataire(loc, false);
        LocataireSuiviInline.RefreshFor(this);
        batimentPrefabOrigin.RebuildLocataireRows();
    }

    /// Étape montrée par le bandeau. Pendant la saisie, Général et Bail se lisent dans
    /// les champs — le nom tapé suffit à passer au bail, sans attendre l'enregistrement.
    /// Loyer et dépôt, eux, n'existent qu'une fois la fiche enregistrée.
    ParcoursLocataire.Etape EtapeAffichee(Locataire loc)
    {
        var enregistree = ParcoursLocataire.Prochaine(loc);
        if (!_enModification) return enregistree;
        string nom = nameOfLocataire.inputModify != null ? nameOfLocataire.inputModify.text : "";
        if (string.IsNullOrWhiteSpace(nom) || nom.Trim() == Data.NomParDefaut) return ParcoursLocataire.Etape.General;
        bool bail = dateDebutBail.LireDate(out var debut) && dateFinBail.LireDate(out var fin) && fin > debut;
        if (!bail) return ParcoursLocataire.Etape.Bail;
        return enregistree < ParcoursLocataire.Etape.Loyer ? ParcoursLocataire.Etape.Loyer : enregistree;
    }

    // Le bandeau suit la frappe dans le nom et les dates du bail (branché une fois).
    bool _parcoursBranche;
    void BrancherParcoursSurSaisie()
    {
        if (_parcoursBranche) return;
        _parcoursBranche = true;
        if (nameOfLocataire.inputModify != null)
            nameOfLocataire.inputModify.onValueChanged.AddListener(_ => RefreshParcours());
        foreach (var date in new[] { dateDebutBail, dateFinBail })
            foreach (var champ in new[] { date.dayInput, date.monthInput, date.yearInput })
                if (champ != null) champ.onValueChanged.AddListener(_ => RefreshParcours());
    }

    /// Ouvre l'écran de l'étape en cours ; Général et Bail se remplissent sur la fiche.
    public void ContinuerParcours()
    {
        var loc = GetLocataire();
        if (loc == null) return;
        var etape = ParcoursLocataire.Prochaine(loc);
        switch (etape)
        {
            case ParcoursLocataire.Etape.General:
            case ParcoursLocataire.Etape.Bail:
                if (!_enModification) Modify();
                UndoToast.Instance?.ShowInfo(ParcoursLocataire.Consigne(etape));
                break;
            case ParcoursLocataire.Etape.Loyer:
                RevisionPanel.Instance.Open(loc, OnRevisionSaved, RevisionPanel.Volet.Initialisation);
                break;
            case ParcoursLocataire.Etape.Depot:
                facturationFields?.OuvrirDepot();
                break;
            default:
                if (_enCreation) UndoToast.Instance?.ShowInfo($"« {loc.Name} » est prêt : général, bail, loyer et dépôt sont renseignés.");
                _enCreation = false;
                break;
        }
        RefreshParcours();
    }

    /// Appelé à l'initialisation du dépôt (dernière étape du parcours).
    public void OnDepotInitialise()
    {
        RefreshParcours();
        if (_enCreation) ContinuerParcours();
    }

    public override void Modify()
    {
        nameOfLocataire.Modify();
        codeComptableTxt.Modify();
        emailLocataireTxt.Modify();
        telephoneLocataireTxt.Modify();
        mapController.Modify();
        // Demande du 04/11 : avec des lots déclarés dans le bâtiment, le lot se choisit dans leur liste et la surface est la sienne.
        if (LotsBatiment.Definis(batimentPrefabOrigin.getBatiment())) OuvrirChoixLot();
        else
        {
            lotBatimentTxt.Modify();
            // Toujours saisissable, pré-rempli avec le disponible : le lot du premier
            // locataire était imposé, donc impossible à réduire quand un second arrivait.
            tailleLotTxt.ApplyValue(batimentPrefabOrigin.TailleLotEffective(GetLocataire()).ToString());
            tailleLotTxt.Modify();
        }
        bailFields?.Modify();
        dateDebutBail.ModifyDate();
        dateFinBail.ModifyDate();
        depotDeGarantieTxt.Modify();
        tauxDeRentabilité.Modify();
        save.gameObject.SetActive(true);
        modifyBatiment.gameObject.SetActive(false);
        Delete.gameObject.SetActive(true);
        siret.Modify();
        Commentaire.Modify();
        facturationFields?.Modify();

        _sectionStateSnapshot = new bool[sections.Length];
        for (int i = 0; i < sections.Length; i++)
            _sectionStateSnapshot[i] = sections[i].IsOpen;
        foreach (var s in sections) s.Open();

        _enModification = true;
        RefreshParcours();
        locataireScrollContent?.SetDirty();
    }
    public void OnRevisionSaved()
    {
        var loc = GetLocataire();
        loyerSummary.Refresh(loc);
        RefreshRevisionAlert(loc);
        RafraichirAlertesFacturation();   // 29/11 : la provision vient peut-être de changer (bouton et alerte de régularisation)
        batimentPrefabOrigin.SaveAfterModifyToDoListLocataire();
        locataireScrollContent?.SetDirty();   // ← ajouter

        // Création : le loyer vient d'être initialisé → étape 4, le dépôt. Seulement
        // à ce moment-là (une date de révision modifiée plus tard ne rouvre rien).
        bool vientDInitialiser = !_loyerInitialiseAvant && loc.LoyerInitialise;
        _loyerInitialiseAvant = loc.LoyerInitialise;
        RefreshParcours();
        // Tests du 28/11 (B7) : plus seulement pour une fiche créée dans cette session. `_enCreation` se perd dès que l'entreprise
        // est relue (« Toujours là ? » sans réponse après 15 min sur l'écran du loyer, fiche reprise par un collègue, CIPL relancé) :
        // le dépôt ne s'ouvrait alors plus tout seul après le loyer. Parcours déjà fini (dépôt initialisé) : ContinuerParcours
        // n'ouvre rien.
        if (vientDInitialiser) ContinuerParcours();
    }



    // Place le bouton Pappers en overlay à droite, DANS la boîte du champ Siret (une fois).
    private bool _siretRowBuilt;
    private void BuildSiretRow()
    {
        if (_siretRowBuilt || siret == null || pappersBtn == null) return;
        _siretRowBuilt = true;

        pappersBtn.transform.SetParent(siret.transform, false);
        var le = pappersBtn.GetComponent<LayoutElement>() ?? pappersBtn.gameObject.AddComponent<LayoutElement>();
        le.ignoreLayout = true;   // hors flux : positionné manuellement dans la boîte
        var prt = (RectTransform)pappersBtn.transform;
        prt.anchorMin = new Vector2(1, 0); prt.anchorMax = new Vector2(1, 0); prt.pivot = new Vector2(1, 0);
        prt.sizeDelta = new Vector2(92, 26);
        prt.anchoredPosition = new Vector2(-8, 9);
    }

    // ── Pappers ───────────────────────────────────────────────────────────────

    private void OnPappersClick()
    {
        // Revue 17 (D7a-11, lot D) : le SIREN lu comme partout ailleurs (SocieteLocataire.Siren) ; avec des espaces
        // (« 123 456 789 00012 », le format affiché par CIPL), l'adresse ouverte était fausse.
        string siren = SocieteLocataire.Siren(siret.GetValue());
        if (siren.Length != 9)
        {
            ConfirmDialog.Erreur("SIRET incomplet : saisissez les 14 chiffres du SIRET pour ouvrir Pappers.");
            return;
        }
        Application.OpenURL($"https://www.pappers.fr/entreprise/{siren}");
    }

    // Remplace le bloc Pappers du commentaire, en gardant ce qui l'entoure.
    // La règle vit dans PappersResume : la mise à jour au lancement s'en sert
    // aussi, sans écran — deux copies auraient divergé.
    private void SetPappersSection(string pappersContent)
    {
        Commentaire.ApplyValue(PappersResume.Fusionner(Commentaire.GetValue(), pappersContent));
        locataireScrollContent?.SetDirty();
    }

    // ── Objectifs ─────────────────────────────────────────────────────────────

    private void updateListObjectif()
    {
        var locataire = batimentPrefabOrigin.listLocataire.Find(b => b.id == id);
        var index = batimentPrefabOrigin.listLocataire.IndexOf(locataire);
        batimentPrefabOrigin.listLocataire[index].objectifs = objectivesManager.GetAllTheObjectif();
        batimentPrefabOrigin.SaveAfterModifyToDoListLocataire();
        locataireScrollContent?.SetDirty();
    }

    // ── Divers ────────────────────────────────────────────────────────────────

 

    public override string getName()
    {
        return batimentPrefabOrigin.listLocataire.Find(b => b.id == id)?.Name ?? "";
    }

    public override string getID()
    {
        return batimentPrefabOrigin.listLocataire.Find(b => b.id == id)?.id ?? "";
    }

    // Revue 17 (D9-17 / D9-N11, lot E) : Start et Update vides retirés (Unity appelait Update à chaque image sur la fiche affichée).
}