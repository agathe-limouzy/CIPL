using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Rouge : en retard ou urgent. Orange : à venir. Rien : pas d'action attendue.
public enum NiveauNotif { Aucun, AVenir, Retard }

/// Décisions du 29/11 : UNE règle pour tout ce qui signale « quelque chose à faire », du haut de l'écran jusqu'au bouton :
/// onglet du bâtiment → ligne du locataire (ou « Fiche complète » pour le bâtiment lui-même) → section de la fiche → bouton.
/// Elle se lit sur la liste « À traiter » (HomeAlertCollector) : avant, chaque endroit avait sa propre règle (l'onglet ne
/// regardait que la révision et les objectifs obligatoires, la carte de l'accueil que la date de révision…), et une facture
/// urgente n'allumait pas l'onglet.
public static class Notifications
{
    /// Les sections d'une fiche où l'action se fait.
    public enum Zone { Loyer, Bail, Depot, Suivi, Objectifs, Depart }

    // ── La règle (pure, testée) ────────────────────────────────────────────────

    /// Priorité 0 de « À traiter » = en retard ou urgent ; 1 et 2 = à venir (échéance proche, facture à préparer, objectif
    /// obligatoire) ; au-delà (rappel ou tâche sans échéance proche) : rien sur le chemin, l'objectif reste dans sa liste.
    public static NiveauNotif Niveau(HomeAlert a) =>
        a == null ? NiveauNotif.Aucun : a.priorite <= 0 ? NiveauNotif.Retard : a.priorite <= 2 ? NiveauNotif.AVenir : NiveauNotif.Aucun;

    /// Le plus pressant l'emporte : le rouge sur l'orange.
    public static NiveauNotif Niveau(IEnumerable<HomeAlert> alertes)
    {
        var n = NiveauNotif.Aucun;
        if (alertes != null)
            foreach (var a in alertes) { var x = Niveau(a); if (x > n) n = x; }
        return n;
    }

    static bool Meme(Locataire a, Locataire b) =>
        a == null || b == null ? a == null && b == null : ReferenceEquals(a, b) || (!string.IsNullOrEmpty(a.id) && a.id == b.id);

    /// Ce qui concerne ce locataire ; `loc` nul : ce qui concerne le bâtiment lui-même (ses objectifs).
    public static NiveauNotif Pour(IEnumerable<HomeAlert> alertes, Locataire loc) =>
        Niveau(alertes?.Where(a => a != null && Meme(a.locataire, loc)));

    public static NiveauNotif Pour(IEnumerable<HomeAlert> alertes, Locataire loc, Zone zone) =>
        Niveau(alertes?.Where(a => a != null && Meme(a.locataire, loc) && ZoneDe(a) == zone));

    static NiveauNotif Max(NiveauNotif a, NiveauNotif b) => a > b ? a : b;

    /// Décision du 29/11 (soir) : une fiche de locataire pas finie (général, bail, loyer, dépôt) est une action « à venir » :
    /// elle allume en orange sa ligne, l'onglet du bâtiment et le « Continuer » de son bandeau. Elle n'entre pas dans « À traiter ».
    public static NiveauNotif Parcours(Locataire loc) =>
        loc != null && !loc.archive && ParcoursLocataire.Prochaine(loc) != ParcoursLocataire.Etape.Termine ? NiveauNotif.AVenir : NiveauNotif.Aucun;

    /// Tout ce qui attend chez ce locataire : ses alertes et sa fiche à finir.
    public static NiveauNotif PourLocataire(IEnumerable<HomeAlert> alertes, Locataire loc) =>
        loc == null ? NiveauNotif.Aucun : Max(Pour(alertes, loc), Parcours(loc));

    /// Le bâtiment entier (son onglet, sa carte sur l'accueil).
    public static NiveauNotif PourBatiment(IEnumerable<HomeAlert> alertes, IEnumerable<Locataire> locataires) =>
        Max(Niveau(alertes), locataires != null && locataires.Any(l => Parcours(l) != NiveauNotif.Aucun) ? NiveauNotif.AVenir : NiveauNotif.Aucun);

    /// La section où se traite une alerte.
    public static Zone ZoneDe(HomeAlert a)
    {
        switch (a.kind)
        {
            case HomeAlert.Kind.RevisionRetard:
            case HomeAlert.Kind.RevisionProche: return Zone.Loyer;
            case HomeAlert.Kind.BailRenouvellement:
            case HomeAlert.Kind.BailResiliation: return Zone.Bail;
            case HomeAlert.Kind.Facturation:
                switch (a.facturation)
                {
                    case FacturationAlertes.AlerteType.Depot: return Zone.Depot;
                    case FacturationAlertes.AlerteType.Depart:
                    case FacturationAlertes.AlerteType.Archiver: return Zone.Depart;
                    default: return Zone.Suivi;   // loyer, régularisation, restitution du dépôt
                }
            default: return Zone.Objectifs;
        }
    }

    public static Color Couleur(NiveauNotif n) => n == NiveauNotif.Retard ? UITheme.Alerte : UITheme.Attention;

    // ── L'affichage ────────────────────────────────────────────────────────────

    const string NomPastille = "Notif";

    /// La pastille « ! » au coin haut-droit de `cible` (bouton, avatar, icône de section) : créée au premier besoin, masquée
    /// sans alerte. `dehors` : débordement hors du coin (positif) ou retrait à l'intérieur (négatif).
    public static void Montrer(Component cible, NiveauNotif n, float taille = 20f, float dehors = -6f)
    {
        if (cible == null) return;
        var t = cible.transform.Find(NomPastille);
        if (t == null)
        {
            if (n == NiveauNotif.Aucun) return;
            var dot = UIFactory.Panel(NomPastille, cible.transform, Couleur(n));
            dot.raycastTarget = false;
            dot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var texte = UIFactory.Text(dot.transform, "!", UITheme.Role.Pastille, Color.white, true, TextAlignmentOptions.Center);
            texte.raycastTarget = false;
            var tr = (RectTransform)texte.transform;
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = Vector2.zero; tr.offsetMax = Vector2.zero;
            var rt = (RectTransform)dot.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.sizeDelta = new Vector2(taille, taille);
            rt.anchoredPosition = new Vector2(dehors, dehors);
            t = dot.transform;
        }
        t.gameObject.SetActive(n != NiveauNotif.Aucun);
        if (n == NiveauNotif.Aucun) return;
        var img = t.GetComponent<Image>();
        if (img != null) img.color = Couleur(n);
        t.SetAsLastSibling();
    }

    /// Une pastille déjà construite ailleurs (les « ! » des boutons de facturation, le point de l'onglet) : montrée et colorée.
    public static void Etat(GameObject pastille, NiveauNotif n)
    {
        if (pastille == null) return;
        pastille.SetActive(n != NiveauNotif.Aucun);
        var img = pastille.GetComponent<Image>();
        if (img != null && n != NiveauNotif.Aucun) img.color = Couleur(n);
    }

    // Le contour d'origine de chaque section mise en valeur, pour le lui rendre.
    static readonly Dictionary<Outline, (Color couleur, Vector2 distance)> _contours = new Dictionary<Outline, (Color, Vector2)>();

    /// La section (carte à bandeau de titre) qui contient `dedans` : pastille sur son icône, contour à la couleur de l'alerte ;
    /// sans alerte, son contour habituel.
    public static void Section(Component dedans, NiveauNotif n)
    {
        var section = dedans != null ? dedans.GetComponentInParent<CollapsibleSection>(true) : null;
        if (section == null) return;
        var titre = section.transform.Find("titre");
        var icone = titre != null ? titre.Find("Icon") : null;
        if (icone != null) Montrer(icone, n, 18f, 6f);

        var contour = section.GetComponent<Outline>();
        if (contour == null) return;
        if (!_contours.TryGetValue(contour, out var avant))
        {
            if (n == NiveauNotif.Aucun) return;
            if (_contours.Count > 300)   // fiches détruites depuis : leurs contours ne servent plus
                foreach (var mort in _contours.Keys.Where(k => k == null).ToList()) _contours.Remove(mort);
            avant = (contour.effectColor, contour.effectDistance);
            _contours[contour] = avant;
        }
        contour.effectColor = n == NiveauNotif.Aucun ? avant.couleur : Couleur(n);
        contour.effectDistance = n == NiveauNotif.Aucun ? avant.distance : new Vector2(2.5f, -2.5f);
    }
}
