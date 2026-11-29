using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MenuManager : MonoBehaviour
{


    public GameObject ContentItem;
    public GameObject ContentPrefab;
    public Button addTabButton;
    public GameObject tabItemPrefab;

    [Header("Couleurs onglets (propres à la barre)")]
    public Color tabActiveBg = UITheme.Primaire;
    public Color tabInactiveBg = UITheme.Carte;
    public Color tabActiveText = UITheme.PrimaireClair;
    public Color tabInactiveText = UITheme.TexteSecondaire;

    private PrefabBatLoc _activePrefab;
    public bool IsMenuBatiment = true;
    BatimentPrefab batimentPrefabOwned;

    public Dictionary<PrefabBatLoc, MenuItem> dictionnaryMenu= new Dictionary<PrefabBatLoc, MenuItem>();


    // Start is called before the first frame update

    [Header("Menu Général")]
    public Button btnHome;
    public GeneralMenuPanel generalMenuPanel;
    public GameObject contentArea;   // le panel qui affiche les bâtiments

    [Header("Navigation tabs")]
    public ScrollRect tabScrollRect;      // ScrollRect horizontal de la barre d'onglets (optionnel)
    public TMP_InputField searchField;    // Champ de recherche pour filtrer les onglets (optionnel)

    // Dans Start() ou Init()


    public void OpenGeneralMenu()
    {
        // Désélectionne tous les tabs visuellement
        foreach (var tab in dictionnaryMenu)
        {
            var tabItem = tab.Value.GetComponent<MenuItem>();
            tabItem.SetActive(false);
        }

        // Cache la zone de contenu bâtiment
        ContentPrefab.SetActive(false);

        // Affiche le menu général
        GeneralMenuPanel.Instance.Show();
    }

    public void SetTabAlert(PrefabBatLoc prefab, bool on)
    {
        if (dictionnaryMenu.TryGetValue(prefab, out var tab))
            tab.SetAlert(on);
    }

    /// Décision du 29/11 : le niveau de l'alerte (rouge, orange, rien), voir Notifications.
    public void SetTabAlert(PrefabBatLoc prefab, NiveauNotif n)
    {
        if (prefab != null && dictionnaryMenu.TryGetValue(prefab, out var tab))
            tab.SetAlert(n);
    }

    // ── Étape 5 : en direct ──────────────────────────────────────────────────

    /// La fiche sélectionnée (elle le reste sous l'accueil, qui ne fait que la masquer).
    public PrefabBatLoc Actif => _activePrefab;

    /// Prénom de la personne qui modifie la fiche, sur son onglet (null : personne).
    public void SetDetenteur(PrefabBatLoc prefab, string prenom)
    {
        if (prefab != null && dictionnaryMenu.TryGetValue(prefab, out var tab) && tab != null) tab.SetDetenteur(prenom);
    }

    /// La fiche reconstruite reprend l'onglet de l'ancienne ; elle est montrée si c'était
    /// elle (sans OnSelect : l'accueil resterait ouvert ou se fermerait), cachée sinon.
    public void RemplacerFiche(PrefabBatLoc ancien, PrefabBatLoc nouveau)
    {
        if (!dictionnaryMenu.TryGetValue(ancien, out var tab))
        {
            CreateTab(nouveau);
            nouveau.gameObject.SetActive(false);
            return;
        }
        dictionnaryMenu.Remove(ancien);
        dictionnaryMenu[nouveau] = tab;
        tab._BatLocLinked = nouveau;
        tab.UpdateLabel(nouveau.getName());   // Revue 17 (D8-10, lot F) : MenuItem gère déjà la largeur et « … »
        bool montre = _activePrefab == ancien;
        if (montre) _activePrefab = nouveau;
        nouveau.gameObject.SetActive(montre);
    }

    void Start()
    {
        if (IsMenuBatiment)
        {
            addTabButton.onClick.AddListener(OnAddTabBatiment);
            btnHome.onClick.AddListener(OpenGeneralMenu);
        }
        else
        {
            batimentPrefabOwned = GetComponentInParent<BatimentPrefab>();
            addTabButton.onClick.AddListener(OnAddTabLocataire);
        }

        if (searchField != null)
            searchField.onValueChanged.AddListener(FilterTabs);
    }

    // ── Filtre de recherche ──────────────────────────────────────────────────
    private void FilterTabs(string recherche)
    {
        string r = recherche.Trim().ToLowerInvariant();

        foreach (var pair in dictionnaryMenu)
        {
            bool visible = string.IsNullOrEmpty(r)
                || pair.Key.getName().ToLowerInvariant().Contains(r);
            pair.Value.gameObject.SetActive(visible);
        }
    }

    // ── Auto-scroll vers l'onglet actif ──────────────────────────────────────
    private void ScrollToTab(MenuItem tab)
    {
        if (tabScrollRect == null || tab == null) return;
        if (!gameObject.activeInHierarchy) return;
        StartCoroutine(ScrollToTabRoutine(tab));
    }

    private IEnumerator ScrollToTabRoutine(MenuItem tab)
    {
        yield return null;   // attendre le layout
        if (tab == null) yield break;
        Canvas.ForceUpdateCanvases();

        RectTransform content  = tabScrollRect.content;
        RectTransform viewport = tabScrollRect.viewport;
        RectTransform tabRect  = tab.transform as RectTransform;

        float contentWidth  = content.rect.width;
        float viewportWidth = viewport.rect.width;
        if (contentWidth <= viewportWidth) yield break;   // tout tient, rien à faire

        // Position du centre de l'onglet dans le content
        float tabCenter = Mathf.Abs(tabRect.anchoredPosition.x) + tabRect.rect.width * 0.5f;

        // Normalise pour centrer l'onglet dans le viewport
        float target = (tabCenter - viewportWidth * 0.5f) / (contentWidth - viewportWidth);
        tabScrollRect.horizontalNormalizedPosition = Mathf.Clamp01(target);
    }

  

    /// Revue 17 (D8-13, lot G) : le « + » de la barre et « Nouveau bâtiment » de l'accueil passent par ici (c'était écrit deux fois).
    public void NouveauBatiment() => OnAddTabBatiment();

    private void OnAddTabBatiment()
    {
      

        var prefab = BatimentManager.Instance.AddBatiment(true);
        if (prefab == null) return;   // Revue 17 (D7a-18, lot D) : refusé hors ligne ou en lecture seule, message déjà au centre
        CreateTab(prefab);
        OnSelect(prefab);

    }
    private void OnAddTabLocataire()
    {


        // Demande du 04/11 : un lot libre d'abord ; créé depuis le refus, l'ajout reprend ensuite (retour BM3).
        if (batimentPrefabOwned.RefuserAjoutSansLotLibre(OnAddTabLocataire)) return;
        var prefab = batimentPrefabOwned.Addlocataire(true);
        CreateTab(prefab);
        OnSelect(prefab);

    }
   


    public void CreateTab(PrefabBatLoc prefabBatLoc)
    {
        if (prefabBatLoc == null) return;   // Revue 17 (D7a-18, lot D) : un ajout refusé (AddBatiment rend null), aussi depuis l'accueil

        var go = Instantiate(tabItemPrefab, ContentItem.transform);
        var tab = go.GetComponent<MenuItem>();

        // Si le bouton "+" est encore dans le content, le garder en dernier
        if (addTabButton != null && addTabButton.transform.parent == ContentItem.transform)
            addTabButton.transform.SetAsLastSibling();

        tab.Setup(prefabBatLoc, this);
        dictionnaryMenu.Add(prefabBatLoc, tab);

    }

    public void OnSelect(PrefabBatLoc prefabSelected)
    {
        if (prefabSelected == null) return;   // Revue 17 (D7a-18, lot D) : voir CreateTab
        if (IsMenuBatiment)
        {
            // Cache le menu général si visible
            GeneralMenuPanel.Instance?.Hide();

            // Remet le contenu visible
            ContentPrefab.SetActive(true);
        }
        _activePrefab = prefabSelected;

        // Met à jour le style de tous les onglets
        foreach (var tab in dictionnaryMenu)
            tab.Value.SetActive(tab.Value._BatLocLinked == _activePrefab);

        // Centre l'onglet sélectionné dans la barre scrollable
        if (dictionnaryMenu.TryGetValue(prefabSelected, out var selectedTab))
            ScrollToTab(selectedTab);

        // Affiche le prefab correspondant
        ShowBatimentPrefab(prefabSelected);
    }

    private void ShowBatimentPrefab(PrefabBatLoc prefabBatLoc)
    {
        // Cache tous les prefabs du pool
        foreach (var prefabBatiment in dictionnaryMenu.Keys)
            prefabBatiment.gameObject.SetActive(false);

        // Récupère ou crée le prefab dans le pool
      
        foreach(var key in dictionnaryMenu.Keys)
        {
            if(key== prefabBatLoc)
            {
                key.gameObject.SetActive(true);
                _activePrefab = key;
            }
        }


    }


    /// `montrerVoisin` faux (étape 5, bâtiment supprimé par un collègue pendant que l'accueil
    /// est ouvert) : l'onglet disparaît sans rien sélectionner, l'accueil reste à l'écran.
    public void RemoveTabAndBuilding(PrefabBatLoc batiment, bool montrerVoisin = true)
    {
        if (!montrerVoisin)
        {
            if (batiment != null && dictionnaryMenu.TryGetValue(batiment, out var t)) { Destroy(t.gameObject); dictionnaryMenu.Remove(batiment); }
            if (_activePrefab == batiment) _activePrefab = null;
            return;
        }
        // Onglet à montrer ensuite : le VOISIN dans l'ordre affiché — le précédent,
        // sinon le suivant. On prenait toujours le premier onglet, et rien du tout
        // quand il n'en restait plus : l'écran restait vide.
        var ordre = dictionnaryMenu.OrderBy(kv => kv.Value.transform.GetSiblingIndex()).Select(kv => kv.Key).ToList();
        int i = ordre.IndexOf(batiment);
        PrefabBatLoc voisin = i > 0 ? ordre[i - 1] : (i == 0 && ordre.Count > 1 ? ordre[1] : null);

        if (batiment != null && dictionnaryMenu.TryGetValue(batiment, out var tab))
        {
            Destroy(tab.gameObject);
            dictionnaryMenu.Remove(batiment);
        }

        if (voisin != null && dictionnaryMenu.ContainsKey(voisin))
            OnSelect(voisin);
        else if (dictionnaryMenu.Count > 0)
            OnSelect(dictionnaryMenu.First().Key);   // onglet retiré inconnu de la barre
        else
        {
            _activePrefab = null;
            // Plus aucun bâtiment : retour à l'accueil. (Pour les locataires, c'est la
            // fiche bâtiment qui revient à son résumé — voir DeleteLocataire.)
            if (IsMenuBatiment) OpenGeneralMenu();
        }
    }


    /// Montre ou masque un onglet sans le détruire (locataire archivé : sa fiche reste
    /// ouvrable depuis le filtre « Anciens locataires »).
    public void SetTabVisible(PrefabBatLoc prefab, bool on)
    {
        if (prefab != null && dictionnaryMenu.TryGetValue(prefab, out var tab)) tab.gameObject.SetActive(on);
    }

    public void UpdateTabLabel(PrefabBatLoc batiment, string newLabel)
    {

        MenuItem tab = null;
        foreach (var key in dictionnaryMenu.Keys)
        {
            if (key == batiment)
            {
                tab = dictionnaryMenu[key];
            }
        }
        tab?.UpdateLabel(newLabel);
    }


}
