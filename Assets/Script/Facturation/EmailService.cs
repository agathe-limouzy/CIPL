using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Threading;

/// Envoi d'emails par SMTP.
///
/// C'est le premier code du projet capable de faire partir quelque chose vers
/// l'extérieur. Deux garanties portées ici, et qui ne doivent pas être contournées
/// par les appelants :
///
///   1. **Rien ne part sans destinataire explicite.** Ce service n'a aucune adresse
///      par défaut, aucun repli sur la fiche du locataire, aucune liste. On lui dit
///      à qui écrire, ou il refuse.
///   2. **Le résultat dit la vérité.** `Succes` n'est vrai que si le serveur a
///      accepté le message. Un échec revient avec son motif, jamais en silence — le
///      suivi de facturation ne doit pouvoir écrire « envoyé » que sur cette base.
///
/// Le mot de passe vient du fichier secrets (hors JSON, hors backup, hors dépôt) et
/// n'est jamais journalisé ni recopié dans un message d'erreur.
///
/// L'envoi tourne sur un thread de fond : un serveur injoignable gèlerait l'éditeur
/// jusqu'au timeout. L'appelant surveille `Termine` depuis une coroutine, puis lit
/// `Succes` / `Erreur` sur le thread principal pour toucher l'UI.
public static class EmailService
{
    /// État d'un envoi en cours. Rempli par le thread de fond, lu par l'appelant.
    public class Envoi
    {
        volatile bool _termine;
        volatile bool _succes;
        string _erreur;

        public bool Termine => _termine;
        public bool Succes => _succes;
        public string Erreur => _erreur ?? "";

        internal void Reussi() { _succes = true; _termine = true; }

        internal void Echoue(string motif)
        {
            _erreur = motif;
            _succes = false;
            _termine = true;

            // Un échec d'envoi n'était visible que dans un message éphémère : s'il
            // passait inaperçu, plus rien n'en gardait trace. La console, elle, reste.
            // Le motif ne contient jamais le mot de passe (voir `Expedier`).
            UnityEngine.Debug.LogError("[EmailService] " + motif);
        }
    }

    /// Vérifie que les réglages permettent un envoi. Renvoie null si tout est en
    /// place, sinon ce qui manque — formulé pour l'utilisatrice, pas pour un log.
    /// Sans argument : les réglages enregistrés. Étape 16 : le test des Réglages passe ce
    /// qui est tapé à l'écran, pas encore enregistré.
    public static string CeQuiManque(SmtpConfig s = null, string motDePasse = null)
    {
        s ??= ReglageService.Current?.smtp;
        if (s == null) return "Les réglages SMTP sont introuvables.";

        // Étape 16a : adresse reliée à Google ou Microsoft, ni serveur ni mot de passe.
        if (Messagerie.Relie(s))
            return string.IsNullOrWhiteSpace(s.fromEmail) ? "L'adresse d'expédition n'est pas renseignée." : null;

        if (string.IsNullOrWhiteSpace(s.host))      return "Le serveur SMTP n'est pas renseigné (Réglages → Intégrations → E-mail).";
        if (s.port <= 0)                            return "Le port SMTP est invalide.";
        if (string.IsNullOrWhiteSpace(s.fromEmail)) return "L'adresse d'expédition n'est pas renseignée.";

        // `System.Net.Mail` ne sait faire que STARTTLS, jamais le SSL implicite du
        // port 465 : l'envoi y échouerait par expiration de délai, sans motif lisible.
        // Toutes les messageries courantes proposent 587, on le dit franchement plutôt
        // que de laisser chercher.
        if (s.port == 465)
            return "Le port 465 (SSL implicite) n'est pas géré. Utilise le port 587, "
                 + "proposé par toutes les messageries courantes (Gmail, Outlook, OVH, Free, Orange).";
        if (string.IsNullOrWhiteSpace(motDePasse ?? ReglageService.GetSmtpPassword()))
            return "Le mot de passe SMTP n'est pas enregistré (Réglages → Intégrations → E-mail).";

        return null;
    }

    /// Lance un envoi en tâche de fond. `destinataire` est obligatoire : aucune
    /// adresse n'est devinée. `piecesJointes` accepte des chemins de fichiers
    /// existants ; un chemin manquant fait échouer l'envoi plutôt que d'expédier un
    /// message amputé de sa facture.
    ///
    /// Renvoie toujours un `Envoi` : en cas de réglage incomplet il revient déjà
    /// terminé et en échec, ce qui évite à l'appelant un second chemin de code.
    public static Envoi Envoyer(string destinataire, string objet, string corps,
                                IEnumerable<string> piecesJointes = null,
                                SmtpConfig reglage = null, string motDePasse = null)
    {
        var envoi = new Envoi();

        if (string.IsNullOrWhiteSpace(destinataire))
        {
            envoi.Echoue("Aucun destinataire : rien n'a été envoyé.");
            return envoi;
        }

        string manque = CeQuiManque(reglage, motDePasse);
        if (manque != null) { envoi.Echoue(manque); return envoi; }

        // Copie des réglages AVANT de quitter le thread principal : `ReglageService`
        // touche à Unity, qui n'est pas accessible depuis un thread de fond.
        var s = reglage ?? ReglageService.Current.smtp;
        string host = s.host, fromEmail = s.fromEmail, fromName = s.fromName;
        int port = s.port;
        bool ssl = s.useStartTls;
        motDePasse ??= ReglageService.GetSmtpPassword();

        // L'identifiant peut différer de l'adresse d'expédition — c'est le cas chez
        // la plupart des fournisseurs dès qu'on envoie depuis un alias.
        string identifiant = string.IsNullOrWhiteSpace(s.username) ? fromEmail : s.username.Trim();

        var fichiers = new List<string>();
        if (piecesJointes != null)
            foreach (var p in piecesJointes)
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                if (!File.Exists(p))
                {
                    envoi.Echoue($"Pièce jointe introuvable : {Path.GetFileName(p)}. Rien n'a été envoyé.");
                    return envoi;
                }
                fichiers.Add(p);
            }

        if (Messagerie.Relie(s))   // étape 16a : par l'API de Google ou de Microsoft
        {
            Messagerie.Envoyer(envoi, s.fournisseur, fromEmail, fromName, destinataire, objet, corps, fichiers);
            return envoi;
        }

        var t = new Thread(() => Expedier(envoi, host, port, ssl, fromEmail, fromName,
                                          identifiant, motDePasse, destinataire, objet, corps, fichiers))
        {
            IsBackground = true   // ne retient pas l'éditeur à la fermeture
        };
        t.Start();

        return envoi;
    }

    static void Expedier(Envoi envoi, string host, int port, bool ssl,
                         string fromEmail, string fromName,
                         string identifiant, string motDePasse,
                         string destinataire, string objet, string corps,
                         List<string> fichiers)
    {
        var pieces = new List<Attachment>();
        try
        {
            using (var message = new MailMessage())
            using (var client = new SmtpClient(host, port))
            {
                message.From = new MailAddress(fromEmail, string.IsNullOrWhiteSpace(fromName) ? fromEmail : fromName);
                message.To.Add(new MailAddress(destinataire));
                message.Subject = objet ?? "";
                message.Body = corps ?? "";
                message.IsBodyHtml = false;

                foreach (var f in fichiers)
                {
                    var a = new Attachment(f);
                    pieces.Add(a);
                    message.Attachments.Add(a);
                }

                client.EnableSsl = ssl;
                client.DeliveryMethod = SmtpDeliveryMethod.Network;
                client.UseDefaultCredentials = false;
                client.Credentials = new NetworkCredential(identifiant, motDePasse);
                client.Timeout = 30000;   // 30 s : au-delà, on rend la main avec un motif

                client.Send(message);
            }
            envoi.Reussi();
        }
        catch (SmtpFailedRecipientException e)
        {
            envoi.Echoue($"Le serveur a refusé le destinataire « {destinataire} » : {e.Message}");
        }
        catch (SmtpException e)
        {
            // `StatusCode` distingue un refus d'authentification d'un serveur
            // injoignable — c'est la première question qu'on se pose en cas d'échec.
            envoi.Echoue(Clair(e, host, port, $"Envoi refusé par le serveur ({e.StatusCode}) : {e.Message}{Cause(e)}"));
        }
        catch (Exception e)
        {
            // Jamais le mot de passe dans le message : il transiterait vers la console
            // et les journaux. `e.Message` de System.Net.Mail ne le contient pas.
            envoi.Echoue(Clair(e, host, port, $"Échec de l'envoi : {e.Message}{Cause(e)}"));
        }
        finally
        {
            foreach (var a in pieces) { try { a.Dispose(); } catch { /* best effort */ } }
        }
    }

    /// Retour du 26/10 (build 1.0.3) : « GeneralFailure : Message could not be sent. » seul ne disait
    /// rien ; la vraie raison (ici, serveur « stmp.gmail.com » introuvable) est dans l'exception intérieure.
    public static string Cause(Exception e)
    {
        var b = e?.GetBaseException();
        return b == null || b == e || string.IsNullOrWhiteSpace(b.Message) ? "" : $" — {b.GetType().Name} : {b.Message}";
    }

    /// Étape 16 : ce qu'il faut vérifier, en clair, puis le message technique. Les
    /// textes des serveurs varient : on lit le code d'abord, quelques mots ensuite.
    public static string Clair(Exception e, string host, int port, string technique)
    {
        var b = e?.GetBaseException();
        var so = b as SocketException;
        int code = e is SmtpException se ? (int)se.StatusCode : 0;
        string tout = $"{e?.Message} {b?.Message}";
        bool Dit(params string[] mots) { foreach (var m in mots) if (tout.Contains(m)) return true; return false; }

        string clair =
              so?.SocketErrorCode == SocketError.HostNotFound || Dit("resolve host")
                ? $"Serveur « {host} » introuvable : vérifiez l'orthographe (Gmail : smtp.gmail.com, Outlook : smtp.office365.com) et la connexion internet."
            : Dit("5.7.139", "SmtpClientAuthentication is disabled")
                ? "Microsoft refuse l'envoi par mot de passe pour cette adresse : reliez-la avec « Se connecter avec Microsoft » (Réglages → Intégrations → E-mail)."
            : code == 534 || code == 535 || Dit("5.7.8", "5.7.3", "5.7.9", "Username and Password not accepted", "Authentication unsuccessful")
                ? "Identifiant ou mot de passe refusé. Gmail et Outlook demandent un mot de passe d'application (créé dans la sécurité du compte), pas le mot de passe habituel."
            : so?.SocketErrorCode == SocketError.TimedOut || so?.SocketErrorCode == SocketError.ConnectionRefused || Dit("timed out")
                ? $"« {host} » ne répond pas sur le port {port} : vérifiez le port (587) et la connexion internet."
            : null;
        return clair == null ? technique : clair + "\nDétail technique : " + technique;
    }

    // ── Message d'accompagnement d'une facture ─────────────────────────────────
    //
    // Modèle par défaut, repris sur la facture (`FactureInfo.emailObjet` / `emailCorps`)
    // et modifiable panneau par panneau. Les variables sont celles du menu « / » :
    // elles sont résolues par le panneau avant l'envoi, comme les textes du document.

    public const string ObjetDefaut = "{societe.nom} — facture {numero}";

    public const string CorpsDefaut =
        "Bonjour,\n\n"
        + "Veuillez trouver ci-joint la facture {numero} concernant {periode}.\n\n"
        + "Cordialement,\n"
        + "{societe.nom}";

    /// Étape 18b : jusqu'au 31/8/2027, l'e-mail avec le PDF d'une facture qui part aussi par la plateforme (loyer ; régularisation
    /// et refacturation depuis la Revue 17, D5-10, lot 13). La facture électronique fait foi, le PDF en est la copie (décisions des 30 et 31/10).
    public const string CopieObjetDefaut = "{societe.nom} — facture {numero} — copie pour information";

    public const string CopieCorpsDefaut =
        "Bonjour,\n\n"
        + "Votre facture {numero} concernant {periode} vous est transmise par notre plateforme agréée de facturation "
        + "électronique : c'est elle qui fait foi. Vous trouverez ci-joint sa copie en PDF, pour information.\n\n"
        + "Cordialement,\n"
        + "{societe.nom}";

    /// Étape 18b : l'e-mail de notification, sans PDF, à partir du 1/9/2027 (les trois factures par la plateforme : lot 13).
    public const string NotifObjetDefaut = "{societe.nom} — facture {numero} transmise";

    public const string NotifCorpsDefaut =
        "Bonjour,\n\n"
        + "Votre facture {numero} de {loyer.ttc} ({periode}, à régler le {echeance}) vous a été transmise par "
        + "notre plateforme agréée de facturation électronique. Vous la trouverez sur votre plateforme de réception.\n\n"
        + "Cordialement,\n"
        + "{societe.nom}";

    /// Le brouillon de rappel d'impayé (FactureRappelService) : {reste} est ce qui reste à payer, {retard} la
    /// phrase de retard des Réglages.
    public const string RappelObjetDefaut = "Rappel — {periode} — échéance dépassée";

    public const string RappelCorpsDefaut =
        "Bonjour,\n\n"
        + "Sauf erreur de notre part, la facture « {periode} » (n° {numero}), d'un montant de {loyer.ttc}, échue le "
        + "{echeance}, n'est pas réglée : il reste {reste} à payer à ce jour.\n\n"
        + "Nous vous remercions de bien vouloir procéder à son règlement dans les meilleurs délais.\n\n"
        + "{retard}\n\n"
        + "Cordialement,\n"
        + "{societe.nom}";

    // ── Modèles des Réglages (décision du 31/10) ────────────────────────────────
    // Réglages › Facturation › Modèles d'e-mail : chaque e-mail a son modèle, repris dans les formulaires et
    // modifiable facture par facture. Une facture n'a son texte à elle que si on l'a changé : sinon elle suit
    // le modèle, même modifié plus tard.

    /// Le texte de la facture s'il lui est propre, sinon le modèle des Réglages, sinon celui d'usine. Un texte
    /// enregistré égal au modèle d'usine (avant les modèles des Réglages, chaque facture gardait son texte)
    /// compte comme « pas de texte à elle ».
    public static string Modele(string propre, string reglage, string usine) =>
        !string.IsNullOrWhiteSpace(propre) && propre.Trim() != usine.Trim() ? propre : FacturePdfService.Texte(reglage, usine);

    public static string ObjetFacture(string propre = null) => Modele(propre, ReglageService.Current?.factureObjet, ObjetDefaut);
    public static string CorpsFacture(string propre = null) => Modele(propre, ReglageService.Current?.factureCorps, CorpsDefaut);
    public static string ObjetCopie(string propre = null) => Modele(propre, ReglageService.Current?.copieObjet, CopieObjetDefaut);
    public static string CorpsCopie(string propre = null) => Modele(propre, ReglageService.Current?.copieCorps, CopieCorpsDefaut);
    public static string ObjetNotif(string propre = null) => Modele(propre, ReglageService.Current?.notifObjet, NotifObjetDefaut);
    public static string CorpsNotif(string propre = null) => Modele(propre, ReglageService.Current?.notifCorps, NotifCorpsDefaut);

    /// À l'enregistrement d'une facture : vide si le texte est celui du modèle, qu'il continuera de suivre.
    public static string AGarder(string texte, string modele) => (texte ?? "").Trim() == (modele ?? "").Trim() ? "" : texte;

    // ── Revue 17 (D5-10, lot 13) : une seule règle du mode de l'e-mail pour le loyer, la régularisation et la refacturation ──
    // Facture qui part par la plateforme : avant le 1/9/2027, l'e-mail « copie » avec le PDF ; après, la notification sans PDF
    // (décisions des 30 et 31/10). Sinon l'e-mail de facture. Avant, régul et refac partaient toujours avec l'e-mail de facture
    // (limite du 02/11) : le locataire recevait deux originaux du même numéro.

    /// Le texte (objet, corps) du mode : celui propre à la facture `f` dans la paire de ce mode, sinon le modèle des Réglages, sinon l'usine.
    public static (string objet, string corps) Modeles(FactureInfo f, bool parPlateforme, bool notification) =>
        parPlateforme && notification ? (ObjetNotif(f?.notifObjet), CorpsNotif(f?.notifCorps))
        : parPlateforme ? (ObjetCopie(f?.copieObjet), CorpsCopie(f?.copieCorps))
        : (ObjetFacture(f?.emailObjet), CorpsFacture(f?.emailCorps));

    /// À l'enregistrement, et quand le mode change sous un texte retouché : le texte du formulaire va dans la paire du mode AFFICHÉ
    /// (vide s'il suit le modèle, AGarder). Un e-mail de facture personnalisé ne devient pas la « copie » du type.
    public static void Garder(FactureInfo f, bool parPlateforme, bool notification, string objet, string corps)
    {
        if (f == null) return;
        var (mo, mc) = Modeles(null, parPlateforme, notification);
        if (parPlateforme && notification) { f.notifObjet = AGarder(objet, mo); f.notifCorps = AGarder(corps, mc); }
        else if (parPlateforme) { f.copieObjet = AGarder(objet, mo); f.copieCorps = AGarder(corps, mc); }
        else { f.emailObjet = AGarder(objet, mo); f.emailCorps = AGarder(corps, mc); }
    }

    /// Ce qui part par e-mail avec le PDF : le texte du formulaire quand il est affiché dans le vrai mode (`modeAffiche` ; vide : le modèle
    /// des Réglages), sinon le texte du vrai mode (Modeles) : une facture ouverte en « copie » qui ne part finalement pas par la plateforme,
    /// ou l'inverse (état de Super PDP relu entre l'ouverture et l'envoi). La règle « copieFausse » du loyer, dans les deux sens.
    public static (string objet, string corps) TexteEnvoi(FactureInfo f, bool parPlateforme, bool modeAffiche, string objet, string corps)
    {
        var m = Modeles(modeAffiche ? null : f, parPlateforme, false);
        return modeAffiche ? (FacturePdfService.Texte(objet, m.objet), FacturePdfService.Texte(corps, m.corps)) : m;
    }

    /// L'aide sous les champs de l'e-mail, selon le mode affiché.
    public static string Aide(bool parPlateforme, bool notification) =>
        "« / » ouvre la liste des variables. "
        + (parPlateforme && notification ? "E-mail de notification, sans pièce jointe : la facture part par la plateforme."
           : parPlateforme ? "La facture part aussi par la plateforme : cet e-mail en joint la copie PDF."
           : "La facture est jointe en PDF automatiquement.")
        + " Modèle : Réglages › Modèles d'e-mail.";

    /// Un avoir ne se règle pas : pour un total négatif, la notification perd son « , à régler le {echeance} » (texte d'usine, ou modèle
    /// des Réglages qui l'a gardé) ; une facture le garde. Lu par FactureElectronique.Notifier.
    public static string CorpsNotif(string propre, bool avoir) =>
        avoir ? CorpsNotif(propre).Replace(", à régler le {echeance}", "") : CorpsNotif(propre);

    /// Objet et corps du message de test. Volontairement explicites : s'il arrive
    /// dans une vraie boîte, il doit se lire comme un test et pas comme une facture.
    public const string TestObjet = Marque.Nom + " — test d'envoi";

    public static string TestCorps() =>
        "Ceci est un message de test envoyé depuis " + Marque.Nom + " pour vérifier les réglages SMTP.\n"
        + "Aucune facture n'y est jointe et aucun locataire ne l'a reçu.\n\n"
        + $"Envoyé le {DateTime.Now:dd/MM/yyyy à HH:mm}.";
}
