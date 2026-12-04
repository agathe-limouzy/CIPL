using System;
using System.Runtime.InteropServices;
using UnityEngine;

/// Le nom commercial, en UN seul endroit (décisions du 03/12/2026 : « je retiens Cilapp », « Maintenant, en un seul endroit »,
/// « Cilapp partout où il regarde »). Tout texte que le client lit prend le nom ici : changer de nom = changer `Nom`.
///
/// Ce qui garde « CIPL » exprès, parce que le changer casserait une installation : l'identité interne (Player Settings › Company et
/// Product : dossier caché AppData\LocalLow\CIPL\CIPL, registre HKCU\Software\CIPL\CIPL), l'exécutable CIPL.exe et son dossier
/// d'installation, le repère CIPL_entreprise.json, les clés de réglages (CIPL_ZoomUI…), le trousseau du Mac.
/// Plus aucune valeur de la société familiale n'est écrite en repli dans le code (03/12, suite : nom, SIRET, TVA, bas de page,
/// lieu, logo, adresse personnelle) ; Revue17Tests.Nom_commercial_aucun_texte_visible_n_ecrit_CIPL_en_dur le garde.
public static class Marque
{
    public const string Nom = "Cilapp";

    /// Le dossier des documents d'un client : Documents\Cilapp\<entreprise> (DemarrageCloud.DossierLocal). Il NE SUIT PAS `Nom` :
    /// une fois des clients installés, il ne change plus jamais, même si le produit est renommé. Un dossier déjà retenu sur un PC
    /// (PlayerPrefs, par entreprise) n'est jamais déplacé : les entreprises ouvertes avant le 03/12 restent dans Documents\CIPL.
    public const string DossierDocuments = "Cilapp";

    /// Conditions générales et politique de confidentialité (étape 17, décision du 03/12/2026 : « Une fenêtre à l'ouverture »).
    /// Tant que l'une de ces trois valeurs est vide, RIEN n'est demandé et aucun lien n'est montré : les textes ne sont pas en ligne.
    /// Le jour où ils le sont : écrire les deux adresses et une version (par exemple « 2027-01 »), après avoir passé
    /// Serveur/etape17e_supabase.sql. Changer la version redemande l'accord de tout le monde à la connexion suivante.
    public static readonly string VersionConditions = "";
    public static readonly string AdresseConditions = "";        // la page des conditions générales, sur le site
    public static readonly string AdresseConfidentialite = "";   // la page de la politique de confidentialité
    public static bool ConditionsPubliees => VersionConditions != "" && AdresseConditions != "" && AdresseConfidentialite != "";

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    // Le titre de la fenêtre suit le produit Unity (« CIPL », identité interne) : on l'écrit nous-mêmes (CONCEPTION §15).
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string classe, string titre);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr fenetre, string titre);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void TitreDeLaFenetre()
    {
        var fenetre = FindWindow("UnityWndClass", Application.productName);
        if (fenetre != IntPtr.Zero) SetWindowText(fenetre, Nom);
    }
#endif
}
