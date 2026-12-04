using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Écrans de l'étape 2 (maquettes validées le 12/10) : connexion, choix de l'entreprise,
/// import des entreprises de ce PC, menu compte, pastille « lecture seule ».
/// Construits en code comme VersementsPanel ; chaque écran rend la main par une Task.
public static class EcransCloud
{
    // ── Fondations ─────────────────────────────────────────────────────────────

    /// Voile plein écran + carte centrée. `opaque` : cache l'application derrière (connexion).
    static (RectTransform voile, VerticalLayoutGroup carte) Fenetre(Canvas canvas, string titre, float largeur, bool opaque, Color? entete = null)
    {
        var voile = UIFactory.Rect("CloudVoile", canvas.rootCanvas.transform);
        UIFactory.Stretch(voile);
        voile.gameObject.AddComponent<Image>().color = opaque ? UITheme.Fond : new Color(0, 0, 0, 0.45f);
        voile.SetAsLastSibling();

        var cardImg = UIFactory.Panel("CloudCarte", voile, UITheme.Carte);
        UIFactory.Border(cardImg.gameObject);
        var card = (RectTransform)cardImg.transform;
        card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, .5f);
        card.sizeDelta = new Vector2(largeur, 100);
        var v = cardImg.gameObject.AddComponent<VerticalLayoutGroup>();
        v.childControlWidth = true; v.childControlHeight = true;
        v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        cardImg.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        PlafondFenetre.Poser(card);   // Revue 17 (D10-01, lot F) : jamais plus haute que l'écran
        DepartPanel.Entete(v.transform, titre, entete ?? UITheme.Primaire);
        return (voile, v);
    }

    static Button Bouton(Transform parent, string texte, bool principal)
    {
        var b = principal
            ? UIFactory.Button(parent, texte, UITheme.Primaire, Color.white, 40, UITheme.Role.Bouton)
            : UIFactory.Button(parent, texte, UITheme.Carte, UITheme.TextePrincipal, 40, UITheme.Role.Bouton, false);
        if (!principal) UIFactory.Border(b.gameObject);
        UIFactory.LargeurDuTexte(b);
        return b;
    }

    static HorizontalLayoutGroup Pied(Transform carte)
    {
        var pied = UIFactory.HBox(carte, 8, false, "Pied");
        pied.padding = new RectOffset(18, 18, 6, 16);
        UIFactory.LE(UIFactory.Rect("Espace", pied.transform).gameObject, flexW: 1);
        return pied;
    }

    // ── 1. Connexion ───────────────────────────────────────────────────────────

    /// Rend la main une fois connecté (SessionCloud.Session renseignée).
    public static Task Connexion(Canvas canvas)
    {
        var fin = new TaskCompletionSource<bool>();
        AfficherConnexion(canvas, fin);
        return fin.Task;
    }

    /// Les champs d'une fenêtre, par nom (RegleMotDePasse.Champ…, RegleInscription.Champ…). Retour du
    /// 25/10 : la zone en cause d'un refus passe en rouge (bordure et libellé), et redevient normale
    /// dès qu'on la modifie. Sert aussi à la fenêtre du RIB (ReglagePanel, retour du 25/10).
    internal class Zones
    {
        readonly Dictionary<string, TMP_InputField> _champs = new Dictionary<string, TMP_InputField>();

        public void Ajouter(string nom, TMP_InputField champ)
        {
            _champs[nom] = champ;
            champ.onValueChanged.AddListener(_ => Colorer(champ, false));
        }

        /// Montre en rouge ces zones (et seulement elles) ; `noms` null ou vide : aucune.
        public void Montrer(IEnumerable<string> noms)
        {
            foreach (var c in _champs.Values) Colorer(c, false);
            foreach (var n in noms ?? Enumerable.Empty<string>())
                if (_champs.TryGetValue(n, out var c)) Colorer(c, true);
        }

        static void Colorer(TMP_InputField champ, bool faute)
        {
            if (champ == null) return;
            if (champ.TryGetComponent(out Outline bord))
            {
                bord.effectColor = faute ? UITheme.Erreur : UITheme.BordureChamp;
                bord.effectDistance = faute ? new Vector2(2, -2) : new Vector2(1, -1);
            }
            // Le libellé : le texte juste au-dessus du champ (DepartPanel.Champ, ReglagePanel.ModalField).
            int i = champ.transform.GetSiblingIndex();
            var libelle = i > 0 ? champ.transform.parent.GetChild(i - 1).GetComponent<TMP_Text>() : null;
            if (libelle != null) libelle.color = faute ? UITheme.Erreur : UITheme.TexteSecondaire;
        }
    }

    /// Un refus : les zones en cause en rouge, puis le message au centre.
    static void Refuser(Zones zones, string motif, IEnumerable<string> champs)
    {
        zones.Montrer(champs);
        ConfirmDialog.Erreur(motif);
    }

    /// Un lien (texte bleu souligné, à gauche).
    static Button Lien(Transform parent, string texte)
    {
        var b = UIFactory.Button(parent, texte, UITheme.Carte, UITheme.Primaire, 26, UITheme.Role.Aide, false);
        var t = b.GetComponentInChildren<TMP_Text>(true);
        t.alignment = TextAlignmentOptions.Left;
        t.fontStyle = FontStyles.Underline;
        UIFactory.Stretch((RectTransform)t.transform, 0, 0, 0, 0);   // revue visuelle du 16/11 (V-11) : aligné sur les textes voisins (10 de retrait)
        return b;
    }

    static void AfficherConnexion(Canvas canvas, TaskCompletionSource<bool> fin, string emailAvant = null)
    {
        var (voile, carte) = Fenetre(canvas, Marque.Nom + " — Connexion", 540, true);
        var corps = UIFactory.VBox(carte.transform, 12, 18, 18, 16, 6, "Corps");

        var email = DepartPanel.Champ(corps.transform, "E-mail", "vous@entreprise.fr", 1f);
        email.contentType = TMP_InputField.ContentType.EmailAddress;
        email.text = emailAvant ?? "";
        var mdp = DepartPanel.Champ(corps.transform, "Mot de passe", "", 1f);
        mdp.contentType = TMP_InputField.ContentType.Password;
        mdp.ForceLabelUpdate();
        var garder = UIFactory.Toggle(corps.transform, "Rester connecté(e) sur ce PC", true);
        // Étape 12 : l'adresse saisie passe à la fenêtre du code, et en revient.
        Lien(corps.transform, "Mot de passe oublié ?").onClick.AddListener(() =>
        {
            UnityEngine.Object.Destroy(voile.gameObject);
            AfficherMotDePasse(canvas, email.text, false, e => AfficherConnexion(canvas, fin, e), () => fin.TrySetResult(true));
        });
        LiensConditions(corps.transform);   // étape 17 : seulement quand les textes sont en ligne

        var pied = Pied(carte.transform);
        // Étape 9b : un collègue invité crée ici son compte avec le code reçu par e-mail.
        var invite = Bouton(pied.transform, "J'ai reçu une invitation", false);
        invite.transform.SetAsFirstSibling();
        invite.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); AfficherInvitation(canvas, fin); });
        // Étape 13 : un nouveau client crée lui-même son compte (l'adresse saisie passe et revient).
        var creer = Bouton(pied.transform, "Créer mon compte", false);
        creer.transform.SetSiblingIndex(1);
        creer.onClick.AddListener(() =>
        {
            UnityEngine.Object.Destroy(voile.gameObject);
            AfficherInscription(canvas, email.text, e => AfficherConnexion(canvas, fin, e), () => fin.TrySetResult(true));
        });
        var connecter = Bouton(pied.transform, "Se connecter", true);
        var zones = new Zones();
        zones.Ajouter(RegleMotDePasse.ChampEmail, email);
        zones.Ajouter(RegleMotDePasse.ChampMdp, mdp);

        bool enCours = false;
        async void Essayer()
        {
            if (enCours) return;
            if (string.IsNullOrWhiteSpace(email.text) || string.IsNullOrEmpty(mdp.text))
            {
                Refuser(zones, "Saisissez votre e-mail et votre mot de passe.",
                        new[] { (RegleMotDePasse.ChampEmail, email.text), (RegleMotDePasse.ChampMdp, mdp.text) }
                            .Where(x => string.IsNullOrWhiteSpace(x.Item2)).Select(x => x.Item1));
                return;
            }
            enCours = true; connecter.interactable = false;
            string refus = await SessionCloud.SeConnecter(email.text, mdp.text, garder.isOn);
            mdp.text = "";   // jamais gardé : à ressaisir en cas d'échec
            enCours = false; connecter.interactable = true;
            if (refus != null)
            {
                Refuser(zones, refus, refus == SessionCloud.Incorrect ? new[] { RegleMotDePasse.ChampEmail, RegleMotDePasse.ChampMdp } : null);
                return;
            }
            UnityEngine.Object.Destroy(voile.gameObject);
            fin.TrySetResult(true);
        }
        connecter.onClick.AddListener(Essayer);
        mdp.onSubmit.AddListener(_ => Essayer());
        email.Select();
    }

    /// Étape 9b (maquette validée le 19/10) : l'invité saisit l'adresse invitée, le code de l'e-mail
    /// et son mot de passe. Le compte est créé (ou, s'il existe, ouvert), puis l'invitation acceptée.
    static void AfficherInvitation(Canvas canvas, TaskCompletionSource<bool> fin)
    {
        var (voile, carte) = Fenetre(canvas, Marque.Nom + " — J'ai reçu une invitation", 440, true);
        var corps = UIFactory.VBox(carte.transform, 12, 18, 18, 16, 6, "Corps");
        UIFactory.Text(corps.transform, "Saisissez l'adresse qui a reçu l'invitation et le code de l'e-mail, " +
                       "puis choisissez votre mot de passe. Vous avez déjà un compte " + Marque.Nom + " : saisissez votre mot de passe actuel.",
                       UITheme.Role.Aide, UITheme.TexteSecondaire);
        var email = DepartPanel.Champ(corps.transform, "E-mail", "vous@entreprise.fr", 1f);
        email.contentType = TMP_InputField.ContentType.EmailAddress;
        var code = DepartPanel.Champ(corps.transform, "Code d'invitation", "K7F2-9QXD", 1f);
        var mdp = DepartPanel.Champ(corps.transform, "Mot de passe (8 caractères minimum)", "", 1f);
        mdp.contentType = TMP_InputField.ContentType.Password;
        mdp.ForceLabelUpdate();
        var mdp2 = DepartPanel.Champ(corps.transform, "Confirmer le mot de passe", "", 1f);
        mdp2.contentType = TMP_InputField.ContentType.Password;
        mdp2.ForceLabelUpdate();

        var pied = Pied(carte.transform);
        var deja = Bouton(pied.transform, "J'ai déjà un compte", false);
        deja.transform.SetAsFirstSibling();
        deja.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); AfficherConnexion(canvas, fin); });
        var rejoindre = Bouton(pied.transform, "Rejoindre", true);
        var zones = new Zones();
        zones.Ajouter(RegleMotDePasse.ChampEmail, email);
        zones.Ajouter(RegleMotDePasse.ChampCode, code);
        zones.Ajouter(RegleMotDePasse.ChampMdp, mdp);
        zones.Ajouter(RegleMotDePasse.ChampConfirmation, mdp2);

        bool enCours = false;
        async void Essayer()
        {
            if (enCours) return;
            string manque = UtilisateursCloud.VerifierRejoindre(email.text, code.text, mdp.text, mdp2.text, out var champs);
            if (manque != null) { Refuser(zones, manque, champs); return; }
            enCours = true; rejoindre.interactable = false;
            try
            {
                // Déjà connecté (code refusé au premier essai) : on ne recrée pas le compte.
                // Revue 17 (D3-08) : sauf si l'adresse a été corrigée depuis : le serveur compare le code à l'adresse du compte ouvert.
                if (SessionCloud.Active && !string.Equals(SessionCloud.Session.user?.email, email.text.Trim(), StringComparison.OrdinalIgnoreCase))
                    SessionCloud.Oublier();
                string refus = SessionCloud.Active ? null : await SessionCloud.Rejoindre(email.text, mdp.text);
                if (refus != null) { Refuser(zones, refus, null); return; }
                var res = await UtilisateursCloud.Accepter(code.text);
                if (res?.ok != true)
                {
                    Refuser(zones, UtilisateursCloud.Motif(res),
                            res?.refus == "code" || res?.refus == "expire" ? new[] { RegleMotDePasse.ChampCode } : null);
                    return;
                }
                mdp.text = mdp2.text = "";
                UnityEngine.Object.Destroy(voile.gameObject);
                UndoToast.Instance?.ShowInfo($"Bienvenue dans {res.nom}.");
                fin.TrySetResult(true);
            }
            finally { enCours = false; if (rejoindre != null) rejoindre.interactable = true; }
        }
        rejoindre.onClick.AddListener(Essayer);
        email.Select();
    }

    /// Étape 12 (maquette validée le 23/10) : l'adresse, un code par e-mail, puis le code et le nouveau
    /// mot de passe dans la même fenêtre. `connecte` : depuis le menu Compte (adresse du compte, non
    /// modifiable, fenêtre par-dessus l'application). `retour(adresse)` : « Retour » ; `reussi` : le mot
    /// de passe est changé et la session ouverte. Un refus laisse la fenêtre telle quelle.
    static void AfficherMotDePasse(Canvas canvas, string emailDepart, bool connecte, Action<string> retour, Action reussi)
    {
        var (voile, carte) = Fenetre(canvas, connecte ? Marque.Nom + " — Changer mon mot de passe" : Marque.Nom + " — Mot de passe oublié", 440, !connecte);
        var corps = UIFactory.VBox(carte.transform, 12, 18, 18, 16, 6, "Corps");
        var aide = UIFactory.Text(corps.transform, connecte ? "Un code vous sera envoyé à l'adresse de votre compte."
                                                            : "Saisissez l'adresse de votre compte : un code vous sera envoyé par e-mail.",
                                  UITheme.Role.Aide, UITheme.TexteSecondaire);
        var email = DepartPanel.Champ(corps.transform, "E-mail", "vous@entreprise.fr", 1f);
        email.contentType = TMP_InputField.ContentType.EmailAddress;
        email.text = emailDepart ?? "";
        email.interactable = !connecte;

        // Second temps, montré une fois le code parti.
        var code = DepartPanel.Champ(corps.transform, "Code reçu par e-mail", "123456", 1f);
        code.contentType = TMP_InputField.ContentType.IntegerNumber;
        var mdp = DepartPanel.Champ(corps.transform, $"Nouveau mot de passe ({RegleMotDePasse.Minimum} caractères minimum)", "", 1f);
        mdp.contentType = TMP_InputField.ContentType.Password;
        mdp.ForceLabelUpdate();
        var mdp2 = DepartPanel.Champ(corps.transform, "Confirmer le mot de passe", "", 1f);
        mdp2.contentType = TMP_InputField.ContentType.Password;
        mdp2.ForceLabelUpdate();
        var renvoyer = Lien(corps.transform, "Renvoyer le code");
        var second = new[] { code.transform.parent.gameObject, mdp.transform.parent.gameObject, mdp2.transform.parent.gameObject, renvoyer.gameObject };
        foreach (var g in second) g.SetActive(false);

        var pied = Pied(carte.transform);
        var retourBtn = Bouton(pied.transform, "Retour", false);   // revue visuelle (V-46) : à droite, avant l'action, comme les autres fenêtres
        retourBtn.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); retour?.Invoke(email.text); });
        var principal = Bouton(pied.transform, "Envoyer le code", true);
        var libelle = principal.GetComponentInChildren<TMP_Text>(true);
        var zones = new Zones();
        zones.Ajouter(RegleMotDePasse.ChampEmail, email);
        zones.Ajouter(RegleMotDePasse.ChampCode, code);
        zones.Ajouter(RegleMotDePasse.ChampMdp, mdp);
        zones.Ajouter(RegleMotDePasse.ChampConfirmation, mdp2);

        bool envoye = false, enCours = false;
        async Task<bool> Envoyer()
        {
            string refus = RegleMotDePasse.RefusAdresse(email.text, out var champs);
            if (refus == null) { champs = null; refus = await SessionCloud.DemanderCode(email.text); }
            if (refus != null) { Refuser(zones, refus, champs); return false; }
            zones.Montrer(null);
            aide.text = $"Si un compte existe pour {email.text.Trim()}, un code vient de partir. Il est valable 1 heure.";
            return true;
        }
        async void Valider()
        {
            if (enCours) return;
            enCours = true; principal.interactable = false;
            try
            {
                if (!envoye)
                {
                    if (!await Envoyer()) return;
                    envoye = true;
                    email.interactable = false;
                    foreach (var g in second) g.SetActive(true);
                    libelle.text = "Changer le mot de passe";
                    UIFactory.LargeurDuTexte(principal);
                    code.Select();
                    return;
                }
                string refus = RegleMotDePasse.RefusCode(code.text, mdp.text, mdp2.text, out var champs);
                if (refus == null) (refus, champs) = await SessionCloud.ChangerMotDePasse(email.text, code.text, mdp.text);
                if (refus != null) { Refuser(zones, refus, champs); return; }
                mdp.text = mdp2.text = "";
                UnityEngine.Object.Destroy(voile.gameObject);
                UndoToast.Instance?.ShowInfo("Mot de passe changé.");
                reussi?.Invoke();
            }
            finally { enCours = false; if (principal != null) principal.interactable = true; }
        }
        principal.onClick.AddListener(Valider);
        renvoyer.onClick.AddListener(async () =>
        {
            if (enCours) return;
            enCours = true;
            try { if (await Envoyer()) UndoToast.Instance?.ShowInfo("Un nouveau code vient de partir."); }
            finally { enCours = false; }
        });
        mdp2.onSubmit.AddListener(_ => Valider());
        if (connecte || !string.IsNullOrWhiteSpace(email.text)) principal.Select(); else email.Select();
    }

    /// Étape 13 (maquette validée le 23/10) : « Créer mon compte ». Société (l'annuaire remplit le nom au
    /// 14e chiffre du SIRET) ou particulier (« Patrimoine de … »), l'adresse et le mot de passe, puis le
    /// code reçu par e-mail dans la même fenêtre. Compte prêt : connecté(e), essai de 14 jours, la
    /// nouvelle entreprise s'ouvre (vide). Un refus laisse la fenêtre telle quelle.
    static void AfficherInscription(Canvas canvas, string emailDepart, Action<string> retour, Action reussi)
    {
        var (voile, carte) = Fenetre(canvas, Marque.Nom + " — Créer mon compte", 480, true);
        var corps = UIFactory.VBox(carte.transform, 10, 18, 18, 14, 6, "Corps");

        UIFactory.Text(corps.transform, "Vous gérez des biens en tant que", UITheme.Role.Libelle, UITheme.TexteSecondaire);
        var choix = UIFactory.HBox(corps.transform, 6, false, "Type");
        Button Choix(string texte)
        {
            var b = UIFactory.Button(choix.transform, texte, UITheme.Carte, UITheme.TextePrincipal, 36, UITheme.Role.Bouton, false);
            UIFactory.Border(b.gameObject);
            UIFactory.LE(b.gameObject, flexW: 1);
            return b;
        }
        var btnSociete = Choix("Société");
        var btnParticulier = Choix("Particulier");

        var siret = DepartPanel.Champ(corps.transform, "SIRET (14 chiffres)", "123 456 789 00012", 1f);
        var infoAnnuaire = UIFactory.Text(corps.transform, "", UITheme.Role.Aide, UITheme.TexteSecondaire);
        var ligneNom = UIFactory.HBox(corps.transform, 10, false, "Prénom et nom");
        var prenom = DepartPanel.Champ(ligneNom.transform, "Prénom", "Jean", 1f);
        var nom = DepartPanel.Champ(ligneNom.transform, "Nom", "Martin", 1f);
        var adresse = DepartPanel.Champ(corps.transform, "Adresse", "4 rue des Lilas, 31000 Toulouse", 1f);
        var entreprise = DepartPanel.Champ(corps.transform, "Nom de l'entreprise", "SCI Rivoli", 1f);
        var monNom = DepartPanel.Champ(corps.transform, "Votre nom (affiché à vos collègues)", "Marie Dupont", 1f);
        var email = DepartPanel.Champ(corps.transform, "E-mail", "vous@entreprise.fr", 1f);
        email.contentType = TMP_InputField.ContentType.EmailAddress;
        email.text = emailDepart ?? "";
        var ligneMdp = UIFactory.HBox(corps.transform, 10, false, "Mot de passe");
        var mdp = DepartPanel.Champ(ligneMdp.transform, $"Mot de passe ({RegleMotDePasse.Minimum} caractères min.)", "", 1f);
        mdp.contentType = TMP_InputField.ContentType.Password;
        mdp.ForceLabelUpdate();
        var mdp2 = DepartPanel.Champ(ligneMdp.transform, "Confirmer", "", 1f);
        mdp2.contentType = TMP_InputField.ContentType.Password;
        mdp2.ForceLabelUpdate();
        var aide = UIFactory.Text(corps.transform, "Essai gratuit de 14 jours, sans carte : une entreprise, 2 utilisateurs.", UITheme.Role.Aide, UITheme.TexteSecondaire);
        var code = DepartPanel.Champ(corps.transform, "Code reçu par e-mail", "123456", 1f);
        code.contentType = TMP_InputField.ContentType.IntegerNumber;
        var renvoyer = Lien(corps.transform, "Renvoyer le code");
        var second = new[] { code.transform.parent.gameObject, renvoyer.gameObject };
        foreach (var g in second) g.SetActive(false);

        // Nom de l'entreprise proposé (raison sociale de l'annuaire, ou « Patrimoine de … »), tant
        // qu'il n'a pas été changé à la main.
        string nomAuto = "";
        void Proposer(string n) { if (string.IsNullOrWhiteSpace(entreprise.text) || entreprise.text == nomAuto) entreprise.text = nomAuto = n ?? ""; }

        bool societe = true;
        void Type(bool s)
        {
            societe = s;
            foreach (var g in new[] { siret.transform.parent.gameObject, infoAnnuaire.gameObject, monNom.transform.parent.gameObject }) g.SetActive(s);
            foreach (var g in new[] { ligneNom.gameObject, adresse.transform.parent.gameObject }) g.SetActive(!s);
            foreach (var (b, on) in new[] { (btnSociete, s), (btnParticulier, !s) })
            {
                b.image.color = on ? UITheme.Primaire : UITheme.Carte;
                b.GetComponentInChildren<TMP_Text>(true).color = on ? Color.white : UITheme.TextePrincipal;
            }
            if (!s) Proposer(RegleInscription.NomParticulier(prenom.text, nom.text));
        }
        btnSociete.onClick.AddListener(() => Type(true));
        btnParticulier.onClick.AddListener(() => Type(false));
        prenom.onValueChanged.AddListener(_ => Proposer(RegleInscription.NomParticulier(prenom.text, nom.text)));
        nom.onValueChanged.AddListener(_ => Proposer(RegleInscription.NomParticulier(prenom.text, nom.text)));

        // Étape 10 : aux 14 chiffres, l'annuaire des entreprises ; forme et siège affichés, nom proposé.
        AnnuaireEntreprise annuaire = null;
        string cherche = null;
        async void Rechercher(string chiffres)
        {
            cherche = chiffres;
            annuaire = null;
            infoAnnuaire.color = UITheme.TexteSecondaire;
            infoAnnuaire.text = "Recherche dans l'annuaire des entreprises…";
            var (data, _, introuvable) = await PapperService.Chercher(chiffres);
            if (infoAnnuaire == null || cherche != chiffres) return;   // fenêtre fermée, ou autre SIRET saisi depuis
            string refus = PappersResume.Refus(chiffres, data, introuvable);
            if (refus != null) { infoAnnuaire.color = UITheme.Erreur; infoAnnuaire.text = refus; return; }
            if (data == null) { infoAnnuaire.text = "Annuaire des entreprises injoignable : le SIRET n'a pas pu être vérifié."; return; }
            annuaire = data;
            infoAnnuaire.text = PappersResume.Description(data);
            Proposer(data.nom_complet);
        }
        siret.onValueChanged.AddListener(v =>
        {
            string chiffres = new string((v ?? "").Where(char.IsDigit).ToArray());
            if (chiffres.Length == 14 && chiffres != cherche) Rechercher(chiffres);
            else if (chiffres.Length != 14) { cherche = null; annuaire = null; infoAnnuaire.text = ""; }
        });
        Type(true);

        var pied = Pied(carte.transform);
        var retourBtn = Bouton(pied.transform, "Retour", false);   // revue visuelle (V-46) : à droite, avant l'action, comme les autres fenêtres
        retourBtn.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); retour?.Invoke(email.text); });
        var principal = Bouton(pied.transform, "Recevoir le code", true);
        var libelle = principal.GetComponentInChildren<TMP_Text>(true);
        var zones = new Zones();
        foreach (var (n, c) in new[]
        {
            (RegleInscription.ChampSiret, siret), (RegleInscription.ChampPrenom, prenom), (RegleInscription.ChampNom, nom),
            (RegleInscription.ChampAdresse, adresse), (RegleInscription.ChampEntreprise, entreprise), (RegleInscription.ChampMonNom, monNom),
            (RegleMotDePasse.ChampEmail, email), (RegleMotDePasse.ChampMdp, mdp), (RegleMotDePasse.ChampConfirmation, mdp2),
            (RegleMotDePasse.ChampCode, code),
        })
            zones.Ajouter(n, c);

        string Manque(out string[] champs) => RegleInscription.Refus(societe, siret.text, entreprise.text, prenom.text, nom.text,
                                                                     adresse.text, monNom.text, email.text, mdp.text, mdp2.text, out champs);
        async Task<bool> Envoyer()
        {
            string refus = Manque(out var champs);
            if (refus == null && societe)   // société fermée ou introuvable : refusée avant d'envoyer un code
            {
                var (data, _, introuvable) = await PapperService.Chercher(new string(siret.text.Where(char.IsDigit).ToArray()));
                refus = PappersResume.Refus(siret.text, data, introuvable);
                if (refus == null && data != null) annuaire = data;
                if (refus == null && await SessionCloud.SiretDejaSurCipl(siret.text))   // AO8 : avant le code
                    refus = RegleInscription.Motif(new RegleInscription.Resultat { refus = "deja_sur_cipl" });
                champs = new[] { RegleInscription.ChampSiret };
            }
            // Retour du 25/10 : une adresse déjà membre d'un groupe est refusée avant l'envoi du code.
            if (refus == null && await SessionCloud.AdresseDejaMembre(email.text))
            {
                refus = RegleInscription.Motif(new RegleInscription.Resultat { refus = "deja_membre" });
                champs = new[] { RegleMotDePasse.ChampEmail };
            }
            if (refus == null) { champs = null; refus = await SessionCloud.DemanderCodeInscription(email.text); }
            if (refus != null) { Refuser(zones, refus, champs); return false; }
            zones.Montrer(null);
            aide.text = $"Un code vient de partir à {email.text.Trim()}. Il est valable 1 heure.";
            return true;
        }

        bool envoye = false, enCours = false;
        async void Valider()
        {
            if (enCours) return;
            enCours = true; principal.interactable = false;
            try
            {
                if (!envoye)
                {
                    if (!await Envoyer()) return;
                    envoye = true;
                    email.interactable = false;   // le code vaut pour cette adresse
                    foreach (var g in second) g.SetActive(true);
                    libelle.text = "Créer mon compte";
                    UIFactory.LargeurDuTexte(principal);
                    code.Select();
                    return;
                }
                string qui = societe ? monNom.text.Trim() : $"{prenom.text.Trim()} {nom.text.Trim()}";
                string refus = Manque(out var champs) ?? RegleMotDePasse.RefusCode(code.text, mdp.text, mdp2.text, out champs);
                if (refus == null)
                    (refus, champs) = await SessionCloud.Inscrire(email.text, code.text, mdp.text, societe ? "societe" : "particulier",
                        entreprise.text.Trim(), societe ? siret.text : "", qui,
                        RegleInscription.Reglages(societe, entreprise.text, siret.text, annuaire, qui, adresse.text, email.text));
                if (refus != null) { Refuser(zones, refus, champs); return; }
                mdp.text = mdp2.text = "";
                UnityEngine.Object.Destroy(voile.gameObject);
                UndoToast.Instance?.ShowInfo($"Bienvenue sur {Marque.Nom} : « {entreprise.text.Trim()} » est créée, essai gratuit de 14 jours.");
                reussi?.Invoke();
            }
            finally { enCours = false; if (principal != null) principal.interactable = true; }
        }
        principal.onClick.AddListener(Valider);
        renvoyer.onClick.AddListener(async () =>
        {
            if (enCours) return;
            enCours = true;
            try { if (await Envoyer()) UndoToast.Instance?.ShowInfo("Un nouveau code vient de partir."); }
            finally { enCours = false; }
        });
        siret.Select();
    }

    /// Revue 16c (D3-09) : seulement le code, pour un compte déjà connecté (code refusé au premier essai, ou seconde
    /// invitation) : avant, il fallait se déconnecter et passer par la fenêtre d'inscription, qui demandait un mot de
    /// passe « nouveau » et refusait le compte existant. `fait(nom)` après l'acceptation.
    static void AfficherCode(Canvas canvas, Action<string> fait)
    {
        var (voile, carte) = Fenetre(canvas, "Code d'invitation", 420, true);
        var corps = UIFactory.VBox(carte.transform, 12, 18, 18, 16, 6, "Corps");
        UIFactory.Text(corps.transform, "Saisissez le code reçu par e-mail. L'invitation doit être adressée à l'adresse de ce compte.",
                       UITheme.Role.Aide, UITheme.TexteSecondaire);
        var code = DepartPanel.Champ(corps.transform, "Code d'invitation", "K7F2-9QXD", 1f);
        var pied = Pied(carte.transform);
        var annuler = Bouton(pied.transform, "Annuler", false);
        annuler.onClick.AddListener(() => UnityEngine.Object.Destroy(voile.gameObject));
        var rejoindre = Bouton(pied.transform, "Rejoindre", true);
        var zones = new Zones();
        zones.Ajouter(RegleMotDePasse.ChampCode, code);
        bool enCours = false;
        async void Essayer()
        {
            if (enCours) return;
            if (string.IsNullOrWhiteSpace(code.text)) { Refuser(zones, "Saisissez le code de l'invitation.", new[] { RegleMotDePasse.ChampCode }); return; }
            enCours = true; rejoindre.interactable = false;
            try
            {
                var res = await UtilisateursCloud.Accepter(code.text.Trim());
                if (res?.ok != true)
                {
                    Refuser(zones, UtilisateursCloud.Motif(res), res?.refus == "code" || res?.refus == "expire" ? new[] { RegleMotDePasse.ChampCode } : null);
                    return;
                }
                UnityEngine.Object.Destroy(voile.gameObject);
                UndoToast.Instance?.ShowInfo(string.IsNullOrEmpty(res.nom) ? "Invitation acceptée." : $"Bienvenue dans {res.nom}.");
                fait?.Invoke(res.nom);
            }
            finally { enCours = false; if (rejoindre != null) rejoindre.interactable = true; }
        }
        rejoindre.onClick.AddListener(Essayer);
        code.onSubmit.AddListener(_ => Essayer());
        code.Select();
    }

    /// BH3 (02/11) : un voile « Ouverture de … » le temps des lectures d'une entreprise : rien de l'ancienne n'est
    /// cliquable (une sauvegarde faite là partait sous la nouvelle), et on ne voit pas l'écran se vider. Rendu à l'appelant, qui le détruit.
    public static RectTransform Attente(Canvas canvas, string titre)
    {
        var (voile, carte) = Fenetre(canvas, titre, 380, true);   // opaque : on ne voit pas l'accueil se vider derrière
        var corps = UIFactory.VBox(carte.transform, 8, 18, 18, 14, 14, "Corps");
        UIFactory.Text(corps.transform, "Lecture des données sur le cloud…", UITheme.Role.Aide, UITheme.TexteSecondaire);
        return voile;
    }

    /// Revue 17 (D9-01, lot E ; maquette validée le 16/11) : la barre d'avancement de l'installation des fiches, dans le voile
    /// d'Attente : « Chargement des fiches : <bâtiment> », puis une barre et « 3 / 7 ». Null sans voile ; sans effet une fois le
    /// voile détruit.
    public static Action<int, int, string> Avancement(RectTransform voile)
    {
        var corps = voile != null ? voile.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == "Corps") : null;
        if (corps == null) return null;
        TMP_Text texte = corps.GetComponentInChildren<TMP_Text>(true);
        RectTransform plein = null;
        TMP_Text compte = null;
        return (fait, total, nom) =>
        {
            if (corps == null) return;
            if (plein == null)
            {
                var ligne = UIFactory.HBox(corps, 10, false, "Avancement");
                var fond = UIFactory.Panel("Barre", ligne.transform, UITheme.Bordure);
                UIFactory.LE(fond.gameObject, minH: 12, prefH: 12, flexW: 1);
                plein = UIFactory.Panel("Plein", fond.transform, UITheme.Primaire).rectTransform;
                plein.anchorMin = Vector2.zero;
                plein.pivot = new Vector2(0f, 0.5f);
                compte = UIFactory.Text(ligne.transform, "", UITheme.Role.Aide, UITheme.TexteSecondaire, false, TextAlignmentOptions.Right);
                UIFactory.LE(compte.gameObject, minW: 70, prefW: 70);
            }
            plein.anchorMax = new Vector2(total > 0 ? Mathf.Clamp01((float)fait / total) : 1f, 1f);
            plein.offsetMin = plein.offsetMax = Vector2.zero;
            compte.text = $"{fait} / {total}";
            if (texte != null) texte.text = nom != null ? $"Chargement des fiches : {nom}" : "Chargement des fiches…";
        };
    }

    // ── 2. Choisir l'entreprise ────────────────────────────────────────────────

    /// L'entreprise choisie, ou null si « Se déconnecter ».
    public static Task<EntrepriseCloud> Choisir(Canvas canvas, IList<EntrepriseCloud> liste, string connecte)
    {
        var fin = new TaskCompletionSource<EntrepriseCloud>();
        var (voile, carte) = Fenetre(canvas, "Choisir l'entreprise", 460, true);
        var corps = UIFactory.VBox(carte.transform, 8, 18, 18, 14, 6, "Corps");
        UIFactory.Text(corps.transform, "Connecté(e) : " + connecte, UITheme.Role.Aide, UITheme.TexteSecondaire);

        if (liste.Count == 0)
            UIFactory.Text(corps.transform, "Vous n'avez accès à aucune entreprise sur le cloud. " +
                           "Demandez une invitation à son administrateur.", UITheme.Role.Donnee, UITheme.TextePrincipal);

        foreach (var e in liste)
        {
            var choix = e;
            var b = UIFactory.Button(corps.transform, "", UITheme.Carte, UITheme.TextePrincipal, 44, UITheme.Role.Donnee, false);
            UIFactory.Border(b.gameObject);
            var t = b.GetComponentInChildren<TMP_Text>(true);
            t.alignment = TextAlignmentOptions.Left;
            t.text = $"{e.nom}   <color=#5F5E5A>{(e.EstAdmin ? "Admin" : "Utilisateur")} · {e.nb_batiments} bâtiment(s) ›</color>";
            b.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); fin.TrySetResult(choix); });
        }

        var pied = UIFactory.HBox(carte.transform, 8, false, "Pied");
        pied.padding = new RectOffset(18, 18, 6, 16);
        if (liste.Count == 0)
        {
            // Revue 16c (D3-09) : un compte sans entreprise saisit son code d'ici ; la liste est relue, la fenêtre refaite.
            var inv = Bouton(pied.transform, "J'ai reçu une invitation", true);
            inv.onClick.AddListener(() => AfficherCode(canvas, async nom =>
            {
                var (relue, _) = await DonneesCloud.MesEntreprises();
                UnityEngine.Object.Destroy(voile.gameObject);
                fin.TrySetResult(await Choisir(canvas, relue ?? liste, connecte));
            }));
        }
        var deco = Bouton(pied.transform, "Se déconnecter", false);
        deco.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); fin.TrySetResult(null); });
        return fin.Task;
    }

    // ── 3. Import des entreprises de ce PC ─────────────────────────────────────

    /// `importer(source, etat, progression)` fait l'envoi et renvoie null ou le motif d'échec.
    /// Rend la main après l'import, ou sur « Plus tard ».
    public static Task Import(Canvas canvas, IList<(ImportLocal.Source source, ImportLocal.Etat etat)> sources,
                              Func<ImportLocal.Source, ImportLocal.Etat, Action<string>, Task<string>> importer)
    {
        var fin = new TaskCompletionSource<bool>();
        var (voile, carte) = Fenetre(canvas, "Bienvenue sur " + Marque.Nom + " en ligne", 520, true);
        var corps = UIFactory.VBox(carte.transform, 10, 18, 18, 14, 6, "Corps");

        bool reprise = sources.Any(s => s.etat == ImportLocal.Etat.AReprendre);
        UIFactory.Text(corps.transform, reprise
            ? "Un import n'est pas allé au bout. Reprenez-le : ce qui est déjà envoyé n'est pas doublé."
            : "Vous n'avez encore aucune entreprise sur le cloud. Ces entreprises ont été trouvées sur ce PC :",
            UITheme.Role.Donnee, UITheme.TextePrincipal);

        var cases = new List<(Toggle t, ImportLocal.Source s, ImportLocal.Etat e)>();
        foreach (var (s, e) in sources)
        {
            string detail = $"{s.Nom} — {s.NbBatiments} bâtiment(s), {s.NbLocataires} locataire(s)";
            if (e == ImportLocal.Etat.AReprendre) detail += " (import à reprendre)";
            if (e == ImportLocal.Etat.DejaSurLeCloud) detail += " (déjà sur le cloud : demandez une invitation)";
            var t = UIFactory.Toggle(corps.transform, detail, e == ImportLocal.Etat.AReprendre);
            t.interactable = e != ImportLocal.Etat.DejaSurLeCloud;
            cases.Add((t, s, e));
        }

        UIFactory.Text(corps.transform, "Chaque entreprise cochée est créée sur le cloud sous le même nom, avec ses bâtiments " +
                       "et locataires. Vos fichiers sur ce PC ne sont que lus (seul un petit fichier repère est ajouté). " +
                       "Les documents (PDF, photos) restent sur ce PC.", UITheme.Role.Aide, UITheme.TexteSecondaire);
        var etat = UIFactory.Text(corps.transform, "", UITheme.Role.Donnee, UITheme.Primaire, true);

        var pied = Pied(carte.transform);
        var plusTard = Bouton(pied.transform, "Plus tard", false);
        var importerBtn = Bouton(pied.transform, "Importer", true);
        plusTard.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); fin.TrySetResult(false); });

        importerBtn.onClick.AddListener(async () =>
        {
            var choisies = cases.Where(c => c.t.isOn && c.t.interactable).ToList();
            if (choisies.Count == 0) { ConfirmDialog.Erreur("Cochez au moins une entreprise à importer."); return; }
            importerBtn.interactable = plusTard.interactable = false;
            foreach (var c in choisies)
            {
                string refus = await importer(c.s, c.e, msg => etat.text = msg);
                if (refus != null)
                {
                    ConfirmDialog.Erreur($"Import de « {c.s.Nom} » interrompu : {refus}\nRelancez {Marque.Nom} pour le reprendre.");
                    break;
                }
            }
            UnityEngine.Object.Destroy(voile.gameObject);
            fin.TrySetResult(true);
        });
        return fin.Task;
    }

    // ── Nom affiché (étape 4a) ─────────────────────────────────────────────────

    /// « Votre nom (affiché à vos collègues) » ; renvoie le nom saisi, ou "" si l'on passe.
    public static Task<string> DemanderNom(Canvas canvas)
    {
        var fin = new TaskCompletionSource<string>();
        var (voile, carte) = Fenetre(canvas, "Votre nom", 420, false);
        var corps = UIFactory.VBox(carte.transform, 10, 18, 18, 14, 6, "Corps");
        var nom = DepartPanel.Champ(corps.transform, "Votre nom (affiché à vos collègues)", "Marie Dupont", 1f);
        UIFactory.Text(corps.transform, "Il apparaît dans « En cours de modification par… ». Sans nom, c'est votre e-mail qui s'affiche.",
                       UITheme.Role.Aide, UITheme.TexteSecondaire);
        var pied = Pied(carte.transform);
        var passer = Bouton(pied.transform, "Plus tard", false);
        var ok = Bouton(pied.transform, "Enregistrer", true);
        passer.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); fin.TrySetResult(""); });
        ok.onClick.AddListener(() =>
        {
            if (string.IsNullOrWhiteSpace(nom.text)) { ConfirmDialog.Erreur("Saisissez votre nom, ou choisissez « Plus tard »."); return; }
            UnityEngine.Object.Destroy(voile.gameObject);
            fin.TrySetResult(nom.text.Trim());
        });
        nom.Select();
        return fin.Task;
    }

    // ── Drive partagé introuvable sur ce PC (étape 6b, maquette validée le 14/10) ─

    public enum ChoixDossier { Rechercher, Choisir, Continuer }

    /// `refus` : motif du dernier « Choisir le dossier… » refusé, affiché en rouge (null : rien).
    public static Task<ChoixDossier> DossierIntrouvable(Canvas canvas, string nomEntreprise, string refus)
    {
        var fin = new TaskCompletionSource<ChoixDossier>();
        var (voile, carte) = Fenetre(canvas, $"Documents de {nomEntreprise}", 520, false);
        var corps = UIFactory.VBox(carte.transform, 8, 18, 18, 14, 6, "Corps");
        UIFactory.Text(corps.transform, "L'admin range les documents dans un Drive partagé, mais " + Marque.Nom + " ne le trouve pas sur cet ordinateur.",
                       UITheme.Role.Donnee, UITheme.TextePrincipal);
        UIFactory.Text(corps.transform, "Ouvrez ce Drive dans votre navigateur et cliquez sur « Synchroniser », puis « Rechercher à nouveau ».",
                       UITheme.Role.Aide, UITheme.TexteSecondaire);
        if (!string.IsNullOrEmpty(refus))
            UIFactory.Text(corps.transform, refus, UITheme.Role.Aide, new Color32(0xA3, 0x2D, 0x2D, 0xFF));
        var pied = Pied(carte.transform);
        var continuer = Bouton(pied.transform, "Continuer sans le dossier", false);
        var choisir = Bouton(pied.transform, "Choisir le dossier…", false);
        var rechercher = Bouton(pied.transform, "Rechercher à nouveau", true);
        void Repondre(ChoixDossier c) { UnityEngine.Object.Destroy(voile.gameObject); fin.TrySetResult(c); }
        continuer.onClick.AddListener(() => Repondre(ChoixDossier.Continuer));
        choisir.onClick.AddListener(() => Repondre(ChoixDossier.Choisir));
        rechercher.onClick.AddListener(() => Repondre(ChoixDossier.Rechercher));
        return fin.Task;
    }

    /// Revue 17 (D2-12, lot D) : mode « Sur chaque PC », le dossier retenu sur cet ordinateur manque (disque externe, lecteur réseau).
    /// Vrai : « Réessayer » ; faux : « Utiliser Documents\CIPL » (l'appelant ne retient le nouveau dossier que sur ce choix).
    /// `dernierEssai` (retour de BW18, 14/11) : l'heure du dernier « Réessayer » : la fenêtre revenait identique, on ne voyait pas
    /// que le clic avait été pris.
    public static Task<bool> DossierLocalIntrouvable(Canvas canvas, string nomEntreprise, string chemin, DateTime? dernierEssai = null)
    {
        var fin = new TaskCompletionSource<bool>();
        var (voile, carte) = Fenetre(canvas, $"Documents de {nomEntreprise}", 520, false);
        var corps = UIFactory.VBox(carte.transform, 8, 18, 18, 14, 6, "Corps");
        UIFactory.Text(corps.transform, $"Le dossier des documents ({chemin}) est introuvable.", UITheme.Role.Donnee, UITheme.TextePrincipal);
        if (TexteToujoursIntrouvable(dernierEssai) is string essai)
            UIFactory.Text(corps.transform, essai, UITheme.Role.Donnee, UITheme.Erreur);
        UIFactory.Text(corps.transform, "S'il est sur un disque externe ou un lecteur réseau, rebranchez-le, puis « Réessayer ». " +
                       "« Utiliser Documents\\" + Marque.DossierDocuments + " » : les documents sont téléchargés de nouveau depuis le cloud dans Documents\\" + Marque.DossierDocuments + ", " +
                       "et l'ancien dossier n'est plus utilisé.", UITheme.Role.Aide, UITheme.TexteSecondaire);
        var pied = Pied(carte.transform);
        var utiliser = Bouton(pied.transform, "Utiliser Documents\\" + Marque.DossierDocuments, false);
        var reessayer = Bouton(pied.transform, "Réessayer", true);
        void Repondre(bool r) { UnityEngine.Object.Destroy(voile.gameObject); fin.TrySetResult(r); }
        utiliser.onClick.AddListener(() => Repondre(false));
        reessayer.onClick.AddListener(() => Repondre(true));
        return fin.Task;
    }

    /// La ligne rouge après un « Réessayer » sans effet, ou null au premier affichage. Pur : testé (LotDDemarrageTests).
    public static string TexteToujoursIntrouvable(DateTime? dernierEssai)
        => dernierEssai.HasValue ? $"Toujours introuvable (essai à {dernierEssai.Value:HH:mm:ss})." : null;

    // ── « Toujours là ? » (étape 4b, maquette 3 du 09/10) ──────────────────────

    /// Modale ambre ; le gardien des verrous réécrit le texte chaque seconde (compte à rebours).
    public static (GameObject voile, TMP_Text texte) ToujoursLa(Canvas canvas, Action continuer, Action liberer)
    {
        var (voile, carte) = Fenetre(canvas, "Toujours là ?", 480, false, new Color32(0xBA, 0x75, 0x17, 0xFF));
        var corps = UIFactory.VBox(carte.transform, 10, 18, 18, 14, 6, "Corps");
        var texte = UIFactory.Text(corps.transform, "", UITheme.Role.Donnee, UITheme.TextePrincipal);
        var pied = Pied(carte.transform);
        var lib = Bouton(pied.transform, "Annuler et libérer", false);
        var cont = Bouton(pied.transform, "Continuer", true);
        lib.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); liberer(); });
        cont.onClick.AddListener(() => { UnityEngine.Object.Destroy(voile.gameObject); continuer(); });
        return (voile.gameObject, texte);
    }

    /// « Vous modifiez Volteo sans activité depuis 15 min. … Sans réponse dans 1:45, … »
    public static string TexteToujoursLa(IList<string> fiches, string restant)
    {
        bool une = fiches.Count <= 1;
        return $"Vous modifiez {string.Join(", ", fiches)} sans activité depuis {(int)RegleVerrou.Inactivite.TotalMinutes} min. "
             + $"Les autres ne peuvent pas modifier {(une ? "cette fiche" : "ces fiches")}. "
             + $"Sans réponse dans {restant}, vos saisies non enregistrées seront annulées et "
             + (une ? "la fiche libérée." : "les fiches libérées.");
    }

    // ── 4. Menu compte et pastille ─────────────────────────────────────────────

    public static void MenuCompte(Canvas canvas, Action changer, Action deconnecter)
    {
        var (voile, carte) = Fenetre(canvas, "Compte", 380, false);
        var corps = UIFactory.VBox(carte.transform, 6, 18, 18, 14, 6, "Corps");
        UIFactory.Text(corps.transform, SessionCloud.Session?.user?.email ?? "Non connecté(e)", UITheme.Role.Donnee, UITheme.TextePrincipal, true);
        UIFactory.Text(corps.transform, SessionCloud.Entreprise != null
            ? $"{SessionCloud.Entreprise.nom} · {(SessionCloud.Entreprise.EstAdmin ? "Admin" : "Utilisateur")}" : "",
            UITheme.Role.Aide, UITheme.TexteSecondaire);
        // Étape 12 : la même fenêtre que « Mot de passe oublié », sur l'adresse du compte.
        Lien(corps.transform, "Changer mon mot de passe").onClick.AddListener(() =>
        {
            UnityEngine.Object.Destroy(voile.gameObject);
            AfficherMotDePasse(canvas, SessionCloud.Session?.user?.email, true, null, null);
        });
        // Étape 13b.
        Lien(corps.transform, "Revoir la visite guidée").onClick.AddListener(() =>
        {
            UnityEngine.Object.Destroy(voile.gameObject);
            VisiteGuidee.Lancer();
        });
        // Retour du 25/10 : la carte masquée revient d'ici (sinon, plus moyen de la retrouver).
        if (SessionCloud.Retenu.cipl_premiers_pas_masques)
            Lien(corps.transform, "Réafficher les premiers pas").onClick.AddListener(() =>
            {
                UnityEngine.Object.Destroy(voile.gameObject);
                SessionCloud.Retenir(SessionCloud.PremiersPasMasques, false);
                GeneralMenuPanel.Instance?.Refresh();
            });
        // Revue 16c (D3-09) : rejoindre une entreprise de plus (seconde invitation) sans passer par l'écran de connexion.
        Lien(corps.transform, "J'ai reçu une invitation").onClick.AddListener(() =>
        {
            UnityEngine.Object.Destroy(voile.gameObject);
            AfficherCode(canvas, _ => FermetureGuard.ConfirmerPerteSaisies("Changer d'entreprise", changer));
        });
        LiensConditions(corps.transform);   // étape 17
        // Étape 15 (maquette 4 du 26/10) : la version installée, pour le support et les mises à jour.
        // Revue visuelle du 16/11 (V-11) : après les liens (elle était posée entre deux d'entre eux).
        UIFactory.Text(corps.transform, Marque.Nom + " version " + Application.version, UITheme.Role.Aide, UITheme.TexteSecondaire);

        var pied = UIFactory.HBox(carte.transform, 8, false, "Pied");
        pied.padding = new RectOffset(18, 18, 6, 16);
        // Revue visuelle du 16/11 (V-09 ; décision du 16/11) : le bouton mis en avant était « Se déconnecter ».
        var deco = Bouton(pied.transform, "Se déconnecter", false);
        UIFactory.LE(UIFactory.Rect("Espace", pied.transform).gameObject, flexW: 1);
        var chg = Bouton(pied.transform, "Changer d'entreprise", false);
        var fermer = Bouton(pied.transform, "Fermer", true);
        Action fermerVoile = () => UnityEngine.Object.Destroy(voile.gameObject);
        fermer.onClick.AddListener(() => fermerVoile());
        // Revue 16c (D3-03) : une fiche en cours de modification serait fermée sans un mot (CONCEPTION §13 : FermetureGuard,
        // comme Quitter). Le menu se ferme d'abord : la confirmation s'affiche par-dessus l'écran, pas sous le voile.
        chg.onClick.AddListener(() => { fermerVoile(); FermetureGuard.ConfirmerPerteSaisies("Changer d'entreprise", changer); });
        deco.onClick.AddListener(() => { fermerVoile(); FermetureGuard.ConfirmerPerteSaisies("Se déconnecter", deconnecter); });
    }

    // ── 4 bis. Conditions générales (étape 17, décision du 03/12/2026 : « Une fenêtre à l'ouverture ») ──

    /// Les deux textes, sur le site : écran de connexion et menu Compte. Rien tant qu'ils ne sont pas en ligne.
    static void LiensConditions(Transform parent)
    {
        if (!Marque.ConditionsPubliees) return;
        Lien(parent, "Conditions générales").onClick.AddListener(() => Application.OpenURL(Marque.AdresseConditions));
        Lien(parent, "Politique de confidentialité").onClick.AddListener(() => Application.OpenURL(Marque.AdresseConfidentialite));
    }

    /// Après la connexion, avant le choix de l'entreprise : lire et accepter les deux textes pour utiliser l'application.
    /// Vrai : acceptés ; faux : « Se déconnecter ». « Continuer » reste grisé tant que la case n'est pas cochée.
    public static Task<bool> Conditions(Canvas canvas, string adresseConditions, string adresseConfidentialite)
    {
        var fin = new TaskCompletionSource<bool>();
        var (voile, carte) = Fenetre(canvas, Marque.Nom + " — Conditions générales", 480, true);
        var corps = UIFactory.VBox(carte.transform, 10, 18, 18, 14, 6, "Corps");
        UIFactory.Text(corps.transform, "Pour utiliser " + Marque.Nom + ", lisez et acceptez ces deux textes :", UITheme.Role.Donnee, UITheme.TextePrincipal);
        Lien(corps.transform, "Les conditions générales").onClick.AddListener(() => Application.OpenURL(adresseConditions));
        Lien(corps.transform, "La politique de confidentialité").onClick.AddListener(() => Application.OpenURL(adresseConfidentialite));
        var accord = UIFactory.Toggle(corps.transform, "J'ai lu et j'accepte ces deux textes", false);
        var pied = Pied(carte.transform);
        var deconnecter = Bouton(pied.transform, "Se déconnecter", false);
        var continuer = Bouton(pied.transform, "Continuer", true);
        continuer.interactable = false;
        accord.onValueChanged.AddListener(on => continuer.interactable = on);
        void Repondre(bool r) { UnityEngine.Object.Destroy(voile.gameObject); fin.TrySetResult(r); }
        deconnecter.onClick.AddListener(() => Repondre(false));
        continuer.onClick.AddListener(() => Repondre(true));
        return fin.Task;
    }

    // ── 5. Mise à jour obligatoire (étape 15, maquette 3 du 26/10) ─────────────

    /// Fenêtre bloquante : « Quitter CIPL » ou « Mettre à jour ». `afficher` montre l'avancement du
    /// téléchargement dans la fenêtre ; null la remet comme au début (après un échec).
    /// Revue 17 (D8-17, lot D) : `prete` : l'installeur est déjà téléchargé (fermeture refusée par la garde, puis version devenue
    /// obligatoire) : la fenêtre le dit, et « Mettre à jour », qui ne ferait rien, est grisé ; « Quitter CIPL » installe.
    public static (GameObject voile, Action<string> afficher) MiseAJourObligatoire(Canvas canvas, string actuelle, string derniere, Action mettreAJour,
                                                                                   bool prete = false)
    {
        var (voile, carte) = Fenetre(canvas, "Mise à jour nécessaire", 480, false);
        var corps = UIFactory.VBox(carte.transform, 10, 18, 18, 14, 6, "Corps");
        var texte = UIFactory.Text(corps.transform, RegleVersion.TexteFenetre(prete, actuelle, derniere), UITheme.Role.Donnee, UITheme.TextePrincipal);
        var pied = Pied(carte.transform);
        var quitter = Bouton(pied.transform, "Quitter " + Marque.Nom, false);
        var maj = Bouton(pied.transform, "Mettre à jour", true);
        maj.interactable = !prete;
        quitter.onClick.AddListener(Application.Quit);
        // « Quitter CIPL » reste toujours possible (sur Mac, c'est la suite après le lien de téléchargement).
        maj.onClick.AddListener(() => { maj.interactable = false; mettreAJour(); });
        Action<string> afficher = t =>
        {
            texte.text = t ?? RegleVersion.TexteObligatoire(actuelle, derniere);
            if (t == null) maj.interactable = true;
        };
        return (voile.gameObject, afficher);
    }

    static GameObject _pastille;

    /// Pastille discrète en bas à gauche, tant que CIPL est en lecture seule sur le cloud.
    public static void Pastille(Canvas canvas, string texte)
    {
        if (_pastille != null) UnityEngine.Object.Destroy(_pastille);
        _pastille = null;
        if (string.IsNullOrEmpty(texte)) return;
        // Revue 17 (B-11, lot F ; décision du 16/11) : dans la barre d'onglets, à côté de « En ligne : … ». Avant : une pastille
        // flottante en bas à gauche, par-dessus les cartes des bâtiments et, à 125-175 %, la liste « À traiter ».
        var zone = ZoneEtat();
        if (zone == null) return;
        var t = UIFactory.Text(zone, texte, UITheme.Role.Aide, UITheme.PrimaireClair, true, TextAlignmentOptions.Right);
        t.name = "CloudPastille";
        t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Ellipsis;
        UIFactory.LE(t.gameObject, minW: 80, flexW: 0);
        t.transform.SetAsFirstSibling();
        _pastille = t.gameObject;
    }

    /// Revue 17 (B-01 / B-11, lot F) : la zone d'état au bout de la barre d'onglets (entreprise ouverte, « En ligne : … »), créée à
    /// la demande. La barre répartit désormais sa largeur : accueil, recherche, onglets (ce qui reste, 200 au moins), « + » (60),
    /// zone d'état, puis la place de la croix « Quitter ». Avant, ses enfants avaient des largeurs fixes pour 1 920 : dès 125 %,
    /// « + » sortait de l'écran. Null avant l'accueil.
    public static RectTransform ZoneEtat()
    {
        var barre = HorsLigne.BarreOnglets();
        if (barre == null) return null;
        if (barre.Find("Etat") is RectTransform deja) return deja;
        var mm = BatimentManager.Instance.menuManager;
        var h = barre.GetComponent<HorizontalLayoutGroup>();
        if (h != null)
        {
            h.childControlWidth = true; h.childForceExpandWidth = false;
            h.padding = new RectOffset(h.padding.left, 56, h.padding.top, h.padding.bottom);   // la croix « Quitter » est posée par-dessus
        }
        UIFactory.LE(mm.tabScrollRect.gameObject, minW: 200, flexW: 1);
        if (mm.addTabButton != null) UIFactory.LE(mm.addTabButton.gameObject, minW: 60, prefW: 60, flexW: 0);
        var z = UIFactory.HBox(barre, 14, false, "Etat");
        z.padding = new RectOffset(10, 4, 0, 0);
        z.childAlignment = TextAnchor.MiddleRight;
        var zone = (RectTransform)z.transform;
        zone.sizeDelta = new Vector2(0, 50);   // la barre ne commande pas la hauteur de ses enfants
        UIFactory.LE(zone.gameObject, flexW: 0);
        return zone;
    }
}
