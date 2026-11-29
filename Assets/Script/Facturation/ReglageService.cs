using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// Charge / sauvegarde les réglages globaux (facturation).
/// - Les réglages "normaux" vont dans <SaveRoot>/reglage.json.
/// - Les SECRETS (mot de passe SMTP ; fichier au nom historique) vont dans un fichier
///   séparé <SaveRoot>/pennylane_secrets.dat (format clé=valeur), qui n'est PAS
///   du JSON → ignoré par les backups (qui ne copient que les *.json) et jamais
///   commité dans le repo. Sur le cloud : sur ce PC, hors du dossier (CheminSecrets).
/// - Sur le cloud (étape 9a), Réglages et secrets de l'entreprise font référence sur le serveur
///   (ReglagesCloud) ; ces fichiers n'en sont que la copie de ce PC (CheminReglages).
public static class ReglageService
{
    private static ReglageData _current;

    public static ReglageData Current
    {
        get { if (_current == null) Load(); return _current; }
    }

    private static string FilePath => CheminReglages(SaveLocationService.GetSaveRoot(),
        SessionCloud.Active ? SessionCloud.Entreprise?.id : null, Application.persistentDataPath);

    private static string SecretsPath => CheminSecrets(SaveLocationService.GetSaveRoot(),
        SessionCloud.Active ? SessionCloud.Entreprise?.id : null, Application.persistentDataPath);

    /// Réglages d'une entreprise. Sur le cloud (étape 9a), la référence est sur le serveur ; ce PC
    /// en garde une copie hors du dossier des documents (lecture sans connexion, et pas de conflit
    /// de Drive). Ceux déjà saisis dans le dossier y sont repris une fois. Hors cloud : reglage.json.
    public static string CheminReglages(string racine, string entrepriseCloud, string dossierPc) =>
        SurCePC(Path.Combine(racine, "reglage.json"), entrepriseCloud, Path.Combine(dossierPc, $"cipl_reglages_{entrepriseCloud}.json"));

    /// Fichier rangé sur ce PC pour une entreprise du cloud, repris une fois de celui du dossier.
    static string SurCePC(string dansLeDossier, string entrepriseCloud, string surLePC)
    {
        if (string.IsNullOrEmpty(entrepriseCloud)) return dansLeDossier;
        if (!File.Exists(surLePC) && File.Exists(dansLeDossier))
            try { File.Copy(dansLeDossier, surLePC); }
            catch (IOException e) { Debug.LogWarning($"[ReglageService] Reprise de {Path.GetFileName(dansLeDossier)} impossible : " + e.Message); }
        return surLePC;
    }

    // ── Étape 9a : Réglages et secrets reçus du serveur ────────────────────────

    /// Les secrets d'une entreprise (partagés par le serveur sur le cloud).
    public static readonly string[] ClesSecrets = { "smtp_password" };   // la clé Pennylane a disparu avec le mode (02/11)

    public static string LireSecret(string cle) => ReadSecret(cle);

    /// Les Réglages du serveur deviennent ceux de ce PC (copie locale comprise), sans être renvoyés.
    public static void Remplacer(ReglageData data)
    {
        if (data == null) return;
        _current = data;
        _chargementEchoue = false;
        if (!AtomicFile.WriteAllText(FilePath, JsonUtility.ToJson(data, true), out string erreur))
            Debug.LogWarning("[ReglageService] Copie locale des Réglages non écrite : " + erreur);
    }

    /// Les secrets du serveur deviennent ceux de ce PC.
    public static void RemplacerSecrets(IDictionary<string, string> secrets)
    {
        foreach (var kv in secrets) WriteSecret(kv.Key, kv.Value);
    }

    /// Secrets d'une entreprise. Sur le cloud (décision du 15/10), ils restent sur ce PC, hors du
    /// dossier des documents : ce dossier peut être un Drive partagé, lisible par d'autres, et il
    /// change de place (Réglages › Documents). Ceux déjà saisis dans le dossier y sont repris une
    /// fois. Hors cloud : dans le dossier, comme avant.
    public static string CheminSecrets(string racine, string entrepriseCloud, string dossierPc)
    {
        string dossier = Path.Combine(racine, "pennylane_secrets.dat");
        if (string.IsNullOrEmpty(entrepriseCloud)) return dossier;
        string pc = Path.Combine(dossierPc, $"cipl_secrets_{entrepriseCloud}.dat");
        if (!File.Exists(pc) && File.Exists(dossier))
            try { File.Copy(dossier, pc); }
            catch (IOException e) { Debug.LogWarning("[ReglageService] Reprise des secrets du dossier impossible : " + e.Message); }
        return pc;
    }

    // ── Revue 17 (D2-21, lot D) : retiré d'une entreprise ou déconnecté, ce PC n'en garde ni les Réglages ni les secrets ──

    /// Les fichiers de ce PC qui gardent les Réglages (RIB en clair) et les secrets (mot de passe SMTP) d'une entreprise du cloud,
    /// chacun avec le .bak de l'écriture atomique. Jamais reglage.json ni pennylane_secrets.dat du dossier de l'entreprise (mode sans
    /// cloud), ni cipl_app_secrets.dat (adresse du cloud).
    public static string[] FichiersDe(string dossierPc, string entrepriseCloud)
    {
        string r = Path.Combine(dossierPc, $"cipl_reglages_{entrepriseCloud}.json"), s = Path.Combine(dossierPc, $"cipl_secrets_{entrepriseCloud}.dat");
        return new[] { r, AtomicFile.CheminBak(r), s, AtomicFile.CheminBak(s) };
    }

    static readonly System.Text.RegularExpressions.Regex FichierCopie =
        new System.Text.RegularExpressions.Regex(@"^cipl_(?:reglages|secrets)_(.+?)\.(?:json|dat)(?:\.bak)?$");

    /// Les entreprises du cloud dont ce PC garde des Réglages ou des secrets, d'après les noms de ses fichiers.
    public static List<string> EntreprisesCopiees(IEnumerable<string> fichiers)
    {
        var ids = new List<string>();
        foreach (var f in fichiers)
        {
            var m = FichierCopie.Match(Path.GetFileName(f));
            if (m.Success && !ids.Contains(m.Groups[1].Value)) ids.Add(m.Groups[1].Value);
        }
        return ids;
    }

    /// Efface de ce PC les Réglages et les secrets d'une entreprise du cloud (un admin m'en a retiré), ou de toutes (null :
    /// « Se déconnecter »). Ils reviennent du serveur à l'ouverture suivante. Ceux en mémoire ne bougent pas.
    public static void EffacerCopie(string entrepriseCloud = null) => EffacerCopie(Application.persistentDataPath, entrepriseCloud);

    public static void EffacerCopie(string dossierPc, string entrepriseCloud)
    {
        try
        {
            var ids = entrepriseCloud != null ? new List<string> { entrepriseCloud }
                                              : EntreprisesCopiees(Directory.GetFiles(dossierPc, "cipl_*"));
            foreach (var id in ids)
            {
                foreach (var f in FichiersDe(dossierPc, id)) if (File.Exists(f)) File.Delete(f);
                if (Plateforme.Mac) Trousseau.Effacer($"cipl_secrets_{id}");   // étape 15b : sur Mac, les secrets sont dans le trousseau (EcrireTexte)
            }
        }
        catch (System.Exception e) { Debug.LogWarning("[ReglageService] Réglages et secrets de ce PC non effacés : " + e.Message); }
    }

    // Secrets de l'APPLICATION, communs à toutes les entreprises (adresse et clé du cloud).
    // La clé Pennylane et le mot de passe SMTP, eux, appartiennent à une entreprise donnée.
    private static string AppSecretsPath =>
        Path.Combine(Application.persistentDataPath, "cipl_app_secrets.dat");

    // ── Réglages (JSON) ────────────────────────────────────────────────────────

    // Vrai si reglage.json existe mais n'a pas pu être exploité. Dans ce cas les
    // réglages en mémoire sont VIDES et ne représentent pas le fichier : toute
    // écriture détruirait définitivement l'original. Save() refuse donc d'écrire.
    private static bool _chargementEchoue;

    public static bool ChargementEchoue => _chargementEchoue;

    public static void Load()
    {
        _chargementEchoue = false;

        var res = AtomicFile.ReadAllText(FilePath, out string json);

        // Fichier absent = premier lancement. C'est normal, pas une anomalie.
        if (res == AtomicFile.Lecture.Absent) { _current = new ReglageData(); return; }

        if (res == AtomicFile.Lecture.Ok)
        {
            try
            {
                var data = JsonUtility.FromJson<ReglageData>(json);
                if (data != null) { _current = data; return; }
            }
            catch { /* JSON invalide → on tente la sauvegarde de secours ci-dessous */ }
        }

        // Fichier présent mais inexploitable → repli sur le .bak laissé par la
        // dernière écriture atomique réussie.
        if (AtomicFile.ReadAllText(AtomicFile.CheminBak(FilePath), out string bak) == AtomicFile.Lecture.Ok)
        {
            try
            {
                var data = JsonUtility.FromJson<ReglageData>(bak);
                if (data != null)
                {
                    _current = data;
                    Debug.LogWarning("[ReglageService] reglage.json illisible — réglages restaurés depuis la sauvegarde .bak.");
                    return;
                }
            }
            catch { /* .bak lui aussi inexploitable */ }
        }

        // Rien de récupérable. On repart d'un objet vide pour que l'app reste
        // utilisable, MAIS on verrouille l'écriture pour ne pas détruire l'original.
        _current = new ReglageData();
        _chargementEchoue = true;
        Debug.LogError(
            $"[ReglageService] {FilePath} est présent mais illisible, et aucune sauvegarde .bak n'est exploitable. " +
            "Les réglages affichés sont VIDES et l'enregistrement est désactivé pour ne pas écraser le fichier d'origine. " +
            "Mettez ce fichier de côté (renommez-le) puis relancez l'app pour repartir de réglages neufs.");
    }

    /// Renvoie true si l'enregistrement a réellement eu lieu.
    public static bool Save()
    {
        if (_chargementEchoue)
        {
            Debug.LogError("[ReglageService] Enregistrement refusé : les réglages n'ont pas pu être lus au démarrage. " +
                           "Écrire maintenant écraserait définitivement le fichier d'origine.");
            return false;
        }

        // Sur le cloud, hors ligne (étape 8) ou abonnement expiré (9c1) : lecture seule. Le refus
        // vient AVANT toute écriture, et les Réglages d'avant reviennent à l'écran (retour du 19/10 :
        // le message s'affichait, mais la modification restait, en mémoire et dans la copie du PC).
        string refus = RefusCloud();
        if (refus != null)
        {
            ConfirmDialog.Erreur(refus + " Les Réglages ne sont pas enregistrés.");
            Load();
            if (ReglagePanel.Instance != null && ReglagePanel.Instance.isActiveAndEnabled) ReglagePanel.Instance.Rafraichir();
            return false;
        }

        if (!AtomicFile.WriteAllText(FilePath, JsonUtility.ToJson(Current, true), out string erreur))
        {
            Debug.LogError($"[ReglageService] ÉCHEC d'enregistrement des réglages — {erreur}. Rien n'a été écrit sur le disque.");
            return false;
        }

        Debug.Log($"[ReglageService] Réglages sauvegardés → {FilePath}");

        // Étape 9a : sur le cloud, les Réglages partent au serveur (contrôle de version).
        if (SessionCloud.Active && SessionCloud.Entreprise != null) ReglagesCloud.Envoyer();
        return true;
    }

    /// Le motif de la lecture seule sur le cloud, ou null si on peut écrire.
    static string RefusCloud() =>
        !SessionCloud.Active || SessionCloud.Entreprise == null ? null
      : HorsLigne.Actif ? HorsLigne.Refus
      : AbonnementCloud.LectureSeule ? AbonnementCloud.Refus
      : null;

    // ── Lookup par ID (référencés depuis les locataires) ───────────────────────

    public static RibData GetRib(string id) =>
        string.IsNullOrEmpty(id) ? null : Current.ribs.Find(r => r.id == id);

    public static EnteteData GetEntete(string id) =>
        string.IsNullOrEmpty(id) ? null : Current.entetes.Find(e => e.id == id);

    // Entête à sélectionner : la mémorisée si présente, sinon celle qui correspond
    // au type de facture (association auto par mot-clé du nom).
    public static string EnteteChoisi(string stored, string type)
        => !string.IsNullOrEmpty(stored) ? stored : EnteteDefautId(type);

    // Entête suggérée par défaut pour un type ("Loyer"/"Regul"/"Refac"/"Depot") :
    // 1re entête dont le NOM contient un mot-clé du type, sinon la 1re de la liste.
    // Décision du 24/11 : type "Sortie" (décompte de sortie) : un modèle à son nom, sinon AUCUN (null) : il n'emprunte pas le modèle
    // d'un autre document (avant : celui de la révision du dépôt, et son objet dans le PDF).
    public static string EnteteDefautId(string type) => EnteteDefautId(type, Current.entetes);

    public static string EnteteDefautId(string type, System.Collections.Generic.List<EnteteData> ents)
    {
        if (ents == null || ents.Count == 0) return null;
        var kw = MotsClesEntete(type);
        foreach (var e in ents)
        {
            string nom = (e.nom ?? "").ToLowerInvariant();
            foreach (var k in kw)
                if (nom.Contains(k)) return e.id;
        }
        return type == "Sortie" ? null : ents[0].id;
    }

    static string[] MotsClesEntete(string type)
    {
        switch (type)
        {
            case "Loyer": return new[] { "loyer" };
            case "Regul": return new[] { "régularisation", "regularisation", "charges", "régul", "regul" };
            case "Refac": return new[] { "refacturation", "refac" };
            case "Depot": return new[] { "dépôt", "depot", "garantie" };
            case "Sortie": return new[] { "sortie", "décompte", "decompte", "restitution" };
            default:      return new string[0];
        }
    }

    // ── Secrets (hors JSON / hors backup / hors repo) ──────────────────────────


    /// Étape 9a : un secret changé par un admin part au serveur (les autres ne le modifient pas).
    /// Inchangé : rien ne part (Réglages › Enregistrer réécrit tous les champs).
    static bool EcrireEtPartager(string cle, string valeur)
    {
        bool change = ReadSecret(cle) != (valeur ?? "");
        if (change && RefusCloud() != null) return false;   // lecture seule : la copie de ce PC ne change pas non plus
        if (!WriteSecret(cle, valeur)) return false;
        if (change && SessionCloud.Active && SessionCloud.Entreprise != null && SessionCloud.Entreprise.EstAdmin)
            ReglagesCloud.DefinirSecret(cle, valeur);
        return true;
    }

    public static string GetSmtpPassword() => ReadSecret("smtp_password");
    public static bool SetSmtpPassword(string v) => EcrireEtPartager("smtp_password", v);

    // Étape 16b : plus de token Mapbox sur les PC (cartes Google par le serveur, clé de CIPL).

    // Projet cloud (Supabase) : adresse et clé PUBLIQUE de l'app (publishable key).
    // Revue 16c (D3-01) : le projet de CIPL est compilé (CloudDefaut) ; le fichier de ce PC, s'il est renseigné
    // (CIPL › Essai cloud), l'emporte, pour viser un projet de test sans recompiler.
    public static string GetCloudUrl() => OuDefaut(ReadSecretFrom(AppSecretsPath, "cloud_url").Trim().TrimEnd('/'), CloudDefaut.Url);
    public static bool SetCloudUrl(string v) => WriteSecretTo(AppSecretsPath, "cloud_url", (v ?? "").Trim().TrimEnd('/'));
    public static string GetCloudCle() => OuDefaut(ReadSecretFrom(AppSecretsPath, "cloud_cle").Trim(), CloudDefaut.Cle);
    public static bool SetCloudCle(string v) => WriteSecretTo(AppSecretsPath, "cloud_cle", (v ?? "").Trim());
    public static string OuDefaut(string lu, string defaut) => string.IsNullOrEmpty(lu) ? (defaut ?? "").Trim() : lu;

    // Revue 16c (D1-09) : sur le cloud, la clé Pennylane et le mot de passe SMTP, recopiés du serveur sur chaque PC
    // membre (cipl_secrets_<entreprise>.dat), ne sont plus en clair : chiffrés comme le jeton de session (DPAPI, lié
    // au compte Windows ; trousseau sur Mac). Illisible (autre compte) : vide, les secrets reviennent du serveur à
    // l'ouverture suivante. Hors cloud (dossier de l'entreprise) et adresse du cloud (publique) : en clair, comme avant.
    const string Marque = "DPAPI:";
    static bool Protege(string chemin) => Path.GetFileName(chemin).StartsWith("cipl_secrets_");
    static string[] Lignes(string texte) => (texte ?? "").Split(new[] { "\r\n", "\n" }, System.StringSplitOptions.RemoveEmptyEntries);

    /// Le texte « clé=valeur » d'un fichier de secrets, déchiffré s'il l'est ; "" sans fichier, ou illisible par ce compte.
    public static string LireTexte(string chemin)
    {
        if (Protege(chemin) && Plateforme.Mac)
        {
            string k = Trousseau.Lire(Path.GetFileNameWithoutExtension(chemin));
            if (k != null) return Decoder(k);
        }
        if (!File.Exists(chemin)) return "";
        string brut = File.ReadAllText(chemin);
        if (!brut.StartsWith(Marque)) return brut;   // en clair : hors cloud, adresse du cloud, ou fichier d'avant le chiffrement
        byte[] clair = Dpapi.Deproteger(System.Convert.FromBase64String(brut.Substring(Marque.Length).Trim()));
        return clair == null ? "" : System.Text.Encoding.UTF8.GetString(clair);
    }

    static string Decoder(string base64)
    {
        try { return System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(base64)); }
        catch (System.FormatException) { return ""; }
    }

    public static bool EcrireTexte(string chemin, string texte, out string erreur)
    {
        erreur = null;
        if (!Protege(chemin)) return AtomicFile.WriteAllText(chemin, texte, out erreur);
        if (Plateforme.Mac)
        {
            if (!Trousseau.Ecrire(Path.GetFileNameWithoutExtension(chemin), System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(texte))))
            { erreur = "trousseau indisponible"; return false; }
            try { if (File.Exists(chemin)) File.Delete(chemin); } catch (System.Exception) { }   // l'ancien fichier en clair
            return true;
        }
        byte[] chiffre = Dpapi.Proteger(System.Text.Encoding.UTF8.GetBytes(texte));
        if (chiffre == null) { erreur = "chiffrement indisponible (DPAPI)"; return false; }
        return AtomicFile.WriteAllText(chemin, Marque + System.Convert.ToBase64String(chiffre), out erreur);
    }

    private static string ReadSecret(string key) => ReadSecretFrom(SecretsPath, key);

    private static string ReadSecretFrom(string chemin, string key)
    {
        try
        {
            foreach (var line in Lignes(LireTexte(chemin)))   // "" sans fichier : pas encore de secret, normal
            {
                int i = line.IndexOf('=');
                if (i > 0 && line.Substring(0, i) == key)
                    return line.Substring(i + 1);
            }
        }
        catch (System.Exception e)
        {
            // Sans ce log, un fichier de secrets verrouillé ou corrompu renvoyait "" :
            // l'app se comportait comme si aucune clé n'était configurée, sans le dire.
            Debug.LogError($"[ReglageService] Lecture du secret « {key} » impossible ({e.Message}) — " +
                           "l'app se comportera comme si la valeur n'était pas renseignée.");
        }
        return "";
    }

    private static bool WriteSecret(string key, string value) => WriteSecretTo(SecretsPath, key, value);

    private static bool WriteSecretTo(string chemin, string key, string value)
    {
        var dict = new Dictionary<string, string>();

        // Relecture des secrets déjà présents. Si le fichier existe mais qu'on ne
        // parvient PAS à le lire, on abandonne : réécrire avec un dictionnaire
        // incomplet effacerait les autres secrets (enregistrer le mot de passe SMTP
        // aurait supprimé la clé API Pennylane).
        try
        {
            foreach (var line in Lignes(LireTexte(chemin)))
            {
                int i = line.IndexOf('=');
                if (i > 0) dict[line.Substring(0, i)] = line.Substring(i + 1);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[ReglageService] Secrets illisibles ({e.Message}) — écriture annulée " +
                           "pour ne pas effacer les autres secrets enregistrés.");
            return false;
        }

        dict[key] = value ?? "";

        var sb = new StringBuilder();
        foreach (var kv in dict) sb.AppendLine(kv.Key + "=" + kv.Value);

        if (!EcrireTexte(chemin, sb.ToString(), out string erreur))
        {
            Debug.LogError($"[ReglageService] ÉCHEC d'enregistrement des secrets — {erreur}");
            return false;
        }
        return true;
    }
}
