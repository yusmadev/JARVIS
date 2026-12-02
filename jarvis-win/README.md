# Jarvis — application native Windows

Réécriture native de Jarvis : **C# / .NET 10 / WPF**. Aucun Python, aucun
empaquetage PyInstaller. Un `Jarvis.exe` autonome d'environ 153 Mo, et un
installateur `Jarvis-Setup.exe` d'environ 147 Mo qui tient dans un dossier propre.
Ces deux tailles sont mesurées après `build.ps1` : elles bougent de quelques
mégaoctets d'un SDK .NET à l'autre, et `Get-ChildItem publish` donne le chiffre
exact de votre build.

L'ancienne version Python est archivée dans `../legacy-python/` : elle n'est
plus maintenue et sert seulement de référence historique.

La version fait foi dans `Jarvis.csproj` (`<Version>`).

## Le personnage

Une **tête presque ronde sans bouche**, dessinée en vectoriel (`Ui/OrbView.cs`) :

- dégradé qui tourne, reflet diffus en haut à gauche, grain, liseré de silhouette ;
- deux yeux en gélule qui clignent dans tous les états et suivent le curseur ;
- anneau qui pulse à l'écoute, anneau large en parole, anneau en tirets en réflexion ;
- cinq palettes d'état (dont le rouge d'alerte quand aucune clé ne répond) et une
  taille de 48 à 120 px ;
- posée sur le bureau, déplaçable, clic pour ouvrir, clic droit pour le menu ;
- **reste visible au-dessus des fenêtres plein écran** : elle se remet au premier
  plan toutes les 1,2 s sans voler le focus (vérifié sous une fenêtre plein écran
  « toujours au-dessus »).

## Ce qui fonctionne

- **Discussion** avec Groq, OpenRouter ou UnoRouter (repli automatique,
  historique de 24 messages).
- **Pannes des offres gratuites** : chaque fournisseur a un disjoncteur. Un
  429, un 5xx ou une coupure réseau le met en quarantaine (20 s, 40 s, 80 s…
  jusqu'à 15 min, ou le délai demandé), Jarvis passe au suivant sans attendre,
  puis y revient seul. L'état est affiché dans les clés (« Groq · OpenRouter
  (pause 4 min) · Modèle local »).
- **Connexion en un clic** : « Se connecter avec OpenRouter » utilise l'OAuth
  PKCE officiel — l'élève se connecte dans son navigateur, autorise Jarvis, et
  la clé émise pour son compte est reçue et chiffrée sans copier-coller. Aucun
  mot de passe n'est confié à l'application.
- **Secours local** : si Ollama tourne, `qwen2.5:0.5b` (398 Mo, processeur,
  sans compte ni quota) prend le relais quand tous les services en ligne
  échouent. `ollama pull qwen2.5:0.5b` suffit ; sinon le fournisseur échoue en
  2 s et le disjoncteur le met de côté.
- **Tableau blanc** : il s'ouvre quand l'élève le demande (tableau, dessin,
  schéma, figure, courbe) et aussi quand une notion se comprend mieux montrée
  (Pythagore, Thalès, fonctions, forces). Le modèle décrit la figure élément par
  élément et la commente ; le budget des tours d'outils a été relevé parce que
  les modèles à raisonnement le consommaient avant d'appeler l'outil. La boule de
  Jarvis se déplace sur le tableau : elle glisse vers l'élément dont il parle,
  l'éclaire et le désigne d'un fil, comme un professeur devant son schéma. Une
  figure hors zone ou en unités (0 à 4) est automatiquement remise à l'échelle.

- **2.20.0 — interface V2 et voix plus patiente.** Le châssis a été redessiné
  (marque, rail de navigation aéré, colonne de lecture centrée, champ de saisie
  en carte, suggestions de départ) en gardant le papier blanc, le bleu, le rouge
  de marge et Cambria. Le défilement est fluide, avec une barre fine, et le fil
  ne se recolle plus en bas quand on lit un message plus haut. Le tableau
  s'ouvre aussi pour les notions visuelles (« théorème », « Pythagore »,
  « triangle »…) et plus seulement sur « dessine ». Enfin, l'interruption
  pendant la réponse exige 600 ms de voix continue : une toux ou un bruit de
  fond ne coupe plus Jarvis en pleine phrase.
- **UnoRouter** : 200+ modèles derrière une clé, dont une centaine gratuits
  (`…:free`, environ une requête par minute et par modèle côté fournisseur).
  Base `api.unorouter.com/v1`, compatible OpenAI, donc le même chemin que les
  autres ; il est en dernier dans la cascade pour que son quota ne ralentisse
  pas les réponses quand Groq ou OpenRouter suffisent.
- **Outils réels** : le modèle reçoit la description de ses outils (emploi du
  temps, devoirs de l'ENT, échéances Moodle, cours Moodle, notes personnelles,
  compétences) et les appelle lui-même quand la question le demande. Les
  mots-clés ne décident que du moment où un outil est obligatoire (tableau,
  devoir coché, données de l'école) ; le contenu vient toujours de l'outil.
  Les fournisseurs compatibles OpenAI (Groq, OpenRouter, UnoRouter) reçoivent
  les déclarations.
- **Compétences** : un dossier de fichiers Markdown (`%APPDATA%\Jarvis\skills`),
  une méthode de travail par fichier (exposé, révision, explication…). Celles
  dont les mots-clés apparaissent dans la question sont ajoutées au prompt ; le
  modèle peut lire les autres avec l'outil `lire_competence`. Sept compétences
  d'exemple couvrent exposé, révision, explication, lecture de texte, croquis,
  schéma scientifique et langues ; elles sont écrites au premier lancement
  (et les nouvelles ajoutées au fil des mises à jour), puis modifiables
  librement.
- **Connecteurs MCP** : Jarvis lance les serveurs déclarés dans
  `%APPDATA%\Jarvis\mcp.json`, lit leurs outils (`tools/list`) et les ajoute au
  modèle sous le nom `mcp_<serveur>_<outil>`. Un appel d'outil est relayé au
  serveur (`tools/call`) et son texte revient dans la conversation. Transport
  stdio (JSON-RPC), le standard des serveurs MCP locaux.
- **Mains sur Windows** : Jarvis peut lancer ou fermer une application, ouvrir,
  chercher, lire et écrire un fichier, lire/écrire le presse-papiers, lister les
  fenêtres, prendre une capture d'écran et lire le texte affiché (OCR Windows),
  cliquer sur un libellé ou des coordonnées, taper au clavier, envoyer des
  touches, exécuter une commande, redémarrer ou éteindre. Le contrôle est
  **coupé par défaut** : on l'active dans **Réglages → Ordinateur**. Lire ne
  demande rien ; cliquer, taper, écrire, fermer, exécuter et l'alimentation
  passent par une confirmation Oui/Non à l'écran. L'interrupteur coupe tout :
  les outils Windows sont alors retirés du modèle et refusés s'ils sont appelés
  quand même, et les connecteurs MCP avec eux (même schéma, même refus). Les fichiers
  sont limités au dossier utilisateur, AppData exclu. La frappe passe par le
  presse-papiers (sauvegardé puis restauré) ; un test réel dans le Bloc-notes
  vérifie le clic, la frappe et l'enregistrement.
  Attention : ces outils peuvent envoyer au fournisseur du modèle le contenu
  qu'ils lisent (fichier, presse-papiers, écran) — à utiliser en connaissance
  de cause.
- **Cerveau** (compatible Obsidian) : un coffre de notes Markdown local
  (`%APPDATA%\Jarvis\vault`) rempli au démarrage et toutes les 30 minutes avec
  l'emploi du temps, les devoirs de l'ENT, les cours et échéances Moodle, plus
  un journal daté des échanges. Jarvis relit les passages utiles avant de
  répondre, donc il ne repart pas de zéro à chaque session. Le dossier s'ouvre
  comme coffre dans Obsidian (Réglages → Cerveau → Ouvrir le dossier).
- **Voix** : voix naturelles gratuites (Denise, Henri, Éloïse, Rémy,
  Vivienne), Windows hors ligne, ElevenLabs (clé d'API), ou Kokoro (hors ligne,
  modèle de 156 Mo téléchargé une fois, sans clé ni compte).
  La réponse est lue phrase par phrase au fil de sa génération (flux du modèle),
  au lieu d'attendre la fin : la première phrase s'entend bien plus tôt.
  Les voix naturelles passent par le service de lecture d'Edge : gratuites, sans
  clé ni compte, mais le texte lu part chez Microsoft le temps de la synthèse.
  Si le réseau manque, Jarvis reprend avec les voix Windows (Julie, Paul…),
  puis les voix SAPI historiques.
  ElevenLabs lit avec une voix du compte
  (la première, ou celle dont l'identifiant est saisi) et réessaie avec un
  modèle plus récent si l'offre refuse le premier ; si la demande échoue
  quand même, la raison s'affiche (réglages et bulle) et la voix Windows
  reprend la main. Seules les questions posées à la voix sont lues (mot
  d'activation ou raccourci) : un message tapé reste écrit.
- **Interruption** : pendant la réponse parlée, le micro surveille le niveau ;
  une prise de parole de 200 ms, plus forte que la voix de Jarvis reprise par
  les haut-parleurs, coupe la voix et enchaîne sur l'écoute de la nouvelle
  question (rien n'est enregistré avant). Un indicateur dans Réglages → Voix
  montre le niveau du micro et le seuil pendant que Jarvis parle, et un curseur
  de sensibilité (0,4× à 2,5×) règle ce seuil ; il est enregistré aussitôt.
- **Micro** : le raccourci global configurable (par défaut `Ctrl + Alt + Espace`)
  démarre l'écoute ; un second appui l'envoie, transcription Whisper chez Groq.
- **Mot d'activation** : « Hey Jarvis » est détecté hors ligne par les modèles
  openWakeWord (ONNX, ~4 Mo téléchargés à la demande) ; l'écoute de fond rend le
  micro avant l'enregistrement de la question, qui est ensuite transcrite puis
  envoyée. La fenêtre ne s'ouvre pas : la boule passe en écoute, la réponse est
  parlée et ajoutée à la discussion. Le score est pris sur le meilleur des
  quatre derniers blocs de 80 ms et le seuil par défaut est 0,4 : la fin du mot
  ne tombe plus entre deux blocs, et un second essai est accepté après 1,2 s.
  Un bouton **Tester avec ma voix** (Réglages) enregistre trois secondes et
  affiche la note obtenue comparée au seuil. Le bouton **Écouter en direct**
  affiche le score en continu sous forme de barre et le compare au seuil, que
  l'on règle par un curseur (0,15 à 0,90, enregistré à chaque mouvement). Une
  configuration enregistrée avec l'ancien défaut de 0,5 passe une fois à 0,4.
- **Emploi du temps** : un tableau, jours en colonnes et heures en lignes (chaque
  jour repart du haut, un cours de deux heures occupe deux lignes), la journée en
  cours surlignée, cours annulés grisés, salle et professeur.
- **Cahier de textes 2.21** : devoirs en cartes, compteurs (à faire, en retard,
  faits) et coche qui met à jour Mon Bureau Numérique (PATCH Skolengo
  `homework-assignments/{id}`, attribut `done`). Si l'ENT refuse, la coche reste
  locale et le message dit pourquoi. Dire « j'ai fait le DM de maths » suffit :
  l'outil `devoir_fait` retrouve le devoir et le coche. Le rapprochement compare
  des racines de mots et les sigles (« maths » → Mathématiques, « svt » →
  Sciences Vie & Terre, « pc » → Physique-Chimie). Les devoirs cochés sont
  archivés localement : MBN les retire de sa liste, la section « Fait » les garde.
- **Notes et absences** : les évaluations publiées par l'ENT (matière, titre,
  date, note et détail) et les absences ou retards qu'il signale, dans un écran
  à part plutôt que seulement par la discussion.
- **Révision** : les fiches créées depuis une réponse (« Fiche » sous un message)
  reviennent à J+1, J+3, J+7, J+14 puis J+30.
- **Quiz oral** : depuis Révision, Jarvis pose la question à voix haute, écoute
  la réponse (clé Groq pour la transcription) ou la lit au clavier, la corrige
  localement — accents et reformulations acceptés, chiffres exigés exacts — puis
  reprogramme la fiche et affiche le bilan.
- **Bulle de bureau** : une réponse arrivée alors que la fenêtre est fermée
  s'affiche à côté de la boule, puis s'efface.
- **Minuteur de travail** : 25 minutes, l'anneau de la boule se vide (menu de la boule).
- **Réponses mises en forme** : titres, gras, italique, listes, tableaux, citations et
  blocs de code sont rendus dans le fil (un vrai rendu Markdown, pas des astérisques).
  La voix lit une version nettoyée : aucun symbole, les puces marquent une pause.
  Les numéros de liste (« 1. », « 2) ») restent affichés mais ne sont plus lus,
  et les unités se disent (« m³ » → « m au cube », « 30 °C » → « 30 degrés
  Celsius », « n° 12 » → « numéro 12 »). Les espaces insécables et les
  caractères invisibles sont normalisés.
- **Discussion** : recherche dans le fil (elle ignore la syntaxe Markdown) et épinglage
  d'une réponse au-dessus du fil. Le fil est conservé d'une session à l'autre
  (`%APPDATA%\Jarvis\discussion.json`, 24 derniers tours) : « Nouvelle discussion »
  l'efface, « Copier » prend une réponse, « Stop » coupe une génération en cours.
- **Aura et souris bleue** : pendant que Jarvis lit l'écran ou agit, une bande
  de 26 pixels au dégradé brusque borde l'écran (cyan pour la lecture, bleu
  franc pour la souris, violet pour la frappe) : présente, mais qui ne mange pas
  l'écran. Sa souris est une pastille bleue cerclée de blanc sur un halo diffus,
  avec une onde à chaque clic — pas la flèche de Windows. La fenêtre est
  transparente et laisse passer les clics ; elle s'éteint seule après deux
  secondes.
- **Tableau blanc plein écran, toutes matières** : l'outil `tableau` fait
  **dessiner** Jarvis. Le modèle décrit un document — points, segments,
  droites, flèches, cercles, rectangles, polygones, aires, angles, textes,
  courbes, post-its, images — puis des étapes ; chaque étape porte une phrase,
  ce qui apparaît et ce qui s'efface. Le tableau se construit quand Jarvis
  parle, un halo désigne l'élément commenté, et « Rejouer » recommence. Le type
  `carre` construit un carré sur son côté, du côté opposé au point de
  référence : le carré de l'hypoténuse est collé à l'hypoténuse, jamais posé à
  côté, et les libellés `a^2`, `b^2`, `c^2` sont centrés (ou déduits du nom
  `carre_ab`). Zone de dessin 1000 × 600, texte mathématique (`x^2`), courbes
  avec axes, images avec crédit.

  Le tableau est un **document** (`Core/BoardModel.cs`), pas un effet
  d'affichage : il se valide (`BoardValidator` — un identifiant en double, une
  forme hors zone ou vide est signalée au modèle, pas corrigée au hasard), se
  recadre (`BoardLayout`), s'enregistre en `.board` (`BoardStore`, un fichier
  par tableau dans `%APPDATA%\Jarvis\tableaux`, hors du dossier d'installation
  pour survivre à une désinstallation) et se relit tel quel.

  Il se manipule comme un vrai tableau : stylo, surligneur, gomme, déplacement
  des formes, zoom à la molette, Main pour se déplacer, **annuler/rétablir sur
  le document entier** (Ctrl+Z / Ctrl+Y), insertion d'images, modèles (frise,
  carte mentale, organigramme), export PNG, et enregistrement automatique
  d'un tableau modifié à la fermeture. Le rendu (`Ui/BoardRenderer.cs`) ne fait que peindre ; les gestes
  vivent dans `Ui/BoardSurface.cs` et la fenêtre ne fait que décider.

  **Partager** ouvre une session sur le réseau local (port 47811) : l'hôte
  affiche six chiffres, l'élève clique sur **Rejoindre**, saisit l'adresse et
  le code ; il suit ensuite le document à chaque modification. Rien ne part
  avant que le code soit présenté, et la session n'est pas chiffrée : à
  réserver au réseau de la classe.
- **Réglages** : prénom et classe, clés d'API, connexion ENT, voix, apparence,
  raccourci global du micro, interrupteur du contrôle de l'ordinateur,
  compétences et connecteurs MCP, diagnostic (rapport à copier, journal à ouvrir).
- **Journal** : les pannes s'écrivent dans `%APPDATA%\Jarvis\jarvis.log` (un
  mégaoctet, puis `jarvis.log.1`). Jamais de clé ni de jeton : le type de
  l'exception et son message suffisent à comprendre. Réglages → Diagnostic →
  **Ouvrir le journal**.

## Connexion à l'ENT

L'ENT (Skolengo : Mon Bureau Numérique, Éclat-BFC…) n'accepte que le client
mobile officiel. Jarvis rejoue donc son flux OIDC dans une fenêtre **WebView2** :
tu te connectes normalement avec ÉduConnect, Jarvis récupère le code de retour et
échange les jetons.

- Chaque région a son propre SSO. Si la page de connexion n'est pas celle de ton
  ENT, les réglages proposent de **chercher ton établissement** : Jarvis applique
  l'adresse OIDC et le code EMS du bon ENT avant d'ouvrir la connexion.
- Une recherche de nom approximative ne change plus l'ENT tout seul.
- La discussion lit les vraies données : dès qu'une question parle de devoirs,
  d'emploi du temps, de contrôles ou d'échéances, Jarvis récupère l'agenda et le
  cahier de textes de la semaine et les transmet au modèle. Sans connexion ENT,
  il le dit clairement au lieu d'inventer.

## Moodle

Le Moodle de l'établissement se règle dans **Réglages → Moodle** : l'adresse du
site suffit. La plupart des lycées (Mon Bureau Numérique, CAS, ÉduConnect)
n'acceptent pas de mot de passe Moodle : le compte y est créé par le SSO. Jarvis
ouvre donc la page de connexion du lycée dans une fenêtre, l'élève s'identifie
comme d'habitude, et Moodle rend un jeton à Jarvis par le mécanisme officiel de
l'application mobile (`/admin/tool/mobile/launch.php`, schéma
`jarvismoodle://`). Aucun mot de passe ne traverse l'application ; seul le jeton
est conservé, chiffré.

Un Moodle qui accepte encore la connexion directe peut aussi être branché avec
l'identifiant et le mot de passe (`/login/token.php`) : le mot de passe sert une
fois et n'est pas enregistré.

Une fois le jeton obtenu, Jarvis lit le calendrier Moodle
(`core_calendar_get_action_events_by_timesort`) — devoirs, quiz, ateliers —,
les cours, les notes et les rendus, et les ajoute aux faits transmis au modèle.
Le jeton est chiffré (DPAPI) et jamais affiché. En cas de doute,
`./Jarvis.exe --moodle-check rapport.txt` dit si le jeton est présent et ce que
le site renvoie.
- La recherche tolère le libellé complet (« Lycée-Collège Jean-Monnet ») : si
  l'annuaire ne renvoie rien, elle réessaie sans traits d'union ni mots de type
  (lycée, collège, professionnel…) et propose les établissements homonymes.

- Le mot de passe n'est **jamais** lu par Jarvis : il reste dans la page WebView2.
- Les jetons sont chiffrés en DPAPI (`%APPDATA%\Jarvis\secrets.dat`) et
  rafraîchis automatiquement.
- Repli prévu : « Coller l'URL de retour » si le SSO bloque le schéma
  `skoapp-prod://` (vérification en deux étapes, navigateur atypique…).
- WebView2 Runtime est présent sur Windows 11 et sur la plupart des Windows 10 à
  jour ; l'installateur prévient s'il manque.
- Données lues : agenda (`/agendas`), cahier de textes
  (`/homework-assignments`), notes (`/evaluations`) et absences (`/absences`).
  Une seule écriture : la coche `done` d'un devoir, quand l'élève la demande.

## Brancher le compte Supabase (connexion Google)

Le compte est facultatif, mais pour qu'il fonctionne chez les élèves il faut le
brancher **une fois**, côté distributeur. Tant que ce n'est pas fait, le bouton
« Se connecter avec Google » reste désactivé et le dit. Il y a quatre choses à
faire : les deux valeurs dans le code, le SQL, les adresses de retour, et
l'activation de Google. Compter vingt minutes.

> **Déjà branché dans le code :** le projet `lrmnovhhxgfjbjcocyxe` est inscrit
> dans `Core/SupabaseProject.cs` (adresse et clé `anon`), donc le bouton
> « Se connecter avec Google » est actif et pointe sur ce projet. Il ne reste
> que l'étape 3 (adresses de retour) et l'étape 4 (fournisseur Google), qui se
> font dans les tableaux de bord, pas dans le code. Les étapes 1 et 2 ne servent
> que si tu repars d'un autre projet.

### 1. Créer le projet et relever les deux valeurs

1. Sur [supabase.com](https://supabase.com), créer un projet (nom libre, région
   `eu-west-1` ou `eu-central-1`, mot de passe de base de données à conserver).
2. Ouvrir **Project Settings → API** et noter :
   - **Project URL**, de la forme `https://abcdefghijkl.supabase.co` ;
   - la clé **`anon` `public`** (pas la clé `service_role`, qui ne doit jamais
     entrer dans l'application).
3. Coller ces deux valeurs dans `Core/SupabaseProject.cs`, dans les deux
   constantes prévues pour ça :

```csharp
public static class SupabaseProject
{
    private const string BuiltUrl = "https://abcdefghijkl.supabase.co";

    private const string BuiltAnonKey = "eyJhbGciOiJIUzI1NiIsInR5cCI6...";
}
```

Ne pas ajouter de propriétés `Url` ni `AnonKey` : elles existent déjà plus bas et
lisent ces constantes (ou les variables d'environnement `JARVIS_SUPABASE_URL` et
`JARVIS_SUPABASE_ANON_KEY`). Les redéclarer casse la compilation.

Ces deux valeurs sont publiques par conception (elles partent dans l'exe) :
elles identifient le projet, pas un compte. Aucune clé secrète n'est embarquée.

Pour essayer un autre projet sans recompiler, les variables d'environnement
`JARVIS_SUPABASE_URL` et `JARVIS_SUPABASE_ANON_KEY` prennent le dessus ; elles
servent au développement et aux tests, jamais à la version distribuée.

### 2. Créer la table de profil

1. Dans Supabase : **SQL Editor → New query**.
2. Coller tout le contenu de `supabase/schema.sql` (table `profiles` + trois
   politiques RLS : lecture, création et mise à jour limitées à `auth.uid() = id`).
3. **Run**. Le résultat attendu est « Success. No rows returned ».

Sans ce script, « Envoyer mon profil » répond « La table « profiles » n'existe
pas encore dans le projet Supabase » ; avec la table mais sans les politiques,
la réponse parle de politique RLS.

### 3. Autoriser les adresses de retour locales

Jarvis écoute le retour sur la boucle locale, du port 43117 au port 43122 (il
passe au suivant si le précédent est occupé). Dans Supabase :
**Authentication → URL Configuration → Redirect URLs**, ajouter les six lignes :

```
http://127.0.0.1:43117/callback/**
http://127.0.0.1:43118/callback/**
http://127.0.0.1:43119/callback/**
http://127.0.0.1:43120/callback/**
http://127.0.0.1:43121/callback/**
http://127.0.0.1:43122/callback/**
```

Les jokers suivent les règles de Supabase : les **séparateurs sont `.` et `/`**.
`*` remplace une suite de caractères **sans franchir** un séparateur, `**`
franchit aussi les séparateurs. Ici le chemin est `/callback/<état>`, où l'état
est en base64url (lettres, chiffres, `-`, `_`) : il ne contient aucun séparateur,
donc `*` suffirait, et `**` marche aussi — les six lignes ci-dessus prennent
`**` pour rester valables si le chemin gagnait un niveau. Ce qui casse en
pratique n'est pas le joker mais un **port oublié** : Jarvis passe au port
suivant quand le précédent est occupé, et une adresse absente de la liste est
refusée par Supabase.

### 4. Activer Google

1. Dans [Google Cloud Console](https://console.cloud.google.com), créer un
   projet « Jarvis ».
2. **APIs & Services → OAuth consent screen** : type **External**, nom de
   l'application `Jarvis`, courriel d'assistance et courriel du développeur.
   Laisser les scopes par défaut (`email`, `profile`, `openid` sont ajoutés
   seuls). En mode **Testing**, ajouter chaque compte Google qui doit tester
   (limite de 100 comptes) ; pour un usage large, publier l'application
   (vérification Google non requise pour ces trois scopes).
3. **APIs & Services → Credentials → Create credentials → OAuth client ID** :
   type **Web application**, nom `Jarvis (Supabase)`, et dans
   **Authorized redirect URIs** :

```
https://lrmnovhhxgfjbjcocyxe.supabase.co/auth/v1/callback
```

   (c'est l'adresse du projet déjà inscrit dans le code ; Supabase l'affiche
   aussi, en lecture seule, dans l'écran de l'étape suivante).
4. Copier le **Client ID** et le **Client secret**.
5. Dans Supabase : **Authentication → Providers → Google**, activer, coller les
   deux valeurs, **Save**.
6. Facultatif : **Authentication → Providers → Email** peut être désactivé,
   puisque Jarvis ne propose que Google.

### 5. Reconstruire et vérifier

```powershell
cd jarvis-win
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Puis, dans l'application (Debug ou installeur) :

1. **Réglages → Compte → Se connecter avec Google** : le navigateur s'ouvre, le
   choix du compte Google apparaît, puis une page « Connexion terminée ».
2. Le statut affiche « Connecté (adresse) ». Dans Supabase → **Authentication →
   Users**, la ligne du compte doit exister.
3. **Envoyer mon profil** : le message « Profil enregistré dans ton compte »
   doit apparaître, et Supabase → **Table Editor → profiles** doit montrer la
   ligne (prénom, classe, ton, palette).
4. **Se déconnecter** : la session disparaît de **Authentication → Sessions**
   (la révocation est faite côté serveur).

### Si ça bloque

| Message | Cause | Remède |
| --- | --- | --- |
| « Adresse de retour non autorisée dans le projet Supabase » | port utilisé absent de Redirect URLs (une seule ligne déclarée, ou un autre port) | ajouter les six lignes de l'étape 3 |
| « La connexion Google n'est pas activée sur le projet Supabase » | fournisseur Google désactivé | étape 4.5 |
| « La table « profiles » n'existe pas encore » | SQL non exécuté | étape 2 |
| « Le projet Supabase refuse l'accès à cette ligne (politique RLS) » | politiques RLS absentes ou compte différent | réexécuter `supabase/schema.sql` |
| « Les ports 43117 à 43122 sont occupés » | autre programme sur ces ports | fermer ce programme (l'allowlist couvre déjà toute la plage) |
| Le navigateur reste sur Supabase puis revient sans connexion | adresse de retour acceptée mais code non reçu | vérifier que le projet répond en PKCE : Jarvis n'envoie que `code_challenge` |

## Dépôt de cours, recherche web et quiz oral

Arrivés après la 2.23, le **dépôt de cours** (2.23.2) lit, depuis la 2.23.4, les
fichiers texte, Markdown, Word, **PDF** (texte embarqué, flux compressés
compris) et **photos** (OCR de Windows, aucune clé) ; l'outil `cours_cherche`
retrouve le passage en citant le fichier, et la **page** pour un PDF. Un PDF
scanné n'a pas de texte : c'est la photo de la page que l'OCR lit. La
**recherche web sourcée** passe par Brave
(clé gratuite) ou Wikipédia, avec l'adresse de chaque extrait. Le **quiz oral**
existe depuis la 2.23.3 (`Core/OralQuiz.cs`) : correction locale sans service,
réponse au clavier ; la réponse à voix haute passe par le micro et Whisper, donc
par une clé Groq. Moodle, les rappels de devoirs et le contrôle du PC sont portés
(`Core/MoodleClient.cs`, `CheckReminders`, `Core/ComputerTools.cs`).

## Installer

`installer/Output/Jarvis-Setup.exe` :

- installation **par utilisateur** dans `%LOCALAPPDATA%\Jarvis`, sans droits
  administrateur ;
- raccourcis menu Démarrer et désinstalleur, raccourci Bureau et démarrage
  automatique en options décochées ;
- ferme une instance en cours avant de copier les fichiers (sinon Windows
  garde l'ancien programme) ;
- remplace l'ancienne version Python installée dans le même dossier : il
  supprime son moteur `_internal` et son entrée « Jarvis 1.0.0 » restée dans la
  liste des applications ;
- la version installée se lit dans les propriétés de
  `%LOCALAPPDATA%\Jarvis\Jarvis.exe` (2.29.0 pour cette version) ;
- les licences des deux polices embarquées (Outfit, Inter) sont copiées dans
  `%LOCALAPPDATA%\Jarvis\licences`, avec `THIRD_PARTY_NOTICES.md`.

L'installateur est compilé depuis `installer/Jarvis.iss` ; sa version est relue
dans l'exe publié.

Les paliers gratuits relevés (LLM, dictée, voix, images) sont détaillés dans
[`docs/fournisseurs-gratuits.md`](../docs/fournisseurs-gratuits.md).

## Compétences et connecteurs

Une compétence est un fichier Markdown dans `%APPDATA%\Jarvis\skills`. Son
en-tête donne le nom, la description et les mots-clés qui la déclenchent :

```markdown
---
nom: presentation
description: Préparer un exposé avec un plan solide
mots-cles: exposé, diaporama, powerpoint
---

Les consignes de méthode, en clair, pour le modèle.
```

Un connecteur est un serveur MCP local, déclaré dans
`%APPDATA%\Jarvis\mcp.json` (Réglages → Compétences et connecteurs →
Configurer les connecteurs) :

```json
{
  "serveurs": [
    {
      "nom": "fichiers",
      "commande": "npx",
      "arguments": ["-y", "@modelcontextprotocol/server-filesystem", "C:\\Users\\toi\\Documents"],
      "repertoire": "",
      "active": true
    }
  ]
}
```

- `commande` doit être un exécutable présent sur l'ordinateur (`npx`, `node`,
  `uvx`, un `.exe` ou `bun`) ; `arguments` lui sont passés tels quels.
- `active: false` garde la déclaration sans la démarrer.
- Le bouton **Tester** affiche, pour chaque serveur, le nombre d'outils trouvés
  ou l'erreur exacte. Les outils apparaissent dans le schéma du modèle au tour
  suivant.
- Un serveur MCP tourne avec les droits de l'élève : n'y branche que des
  serveurs de confiance.

## Construire

Prérequis : SDK .NET 10 (le dépôt utilise un SDK local dans `../.dotnet/`).

```powershell
./build.ps1                                   # publish\Jarvis.exe autonome
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\Jarvis.iss
```

La version de l'installateur est relue dans l'exe publié : monter `<Version>`
dans `Jarvis.csproj`, reconstruire, puis compiler l'installateur suffit. Aucun
autre numéro de version n'est à tenir à jour.

Sans SDK installé sur la machine, le SDK local du dépôt suffit :

```powershell
..\.dotnet\dotnet.exe build Jarvis.csproj
```

À la main :

```powershell
dotnet publish Jarvis.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o publish
```

Exécutable de 1,5 Mo (nécessite le runtime .NET 10 Desktop) :

```powershell
dotnet publish Jarvis.csproj -c Release -r win-x64 --self-contained false -o publish
```

## Tests

Les tests couvrent la logique qui ne dépend pas de l'écran : calcul d'une
expression, nettoyage du texte lu à voix haute, rapprochement d'un devoir avec
une phrase, échelle de révision, et le schéma des outils. Le tableau a
ses propres tests : le format `.board` fait l'aller-retour sans rien perdre, le
validateur signale les identifiants en double et les formes vides, la mise en
page ramène tout dans la zone, un carré est bien construit sur son côté, et le
partage se teste sur la boucle locale : un pair sans le code ne reçoit rien, un
code faux ne donne pas le document, et le bon code transmet le document entier.

Les réglages y passent aussi, hors écran : `Jarvis.Tests/SettingsPageTests.cs`
construit la vraie page sur un fil STA, avec une configuration et des secrets
jetables. Le fichier de configuration sert de témoin — s'il n'apparaît pas,
c'est qu'afficher ou recharger les réglages n'a rien écrit.

```powershell
..\.dotnet\dotnet.exe test Jarvis.Tests\Jarvis.Tests.csproj
```

Les vérifications visuelles (`--snapshot`, `--board-check`, `--board-json`…) restent
à part : elles pilotent une vraie fenêtre et ne tournent pas en intégration
continue.

## Vérifier les vraies données

Une fois connecté, cette commande lit l'agenda et le cahier de textes avec les
jetons enregistrés et écrit un résumé lisible :

```powershell
& "$env:LOCALAPPDATA\Jarvis\Jarvis.exe" --ent-check "$env:USERPROFILE\Desktop\ent-check.txt"
```

Le fichier contient le profil, l'identifiant élève, les jours de la semaine avec
les cours (heure, matière, annulation) et les devoirs à venir. Il contient des
données personnelles : à relire avant de le partager.

## Structure

```
App.xaml / App.xaml.cs     démarrage, instance unique, raccourci global, micro
App.Dev.cs                 commandes de vérification (--ent-check, --board-check…)
Core/AppConfig.cs          réglages JSON (%APPDATA%\Jarvis), version et migration
Core/Log.cs                journal local (%APPDATA%\Jarvis\jarvis.log)
Core/SecretStore.cs        clés d'API et jetons ENT chiffrés (DPAPI)
Core/LlmClient.cs          Groq / OpenRouter / UnoRouter / modèle local
Core/ChatService.cs        historique, prompt système, réponse vocale
Core/ToolBox.cs            outils que le modèle appelle (schéma : tools.schema.json)
Core/BoardModel.cs         document du tableau (formes typées, étapes, encre)
Core/BoardJson.cs          lecture et écriture du format .board
Core/BoardBuilder.cs       JSON de l'outil → document validé
Core/BoardValidator.cs     défauts du tableau (identifiants, géométrie, étapes)
Core/BoardLayout.cs        cadrage des formes dans la zone
Core/BoardStore.cs         tableaux enregistrés (%APPDATA%\Jarvis\tableaux)
Core/BoardShare.cs         partage en réseau local (document complet par envoi)
Core/Skills.cs             compétences Markdown (%APPDATA%\Jarvis\skills)
Core/Mcp.cs                connecteurs MCP (serveurs stdio, JSON-RPC)
Core/Voice.cs              Windows (WinRT, repli SAPI) / ElevenLabs
Core/SystemVoices.cs       voix modernes de Windows et synthèse en WAV
Core/Downloads.cs          téléchargement (module du mot d'activation)
Core/WakeWord.cs           « Hey Jarvis » (openWakeWord ONNX) + capture 16 kHz
Core/Microphone.cs         capture 16 kHz + Whisper
Core/Ent/EntAuth.cs        OIDC, jetons, établissement
Core/Ent/EntClient.cs      agenda et cahier de textes (JSON:API)
Core/Ent/EntService.cs     cache et état de connexion
Ui/OrbView.cs              le personnage, dessiné à la main
Ui/OrbWindow.xaml          la boule flottante
Ui/MainWindow.xaml         barre de titre, rail, hôte de pages
Ui/ChatPage.xaml           discussion
Ui/SchedulePage.xaml       emploi du temps
Ui/HomeworkPage.xaml       cahier de textes
Ui/NotesPage.xaml          notes et absences de l'ENT
Ui/SettingsPage.xaml       réglages (câblage)
Ui/Settings/               une section de réglages par fichier (clés, ENT, voix…)
Ui/RevisionPage.xaml       fiches de révision
Ui/BubbleWindow.xaml       bulle à côté de la boule
Ui/ReminderWindow.xaml     rappel des devoirs
Core/RevisionStore.cs      fiches et échéances (J+1…J+30)
Ui/LoginWindow.xaml        connexion WebView2 (ENT et Moodle)
Ui/Theme.xaml              palette et styles
Ui/BoardWindow.cs          fenêtre du tableau (outils, lecture, fichiers)
Ui/BoardSurface.cs         gestes : encre, déplacement, zoom, sélection
Ui/BoardRenderer.cs        peinture d'un document (aucun état)
Ui/BoardTemplates.cs       modèles de départ (frise, carte, organigramme)
installer/Jarvis.iss       installateur Inno Setup
Assets/jarvis.ico          icône (générée par tools/make-icon.ps1)
Jarvis.Tests/              tests xunit (dotnet test)
```

## Outils de développement

```powershell
./Jarvis.exe --snapshot design\ui-chat.png      # rendu PNG de la discussion
./Jarvis.exe --snapshot design/ui-settings.png  # rendus des réglages
./Jarvis.exe --snapshot design/ui-schedule.png  # emploi du temps (données de démo)
./Jarvis.exe --snapshot design/ui-homework.png  # cahier de textes (données de démo)
./Jarvis.exe --snapshot design/ui-empty.png     # état vide
./Jarvis.exe --snapshot design/ui-revision.png  # révision (fiche de démo)
./Jarvis.exe --motion-check design/motion.txt   # rejoue toutes les animations et note « ok »
./Jarvis.exe --board-check design/ui-board.png  # rendu PNG du tableau (Thalès)
./Jarvis.exe --board-json figure.json out.png   # JSON de l'outil → tableau, avec contrôle
./Jarvis.exe --share-check share.txt            # partage hôte/élève sur la boucle locale
./Jarvis.exe --ent-login                        # ouvre la connexion ENT directement
./Jarvis.exe --ent-check rapport.txt            # résumé des vraies données ENT
./Jarvis.exe --ent-search "Lycée ..." ent.txt   # ENT (SSO, code EMS) d'un établissement
./Jarvis.exe --school-brief "mes devoirs" brief.txt  # faits ENT + Moodle envoyés au modèle
./Jarvis.exe --moodle-check moodle.txt          # jeton, site et échéances Moodle réelles
./Jarvis.exe --voice-render "bonjour" voix.wav  # synthèse Windows dans un fichier, sans lecture
./Jarvis.exe --edge-render "bonjour" voix.mp3   # voix naturelle gratuite (Denise)
./Jarvis.exe --brain-sync brain.txt             # remplit le coffre et liste ses notes
./Jarvis.exe --brain-recall "mes maths" memory.txt  # ce que le cerveau retrouve
./Jarvis.exe --tools-check "mes devoirs" tools.txt  # outil choisi, résultat et réponse
./Jarvis.exe --wake-probe hey.wav note.txt      # note « Hey Jarvis » d'un WAV 16 kHz
tools/smoke.ps1                                 # boule -> clic -> fenêtre -> boule cachée
tools/fullscreen-test.ps1                       # boule au-dessus d'un plein écran
tools/capture.ps1 / capture-window.ps1          # captures d'écran
tools/inspect-windows.ps1 Jarvis                # fenêtres du process
tools/make-icon.ps1                             # régénère Assets\jarvis.ico
```

Les rendus de contrôle sont dans `design/`.

Ces commandes ne sont compilées qu'en **Debug** : `build.ps1` et
`dotnet publish -c Release` produisent un exe sans `App.Dev.cs`, qui n'a rien à
faire chez l'élève.
