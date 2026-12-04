using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

/// Étape 9b : les utilisateurs de l'entreprise (décisions du 11/10 et du 19/10). L'admin invite
/// par e-mail avec un code (parti du SMTP de l'entreprise), change le rôle et les entreprises
/// accessibles, retire quelqu'un. Une licence compte chaque membre et chaque invitation en cours.
public static class UtilisateursCloud
{
    /// Licences par entreprise (décision du 23/10) : celles qu'elle a, celles qu'elle utilise
    /// (personnes qui y ont accès + invitations en cours qui la comprennent).
    [Serializable] public class Entreprise { public string id, nom; public int licences_max, licences_utilisees; }
    [Serializable] public class Membre { public string user_id, nom, email, role; public string[] entreprises; public bool en_ligne, moi; }
    [Serializable] public class Invitation { public string id, email, role, expire_le; public string[] entreprises; }
    [Serializable] public class Annuaire { public Entreprise[] entreprises; public Membre[] membres; public Invitation[] invitations; }
    [Serializable] public class Resultat { public bool ok; public string refus, id, nom, erreur; public int utilisees, max; }

    // ── Sans réseau (testé en EditMode) ────────────────────────────────────────

    /// Sans 0, O, 1 ni I : un code qui se lit au téléphone sans erreur.
    const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    /// « K7F2-9QXD » : 8 caractères tirés au hasard (32⁸ possibilités).
    public static string NouveauCode()
    {
        var octets = new byte[8];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(octets);
        var sb = new StringBuilder();
        for (int i = 0; i < 8; i++)
        {
            if (i == 4) sb.Append('-');
            sb.Append(Alphabet[octets[i] % Alphabet.Length]);
        }
        return sb.ToString();
    }

    /// Comme le serveur : majuscules, sans tiret ni espace.
    public static string Normaliser(string code) =>
        new string((code ?? "").ToUpperInvariant().Where(c => (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')).ToArray());

    /// Ce que garde le serveur (jamais le code lui-même).
    public static string Empreinte(string code)
    {
        using (var sha = SHA256.Create())
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(Normaliser(code))).Select(o => o.ToString("x2")));
    }

    public static string Licences(int utilisees, int max) => $"{utilisees} / {max} licence{(max > 1 ? "s" : "")}";

    /// « Démo CIPL · 2 / 3 licences », « SCI Rivoli · 1 / 1 licence · pleine ».
    public static string PastilleLicences(Entreprise e) =>
        $"{e.nom} · {Licences(e.licences_utilisees, e.licences_max)}" + (Libres(e) <= 0 ? " · pleine" : "");

    public static int Libres(Entreprise e) => e.licences_max - e.licences_utilisees;

    /// Demande du 23/11 : « - » sous les licences utilisées : le refus, au centre, au choix de l'abonnement comme pour un abonnement en cours.
    public static string RefusBaisse(Entreprise e) =>
        $"{e.nom} : {e.licences_utilisees} licence{(e.licences_utilisees > 1 ? "s" : "")} utilisée{(e.licences_utilisees > 1 ? "s" : "")}. " +
        $"Retirez quelqu'un de {e.nom} (onglet Utilisateurs) avant de baisser son nombre de licences.";

    /// Demande du 23/11 : « Inviter » alors qu'aucune entreprise n'a de licence libre : le refus, au centre, sans ouvrir un formulaire où
    /// rien ne peut se cocher. Null s'il en reste une (ou si la liste est illisible : le serveur décidera).
    public static string RefusInvitation(System.Collections.Generic.IEnumerable<Entreprise> entreprises, bool essai)
    {
        var ents = (entreprises ?? Enumerable.Empty<Entreprise>()).Where(e => e != null).ToList();
        if (ents.Count == 0 || ents.Any(e => Libres(e) > 0)) return null;
        return essai
            ? $"L'essai gratuit comprend {RegleAbonnement.LicencesEssai} utilisateurs : toutes les licences sont utilisées. " +
              "Abonnez-vous (Réglages › Abonnement) pour inviter d'autres personnes, ou retirez quelqu'un."
            : "Aucune licence libre. Ajoutez une licence (Réglages › Abonnement) ou retirez quelqu'un.";
    }

    /// Case d'une entreprise dans « Inviter » ou « Entreprises de … » : ses licences libres.
    public static string CaseEntreprise(Entreprise e, bool dejaDedans) =>
        dejaDedans ? $"{e.nom} · sa licence"
      : Libres(e) <= 0 ? $"{e.nom} · aucune licence libre"
      : $"{e.nom} · {Libres(e)} licence{(Libres(e) > 1 ? "s" : "")} libre{(Libres(e) > 1 ? "s" : "")}";

    /// « J'ai reçu une invitation » : null si le formulaire est complet, sinon ce qu'il manque.
    public static string VerifierRejoindre(string email, string code, string mdp, string confirmation) =>
        VerifierRejoindre(email, code, mdp, confirmation, out _);

    /// `champs` : les zones en cause (RegleMotDePasse.Champ…), montrées en rouge (retour du 25/10).
    public static string VerifierRejoindre(string email, string code, string mdp, string confirmation, out string[] champs)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains("@"))
        { champs = new[] { RegleMotDePasse.ChampEmail }; return "Saisissez l'adresse e-mail qui a reçu l'invitation."; }
        if (Normaliser(code).Length != 8)
        { champs = new[] { RegleMotDePasse.ChampCode }; return "Le code d'invitation a 8 caractères (par exemple K7F2-9QXD)."; }
        return RegleMotDePasse.Refus(mdp, confirmation, out champs);
    }

    /// Le refus du serveur, en clair.
    public static string Motif(Resultat r)
    {
        switch (r?.refus)
        {
            case "licences": return string.IsNullOrEmpty(r.nom)
                ? $"{r.utilisees} licences sur {r.max} utilisées. Retirez quelqu'un ou augmentez l'abonnement."
                : $"{r.nom} : {r.utilisees} licence{(r.utilisees > 1 ? "s" : "")} sur {r.max} utilisée{(r.utilisees > 1 ? "s" : "")}. " +
                  $"Ajoutez une licence à {r.nom} (Réglages › Abonnement) ou retirez-y quelqu'un.";
            // Revue 17 (D3-10) : elle est membre du groupe ; l'accès à cette entreprise se donne par « Modifier ».
            case "deja_membre": return "Cette personne fait déjà partie du groupe : donnez-lui l'accès à cette entreprise par « Modifier », dans Réglages › Utilisateurs.";
            case "email": return "Cette adresse e-mail n'est pas valide.";
            case "entreprises": return "Choisissez au moins une entreprise.";
            // Revue 17 (D3-15) : le serveur nomme l'entreprise qui resterait sans administrateur y ayant accès.
            case "dernier_admin": return string.IsNullOrEmpty(r.nom) ? "Il faut au moins un administrateur."
                : $"« {r.nom} » n'aurait plus d'administrateur y ayant accès : donnez d'abord l'accès à un autre administrateur.";
            case "membre": return "Cette personne ne fait pas partie du groupe.";   // Revue 17 (D1-14)
            case "soi_meme": return "Vous ne pouvez pas changer votre propre accès : demandez à un autre administrateur.";
            case "code": return "Ce code ne correspond à aucune invitation pour cette adresse e-mail.";
            case "expire": return "Cette invitation a expiré : demandez-en une nouvelle à l'administrateur.";
            case null: return "Réponse du serveur illisible.";
            default: return string.IsNullOrEmpty(r.erreur) ? "Refusé : " + r.refus : r.erreur;
        }
    }

    // Modèle des Réglages › Facturation › Modèles d'e-mail (décision du 31/10). Ses variables à lui :
    // {invitant}, {entreprise}, {code}, {expire}, {lien.windows}, et {mac} (la ligne du lien Mac, retirée tant
    // que la version Mac n'est pas publiée, étape 15b).
    public const string InvitationObjetDefaut = "Invitation à rejoindre {entreprise} sur " + Marque.Nom;

    public const string InvitationCorpsDefaut =
        "Bonjour,\n\n" +
        "{invitant} vous invite à rejoindre {entreprise} sur " + Marque.Nom + ", l'application de gestion locative.\n\n" +
        "Votre code d'invitation : {code}\n" +
        "Il est valable jusqu'au {expire}.\n\n" +
        "Pour rejoindre l'entreprise :\n" +
        // Étape 15 (maquette 5 du 26/10) : le lien de la dernière version ; le Mac quand il sera publié (15b).
        "1. Installez " + Marque.Nom + " sur votre PC Windows : {lien.windows}\n" +
        "   Si Windows affiche « Windows a protégé votre ordinateur », cliquez sur « Informations complémentaires », puis « Exécuter quand même ».\n" +
        "{mac}\n" +
        "2. À l'écran de connexion, choisissez « J'ai reçu une invitation ».\n" +
        "3. Saisissez cette adresse e-mail et le code ci-dessus, puis choisissez votre mot de passe.\n\n" +
        "À bientôt sur " + Marque.Nom + ".";

    public static string Remplir(string modele, string qui, string entreprise, string code, DateTime expire)
    {
        string mac = MiseAJour.LienMac != null ? $"   Sur Mac : {MiseAJour.LienMac}" : null;
        return (modele ?? "").Replace("{invitant}", qui).Replace("{entreprise}", entreprise).Replace("{code}", code)
            .Replace("{expire}", expire.ToString("dd'/'MM'/'yyyy")).Replace("{lien.windows}", MiseAJour.LienWindows)
            .Replace("{mac}\n", mac == null ? "" : mac + "\n").Replace("{mac}", mac ?? "");
    }

    public static string ObjetEmail(string entreprise) =>
        Remplir(FacturePdfService.Texte(ReglageService.Current?.invitationObjet, InvitationObjetDefaut), "", entreprise, "", DateTime.Today);

    public static string CorpsEmail(string qui, string entreprise, string code, DateTime expire) =>
        Remplir(FacturePdfService.Texte(ReglageService.Current?.invitationCorps, InvitationCorpsDefaut), qui, entreprise, code, expire);

    // ── Serveur ────────────────────────────────────────────────────────────────

    // Une classe par signature SQL, au champ près : JsonUtility envoie un texte nul comme "",
    // et un paramètre en trop rend la fonction introuvable (404 ; Retirer, 19/10).
    [Serializable] class PEntreprise { public string p_entreprise; }
    [Serializable] class PInviter { public string p_entreprise, p_email, p_role, p_code_empreinte; public string[] p_entreprises; }
    [Serializable] class PInvitation { public string p_entreprise, p_invitation; }
    [Serializable] class PRenvoi { public string p_entreprise, p_invitation, p_code_empreinte; }
    [Serializable] class PMembre { public string p_entreprise, p_user; }
    [Serializable] class PRole { public string p_entreprise, p_user, p_role; }
    [Serializable] class PAcces { public string p_entreprise, p_user; public string[] p_entreprises; }
    [Serializable] class PCode { public string p_code; }

    static string Ent => SessionCloud.Entreprise?.id;

    public static async Task<(Annuaire annuaire, string erreur)> LireAnnuaire()
    {
        var r = await CloudClient.Fonction(SessionCloud.Url, SessionCloud.Cle, await SessionCloud.Jeton(), "annuaire",
                                           new PEntreprise { p_entreprise = Ent });
        if (!r.Ok) return (null, r.Erreur);
        try { return (JsonUtility.FromJson<Annuaire>(r.Corps), null); }
        catch (Exception e) { return (null, "Réponse illisible : " + e.Message); }
    }

    /// Les tests le remplacent pour lire ce qui part au serveur, sans réseau.
    public static Func<string, object, Task<Resultat>> Appeler = AppelerServeur;

    static async Task<Resultat> AppelerServeur(string fonction, object parametres)
    {
        try
        {
            var r = await CloudClient.Fonction(SessionCloud.Url, SessionCloud.Cle, await SessionCloud.Jeton(), fonction, parametres);
            if (!r.Ok) return new Resultat { refus = "erreur", erreur = r.Erreur };
            return JsonUtility.FromJson<Resultat>(r.Corps) ?? new Resultat { refus = "erreur", erreur = "Réponse illisible." };
        }
        catch (Exception e) { return new Resultat { refus = "erreur", erreur = e.Message }; }
    }

    public static Task<Resultat> Inviter(string email, string role, string[] entreprises, string code) =>
        Appeler("inviter", new PInviter { p_entreprise = Ent, p_email = email, p_role = role, p_entreprises = entreprises, p_code_empreinte = Empreinte(code) });

    public static Task<Resultat> AnnulerInvitation(string id) =>
        Appeler("annuler_invitation", new PInvitation { p_entreprise = Ent, p_invitation = id });

    public static Task<Resultat> RenvoyerInvitation(string id, string code) =>
        Appeler("renvoyer_invitation", new PRenvoi { p_entreprise = Ent, p_invitation = id, p_code_empreinte = Empreinte(code) });

    public static Task<Resultat> ChangerRole(string user, string role) =>
        Appeler("changer_role", new PRole { p_entreprise = Ent, p_user = user, p_role = role });

    public static Task<Resultat> ChangerAcces(string user, string[] entreprises) =>
        Appeler("changer_acces", new PAcces { p_entreprise = Ent, p_user = user, p_entreprises = entreprises });

    public static Task<Resultat> Retirer(string user) =>
        Appeler("retirer_membre", new PMembre { p_entreprise = Ent, p_user = user });

    public static Task<Resultat> Accepter(string code) => Appeler("accepter_invitation", new PCode { p_code = code });

    /// L'e-mail d'invitation part du SMTP de l'entreprise. Null s'il est parti, sinon le motif.
    public static async Task<string> EnvoyerEmail(string email, string entreprise, string code)
    {
        string manque = EmailService.CeQuiManque();
        if (manque != null) return manque;
        // Revue 17 (D3-20) : l'invitant est la personne (son nom saisi, sinon le prénom de son adresse), plus le nom
        // d'expédition de l'entreprise (« SCI Rivoli vous invite à rejoindre SCI Rivoli »).
        string qui = await EcritureCloud.MonNom();
        if (string.IsNullOrWhiteSpace(qui)) qui = RegleVerrou.Prenom(SessionCloud.Session?.user?.email ?? "");
        var envoi = EmailService.Envoyer(email, ObjetEmail(entreprise), CorpsEmail(qui, entreprise, code, DateTime.Today.AddDays(7)));
        while (!envoi.Termine) await Task.Yield();
        return envoi.Succes ? null : envoi.Erreur;
    }
}
