# Brouillons juridiques — étape 17 (passage en réel)

Rédigés le 30/11/2026. **Ce sont des brouillons, pas un avis juridique.** Ils décrivent ce que l'application fait vraiment (essai, abonnement, données, services appelés), pour qu'un juriste parte d'une base exacte. Rien ne doit être publié avant sa relecture.

Les blancs sont entre crochets : `[NOM COMMERCIAL]` (le nom de l'application, pas encore décidé), `[SOCIÉTÉ]` (la structure qui vend, pas encore créée), `[À COMPLÉTER]` et `[À DÉCIDER]`.

Contenu :

1. Points à trancher avant la relecture
2. Mentions légales
3. Conditions générales d'abonnement et d'utilisation (CGV et CGU en un seul texte)
4. Politique de confidentialité
5. Accord de sous-traitance des données (article 28 du RGPD), annexe des conditions générales
6. Registre des traitements : trame
7. Contrats à obtenir de nos propres fournisseurs
8. Ce que ces textes demandent à l'application

---

## 1. Points à trancher avant la relecture

Ces questions changent le texte. Les réponses sont à vous ; le juriste dira si elles tiennent.

| # | Question | Pourquoi elle compte |
|---|---|---|
| 1 | **Qui vend ?** Nom, forme, SIREN, adresse, numéro de TVA de `[SOCIÉTÉ]`. | Mentions légales, CGV, factures Stripe, contrats RGPD : tout nomme le vendeur. |
| 2 | **Vend-on à des particuliers ?** L'inscription propose « Société » ou « Particulier ». | Un particulier bailleur peut être traité comme un consommateur : droit de rétractation de 14 jours, médiateur de la consommation, clauses limitées. À vérifier avec le juriste ; le texte ci-dessous prévoit les deux cas. |
| 3 | **Prix hors taxes ou toutes taxes ?** L'application calcule aujourd'hui 40 € (première entreprise), 28 € (chaque entreprise suivante), 15 € (par licence), par mois ; l'abonnement annuel coûte 10 mois. | À afficher clairement ; HT pour des professionnels, TTC obligatoire pour des consommateurs. |
| 4 | **Que deviennent les données après la fin de l'abonnement ?** Aujourd'hui : lecture seule et export, sans limite de durée. | Le RGPD demande une durée. Proposition à discuter : lecture seule et export pendant `[12]` mois, puis suppression après un e-mail de préavis. Cela demande aussi un développement (la suppression automatique n'existe pas). |
| 5 | **Comment un client supprime-t-il son compte et ses données ?** Aujourd'hui : sur demande, à la main. | Droit à l'effacement ; à décrire, avec un délai. |
| 6 | **Quel engagement de disponibilité ?** Aujourd'hui : aucun chiffre. | Le brouillon ne promet rien de chiffré (« meilleurs efforts »). Un chiffre engage. |
| 7 | **Plafond de responsabilité.** | Le brouillon propose : les sommes payées sur les 12 derniers mois. Courant entre professionnels ; inopposable à un consommateur. |
| 8 | **Adresse de contact et de support**, et adresse pour les demandes RGPD. | Obligatoires dans les trois textes. |
| 9 | **Fournisseur des e-mails de service** (codes de connexion, fin d'essai). | À choisir à l'étape 17 ; c'est un sous-traitant de plus à nommer. |
| 10 | **Hébergeur du site** (le site vitrine, pas l'application). | Mention légale obligatoire. |

---

## 2. Mentions légales

> À publier sur le site, et à rendre accessible depuis l'application.

**Éditeur.** `[NOM COMMERCIAL]` est édité par `[SOCIÉTÉ]`, `[forme juridique]` au capital de `[montant]` €, immatriculée au registre du commerce et des sociétés de `[ville]` sous le numéro `[SIREN]`, dont le siège est `[adresse]`. Numéro de TVA intracommunautaire : `[numéro]`.

**Directeur de la publication.** `[prénom et nom]`.

**Contact.** `[adresse e-mail]` — `[téléphone, facultatif]`.

**Hébergement du site.** `[nom, adresse et téléphone de l'hébergeur du site]`.

**Hébergement des données de l'application.** Supabase, Inc., sur des serveurs situés dans l'Union européenne (Irlande).

**Propriété intellectuelle.** L'application, son code, ses écrans, ses textes et sa marque appartiennent à `[SOCIÉTÉ]`. L'abonnement donne un droit d'utilisation, pas un droit de propriété. Les données saisies par le client restent les siennes.

---

## 3. Conditions générales d'abonnement et d'utilisation

> Un seul texte pour la vente (CGV) et l'usage (CGU) : c'est le plus simple pour un logiciel par abonnement. À accepter à la création du compte (case à cocher, avec la date gardée) : **ce n'est pas encore dans l'application, à développer**.

### Article 1 — Objet

Les présentes conditions règlent l'accès à `[NOM COMMERCIAL]`, un logiciel de gestion locative édité par `[SOCIÉTÉ]` (« l'Éditeur »), et son utilisation par la personne ou la société qui ouvre un compte (« le Client ») et par les personnes qu'elle invite (« les Utilisateurs »).

### Article 2 — Ce que fait le logiciel

Le logiciel s'installe sur un ordinateur (Windows ; macOS quand la version sera proposée) et fonctionne avec un compte en ligne. Il permet de tenir des fiches de bâtiments et de locataires, de calculer les révisions de loyer, d'établir et d'envoyer des factures, de suivre les encaissements, de régulariser les charges et de ranger les documents.

Le logiciel est un outil. Il ne remplace ni un comptable, ni un avocat, ni un administrateur de biens. Le Client reste seul responsable de ses baux, de ses factures, de ses déclarations et du respect de ses obligations.

### Article 3 — Compte et utilisateurs

Le Client crée son compte lui-même, en tant que société (numéro SIRET vérifié) ou en tant que particulier. Il est l'administrateur de son compte. Il peut inviter d'autres Utilisateurs, choisir leur rôle et les entreprises auxquelles ils accèdent, et les retirer.

Chaque Utilisateur a ses propres identifiants et ne les partage pas. Le Client répond de ce que font les Utilisateurs qu'il a invités.

### Article 4 — Essai gratuit

L'essai dure 14 jours. Il ne demande aucun moyen de paiement. Il comprend une entreprise et deux Utilisateurs.

À la fin de l'essai, si aucun abonnement n'est pris, le compte passe en lecture seule : les données restent consultables et exportables, mais ne peuvent plus être modifiées. Aucune somme n'est due.

### Article 5 — Abonnement et prix

L'abonnement est mensuel ou annuel. Son prix dépend du nombre d'entreprises gérées et du nombre de licences (une licence par Utilisateur et par entreprise). Les prix en vigueur sont affichés dans le logiciel avant toute validation, et rappelés en annexe.

L'Éditeur peut modifier ses prix. Il prévient le Client par e-mail au moins `[30]` jours avant. Le nouveau prix s'applique à l'échéance suivante ; le Client peut résilier avant.

### Article 6 — Paiement

Le paiement se fait par carte bancaire ou par prélèvement SEPA, par l'intermédiaire de Stripe. L'Éditeur ne voit ni ne conserve les numéros de carte.

L'abonnement est payable d'avance, au début de chaque période. Une facture est mise à disposition du Client à chaque paiement.

Si un paiement échoue, Stripe le représente plusieurs fois et le Client en est averti. Si le paiement n'aboutit pas, le compte passe en lecture seule jusqu'à régularisation.

### Article 7 — Durée et résiliation

L'abonnement se renouvelle à chaque échéance, pour la même durée.

Le Client peut résilier à tout moment depuis le logiciel (Réglages › Abonnement). La résiliation prend effet à la fin de la période déjà payée. Aucune période commencée n'est remboursée, sauf disposition légale contraire.

L'Éditeur peut suspendre ou résilier un compte en cas de non-paiement, d'usage frauduleux ou de manquement grave aux présentes conditions, après un avertissement resté sans effet pendant `[15]` jours, sauf urgence.

### Article 8 — Clients particuliers `[à valider par le juriste, voir le point 2]`

Si le Client agit en dehors de toute activité professionnelle, il dispose d'un délai de 14 jours à compter de la souscription pour se rétracter, sans motif. `[Modalités : formulaire, remboursement, exécution commencée avant la fin du délai avec l'accord exprès du Client.]`

En cas de litige, il peut saisir gratuitement le médiateur de la consommation : `[nom et coordonnées du médiateur]`.

### Article 9 — Données du Client

Les données saisies par le Client lui appartiennent. L'Éditeur ne les utilise que pour fournir le service.

Le Client peut exporter toutes ses données à tout moment, y compris quand son compte est en lecture seule.

Après la fin de l'abonnement, les données restent consultables et exportables pendant `[À DÉCIDER]` mois. Passé ce délai, et après un e-mail de préavis de `[30]` jours, elles sont supprimées.

Les données sont hébergées dans l'Union européenne et sauvegardées chaque jour.

Quand le Client saisit des données personnelles de tiers (ses locataires, leurs représentants), il en est le responsable de traitement et l'Éditeur est son sous-traitant. L'accord de sous-traitance en annexe s'applique.

### Article 10 — Services de tiers

Certaines fonctions passent par des services extérieurs, que le Client active ou non :

- l'envoi des factures depuis sa propre messagerie (Google ou Microsoft) ;
- la transmission des factures électroniques par une plateforme agréée (Super PDP) ;
- la lecture des informations légales d'une société (Pappers, BODACC) ;
- les cartes (Google Maps) et la consultation du plan local d'urbanisme ;
- les indices de révision des loyers (INSEE).

Ces services ont leurs propres conditions. L'Éditeur ne répond pas de leurs interruptions ni de l'exactitude des données qu'ils fournissent.

### Article 11 — Facturation électronique

Le logiciel prépare les factures au format attendu et les remet à une plateforme agréée, au nom du Client. Le Client reste l'émetteur de ses factures. Il lui revient de vérifier qu'il est soumis à l'obligation, que ses informations (SIREN, TVA, adresse) sont exactes, et que chaque facture est correcte avant de l'émettre.

### Article 12 — Disponibilité, mises à jour et assistance

L'Éditeur fait ses meilleurs efforts pour que le service soit disponible. Il peut l'interrompre pour maintenance, en prévenant quand c'est possible.

Sans connexion, le logiciel reste consultable ; les modifications demandent une connexion.

Le logiciel se met à jour lui-même. Une mise à jour peut être rendue obligatoire quand elle est nécessaire au fonctionnement ou à la sécurité.

L'assistance se fait par e-mail : `[adresse]`, `[jours et heures]`.

### Article 13 — Usage attendu

Le Client s'engage à ne pas tenter d'accéder aux données d'autres clients, à ne pas contourner les limites de son abonnement, à ne pas revendre l'accès, et à ne pas utiliser le logiciel pour une activité illicite.

### Article 14 — Responsabilité

Les calculs proposés (révision de loyer, régularisation de charges, prorata, taxes) reposent sur les données saisies par le Client et sur des sources publiques. Le Client les vérifie avant de s'en servir.

L'Éditeur répond des dommages directs causés par sa faute. Sa responsabilité est limitée, toutes causes confondues, aux sommes payées par le Client au cours des `[12]` mois précédant le fait générateur. Il ne répond pas des dommages indirects (perte de loyers, de chiffre d'affaires, de données non sauvegardées par la faute du Client).

`[Cette limitation ne s'applique pas aux Clients consommateurs, ni en cas de faute lourde ou de dol : à ajuster par le juriste.]`

### Article 15 — Modification des conditions

L'Éditeur peut modifier les présentes conditions. Il prévient le Client par e-mail au moins `[30]` jours avant. Le Client qui refuse peut résilier avant l'entrée en vigueur.

### Article 16 — Droit applicable et litiges

Les présentes conditions sont soumises au droit français. À défaut d'accord amiable, les tribunaux de `[ville]` sont compétents, sous réserve des règles protectrices applicables aux consommateurs.

### Annexe — Prix au `[date]`

| Élément | Prix par mois |
|---|---|
| Première entreprise | `[40]` € `[HT ou TTC]` |
| Chaque entreprise suivante (remise de 30 %) | `[28]` € |
| Chaque licence (un Utilisateur dans une entreprise) | `[15]` € |
| Abonnement annuel | 10 mois payés pour 12 |

---

## 4. Politique de confidentialité

> À publier sur le site (Google l'exige pour valider « Se connecter avec Google ») et à lier depuis l'application.

### Qui est responsable ?

`[SOCIÉTÉ]`, `[adresse]`, est responsable des données décrites ci-dessous. Contact : `[adresse e-mail RGPD]`.

Pour les données que nos clients saisissent sur leurs propres locataires, c'est le client qui est responsable ; nous agissons pour son compte (voir « Si vous êtes locataire d'un de nos clients »).

### Quelles données, pourquoi, sur quelle base, combien de temps

| Données | Pourquoi | Base légale | Durée |
|---|---|---|---|
| Compte : nom, prénom, adresse e-mail, mot de passe (jamais lisible par nous), rôle | Créer le compte, identifier l'utilisateur, sécuriser l'accès | Exécution du contrat | Durée du compte, puis `[À DÉCIDER]` |
| Entreprise : raison sociale, SIRET, adresse, RIB d'encaissement, logo | Établir les factures du client | Exécution du contrat | Durée du compte, puis `[À DÉCIDER]` |
| Abonnement : offre, dates, état des paiements, identifiants Stripe | Facturer l'abonnement | Exécution du contrat ; obligation légale pour les factures | 10 ans pour les pièces comptables |
| Moyen de paiement | Encaisser l'abonnement | Exécution du contrat | Conservé par Stripe, jamais par nous |
| Données techniques : session ouverte, ordinateur, version du logiciel, erreurs | Sécurité, verrous de travail à plusieurs, assistance | Intérêt légitime | `[12]` mois |
| E-mails de service : codes de connexion, fin d'essai, échec de paiement | Faire fonctionner le service | Exécution du contrat | `[À DÉCIDER]` |
| Jetons d'accès à la messagerie (Google, Microsoft), si le client l'active | Envoyer ses factures depuis sa propre adresse | Consentement, retirable à tout moment | Jusqu'à la déconnexion ; chiffrés |

Nous ne faisons ni publicité ciblée, ni revente de données, ni profilage.

### Accès à votre compte Google ou Microsoft

Si vous choisissez d'envoyer vos factures depuis votre messagerie, `[NOM COMMERCIAL]` demande le seul droit d'**envoyer** des e-mails en votre nom. Il ne lit pas votre boîte, ne la modifie pas et ne garde pas vos messages. Vous retirez cet accès à tout moment, dans le logiciel ou dans votre compte Google ou Microsoft.

L'utilisation des informations reçues des API Google respecte la politique de Google relative aux données utilisateur des services API, y compris les exigences d'utilisation limitée. `[Formule exigée par Google pour la validation : à vérifier le jour de la demande.]`

### Qui reçoit les données

| Destinataire | Rôle | Lieu |
|---|---|---|
| Supabase | Hébergement de la base, des comptes et des documents | Union européenne (Irlande) |
| Stripe | Paiement de l'abonnement | `[à vérifier dans le contrat Stripe]` |
| Super PDP | Transmission des factures électroniques, si le client l'active | `[à vérifier]` |
| Pappers, BODACC | Lecture d'informations légales à partir d'un SIRET | France |
| Google (Maps) | Carte d'un bâtiment à partir de son adresse | `[à vérifier]` |
| Google, Microsoft (messagerie) | Envoi des factures depuis l'adresse du client, s'il l'active | `[à vérifier]` |
| `[Fournisseur des e-mails de service]` | Envoi des e-mails de service | `[À COMPLÉTER]` |
| GitHub | Téléchargement de l'installeur et des mises à jour | États-Unis (seule l'adresse IP est vue) |

Quand un transfert hors de l'Union européenne a lieu, il est encadré par `[les clauses contractuelles types ou le cadre de protection des données UE–États-Unis : à préciser par fournisseur]`.

### Sécurité

Les échanges sont chiffrés. Chaque entreprise n'accède qu'à ses propres données. Les secrets gardés sur l'ordinateur sont chiffrés. Les données sont sauvegardées chaque jour.

### Vos droits

Vous pouvez demander l'accès à vos données, leur rectification, leur effacement, la limitation ou l'opposition à leur traitement, et leur portabilité (l'export complet est disponible dans le logiciel). Écrivez à `[adresse e-mail RGPD]` ; nous répondons dans le délai d'un mois.

Vous pouvez aussi saisir la CNIL (www.cnil.fr).

### Si vous êtes locataire d'un de nos clients

Votre bailleur utilise `[NOM COMMERCIAL]` pour gérer votre bail et vous facturer. C'est lui qui décide des données qu'il y saisit et qui en est responsable. Pour exercer vos droits, adressez-vous à lui ; s'il nous transmet votre demande, nous l'aidons à y répondre.

### Cookies

Le logiciel n'utilise pas de cookies. Le site `[à décrire selon le site : aucun cookie, ou seulement les cookies nécessaires]`.

---

## 5. Accord de sous-traitance des données (article 28 du RGPD)

> Annexe des conditions générales. Elle couvre les données personnelles que le Client saisit sur ses locataires. C'est le texte que les clients professionnels demandent le plus souvent.

**1. Objet.** Le Client (responsable de traitement) confie à l'Éditeur (sous-traitant) le traitement de données personnelles, dans le seul but de fournir le logiciel.

**2. Description du traitement.**

| | |
|---|---|
| Nature | Hébergement, enregistrement, calcul, mise en forme, envoi |
| Finalité | Gestion locative du Client : baux, loyers, factures, encaissements, charges, documents |
| Personnes concernées | Locataires du Client, leurs représentants et contacts |
| Données | Identité, raison sociale, SIRET, adresses, e-mail, téléphone, RIB du locataire s'il est saisi, loyers, factures, paiements, retards, dépôt de garantie, documents joints (baux, états des lieux) |
| Données sensibles | Aucune n'est attendue. Le Client s'engage à ne pas en saisir. |
| Durée | Celle de l'abonnement, puis la période de lecture seule prévue à l'article 9 |

**3. Engagements de l'Éditeur.** L'Éditeur :

- ne traite les données que sur instruction du Client, c'est-à-dire pour faire fonctionner le logiciel ;
- garantit que les personnes qui y accèdent sont tenues à la confidentialité ;
- met en place les mesures de sécurité décrites au point 6 ;
- aide le Client à répondre aux demandes des personnes concernées ;
- prévient le Client de toute violation de données dans les `[48]` heures après en avoir eu connaissance ;
- supprime ou restitue les données à la fin du contrat, selon l'article 9 ;
- met à disposition du Client les informations nécessaires pour démontrer le respect de ces engagements.

**4. Sous-traitants ultérieurs.** Le Client autorise l'Éditeur à recourir aux fournisseurs listés dans la politique de confidentialité. L'Éditeur prévient le Client de tout changement au moins `[30]` jours avant ; le Client peut s'y opposer et résilier.

**5. Transferts hors de l'Union européenne.** Les données sont hébergées dans l'Union européenne. Tout transfert est encadré par les garanties prévues par le RGPD.

**6. Mesures de sécurité.** Chiffrement des échanges ; cloisonnement des données par entreprise, appliqué par le serveur ; mots de passe jamais lisibles par l'Éditeur ; secrets chiffrés sur les postes ; sauvegarde quotidienne ; verrou des fiches pour éviter les écrasements. `[À compléter : qui, chez l'Éditeur, peut accéder aux données des clients, et dans quels cas.]`

**7. Obligations du Client.** Le Client informe ses locataires du traitement de leurs données, ne saisit que les données utiles, et gère les accès de ses propres Utilisateurs.

---

## 6. Registre des traitements : trame

> À tenir par `[SOCIÉTÉ]`. Deux registres : celui de responsable, et celui de sous-traitant.

**Registre de responsable de traitement**

| Traitement | Finalité | Personnes | Données | Destinataires | Durée | Sécurité |
|---|---|---|---|---|---|---|
| Comptes clients | Fournir le service | Clients, Utilisateurs | Identité, e-mail, rôle | Supabase | `[À DÉCIDER]` | Voir la politique |
| Abonnements et facturation | Encaisser, facturer | Clients | Identité, entreprise, paiements | Stripe, comptable | 10 ans | Stripe ; accès restreint |
| Assistance | Répondre aux demandes | Clients, Utilisateurs | E-mail, contenu des échanges | `[outil de support]` | `[3]` ans | Accès restreint |
| Prospection, si elle existe | Informer sur le produit | Prospects | E-mail | `[outil]` | `[3]` ans après le dernier contact | Désinscription dans chaque e-mail |

**Registre de sous-traitant**

| Client | Traitement confié | Sous-traitants ultérieurs | Transferts hors UE | Sécurité |
|---|---|---|---|---|
| Tous les clients (une ligne type) | Gestion locative : voir l'accord de sous-traitance | Supabase, Super PDP, Pappers, Google, Microsoft, `[e-mails]` | `[à préciser par fournisseur]` | Voir l'accord, point 6 |

---

## 7. Contrats à obtenir de nos propres fournisseurs

Avant le premier client réel, `[SOCIÉTÉ]` doit avoir, pour chacun, un accord de traitement des données (souvent appelé « DPA »). Les emplacements ci-dessous sont à vérifier chez chaque fournisseur.

| Fournisseur | Ce qu'il faut |
|---|---|
| Supabase | Accord de traitement des données ; région du projet confirmée (Irlande) |
| Stripe | Accord de traitement des données (en général inclus dans le contrat de services) |
| Super PDP | Contrat d'éditeur, avec la confirmation écrite que les sociétés des clients sont facturées à l'Éditeur |
| Pappers | Conditions d'utilisation de l'API |
| Google (Maps, messagerie) | Conditions de Google Cloud ; validation de l'application pour l'envoi d'e-mails |
| Microsoft | Vérification de l'éditeur |
| `[Fournisseur des e-mails de service]` | Accord de traitement des données |

---

## 8. Ce que ces textes demandent à l'application

Quatre choses décrites ci-dessus ne sont pas encore en place :

1. **L'acceptation des conditions** à la création du compte (case à cocher, date gardée sur le serveur). **Fait le 03/12/2026**, sous une autre forme (décision « Une fenêtre à l'ouverture ») : une fenêtre après la connexion, pour tout le monde, qui revient quand la version des textes change ; l'accord et sa date sont gardés au serveur. En sommeil tant que les textes ne sont pas en ligne.
2. **Les liens** vers les conditions, la politique de confidentialité et les mentions légales, depuis l'écran de connexion et le menu Compte. **Fait le 03/12/2026** pour les conditions et la politique de confidentialité (les mentions légales restent sur le site) ; les liens n'apparaissent que lorsque les adresses sont renseignées.
3. **La suppression des données** après la période de lecture seule, avec son e-mail de préavis (si la réponse au point 4 du tableau est une durée limitée), et la suppression d'un compte sur demande.
4. **La sauvegarde quotidienne** : elle n'existe qu'avec l'offre payante de Supabase (point 1 de l'étape 17). Tant qu'elle n'est pas prise, la phrase « sauvegardées chaque jour » est fausse.
