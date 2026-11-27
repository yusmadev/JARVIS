> **Version archivée.** Le produit actif est [`../jarvis-win/`](../jarvis-win/)
> (C# / WPF). Ce dossier Python n'est plus maintenu : voir `ARCHIVE.md`.

# Jarvis

Un assistant scolaire personnel pour Windows. Une boule lumineuse posée sur le bureau,
et une vraie fenêtre plein écran quand tu veux parler, lire ou régler. Il connaît
ton emploi du temps, tes devoirs et tes cours, et il prend la parole quand quelque
chose mérite ton attention — un contrôle qui approche, un devoir en retard, un
message non lu. Fermer la fenêtre ne quitte pas Jarvis : la boule reste là.

## Ce qu'il fait

- **Emploi du temps, devoirs, messages, absences** depuis Mon Bureau Numérique.
- **Moodle** du lycée, avec le même compte ÉduConnect.
- **  Cours** : PDF, DOCX, textes et photos déposés sur le personnage, puis
  interrogeables (« cherche dans mes cours la dérivée d'une composition »).
- **Initiative** : toutes les 5 minutes, il regarde s'il y a un signal (contrôle
  dans l'EDT, devoir dû sous 48 h, message non lu, échéance Moodle). Si oui, il
  dit une phrase utile avec une recommandation ; sinon il se tait.
- **Voix** : maintiens `Ctrl + Alt + Espace`, parle, relâche. Il transcrit
  (Whisper chez Groq) et répond avec une **voix neuronale française** : six voix
  au choix (Denise, Éloïse, Vivienne, Henri, Rémy, Charline), écoutables d'un clic
  dans les réglages. Rien à installer, et un rendu très éloigné de la voix de
  Windows.
- **Mot d'activation** (option, téléchargé à la demande) : dis « Hey Jarvis »
  puis parle, sans lâcher le clavier. Le module pèse 78 Mo à télécharger et
  ~250 Mo sur le disque ; il n'est **pas** dans l'installateur. Le raccourci
  `Ctrl + Alt + Espace` marche sans lui.
- **Écriture** : clique sur la boule : la fenêtre s'ouvre en plein écran, avec
  l'emploi du temps à gauche et la conversation à droite. « Réduire dans la
  boule » la referme sans quitter Jarvis.
- **Rappels** : « rappelle-moi de réviser l'histoire dans 30 minutes ». Il le dit
  à voix haute et l'affiche à l'heure dite, même après un redémarrage.
- **Recherche web sourcée** : « cherche… ». Nécessite une clé Exa gratuite
  (dashboard.exa.ai), à coller dans les réglages ; il cite ses URL.
- **Quiz oral** : « interroge-moi sur la Révolution » — il fabrique des questions
  à partir de tes cours déposés, te les pose une à une et corrige.
- **Mémoire durable** : il retient tes préférences et tes difficultés au fil des
  conversations (tous les 10 échanges), et « oublie ça » fonctionne.
- **Notes datées** : « note : penser à rendre le DM » — horodatées et cherchables.
- **Ton réglable** : direct, neutre ou majordome, dans les réglages.
- **Quota quotidien** : compteur par fournisseur (Groq, Gemini, OpenRouter),
  bascule automatique vers le suivant quand le plafond gratuit est atteint.
- **Lecture de l'écran** (option, désactivée par défaut) : « lis mon écran »,
  « c'est quoi cette erreur ? ». La capture part chez Gemini uniquement si tu
  l'as autorisée dans les réglages.
- **Contrôle du PC**, limité et désactivé par défaut : ouvrir une application de
  la liste blanche, le son, verrouiller la session.
- **Brouillons de messages** : il prépare le texte, tu le valides et tu l'envoies
  depuis la messagerie. Il n'envoie jamais rien tout seul.

## Installation

### Le plus simple : l'installateur Windows

1. Télécharge `Jarvis-Setup-1.0.0.exe` dans la page **Releases** du dépôt GitHub.
2. Double-clique dessus, choisis les raccourcis, installe. Aucun Python n'est
   nécessaire : tout est empaqueté. L'installateur pèse 36 Mo et Jarvis occupe
   115 Mo une fois installé.
3. Lance Jarvis depuis le menu Démarrer. La boule apparaît en bas au centre.
4. Clic droit sur la boule → **Réglages** : les identifiants et les clés se
   configurent dans la fenêtre plein écran. C'est aussi là qu'on télécharge le
   mot d'activation, si on le veut.

La version portable existe aussi : télécharge `Jarvis-portable.zip`, décompresse-le
et lance `Jarvis.exe`.

### Depuis les sources (développement)

1. Double-clique sur `install.bat` (crée `.venv` et installe PyQt6, sounddevice,
   comtypes, pypdf, python-docx, edge-tts).
2. Double-clique sur `jarvis.bat`. La boule apparaît en bas au centre, la fenêtre
   s'ouvre au clic.
3. Clic droit sur la boule → **Réglages** :
   - identifiant et mot de passe **ÉduConnect** (chiffrés avec ton compte
     Windows, jamais écrits en clair) ;
   - une clé **Groq** gratuite (console.groq.com/keys) pour le raisonnement ;
   - éventuellement une clé **Gemini** (gratuite) pour lire les photos de cours.
4. Clique **Se connecter à l'ENT**, puis **Connecter Moodle**.

Le mot de passe n'est utilisé que pour ouvrir le CAS. Si ton compte demande un
code de vérification (2FA), la connexion automatique s'arrête proprement :
utilise **Connexion manuelle** — tu te connectes dans ton navigateur et tu colles
l'URL `skoapp-prod://…` dans le champ prévu.

## Raccourcis

| Geste | Effet |
|---|---|
| `Ctrl + Alt + Espace` (maintenu) | parler |
| `Ctrl + Alt + S` | arrêter la voix et l'enregistrement |
| clic sur la boule | ouvrir / réduire la fenêtre plein écran |
| clic droit sur la boule | menu (Ouvrir, pages, Recentrer, Quitter) |
| glisser la boule | la déplacer (position mémorisée) |
| déposer un fichier sur la boule | l'ajouter aux cours |
| icône de la zone de notification | rouvrir, parler, réglages, quitter |

## Où vivent les données

Tout est dans `%USERPROFILE%\.jarvis\` (dont `ecran.png`, la dernière capture
utilisée pour la lecture de l'écran) :

- `config.json` — réglages, modifiable à la main ;
- `secrets.dat` — mot de passe, clés et jetons, chiffrés par DPAPI ;
- `state.json` — historique, devoirs cochés, mémoire ;
- `cours\` — copies des documents et texte extrait ;
- `ecoute\` — le module « Hey Jarvis » s'il a été téléchargé (supprimable d'un
  clic dans les réglages) ;
- `jarvis.log` — journal (sans secret).

## Limites connues

- Le CAS du Grand Est peut imposer une vérification en deux étapes : dans ce
  cas, seule la connexion manuelle fonctionne.
- Moodle dépend des fonctions AJAX autorisées par l'établissement ; si elles
  sont bloquées, Jarvis le signale au lieu d'inventer.
- Les notes ne sont pas encore exposées (l'API demande des identifiants de
  période propres à chaque établissement).
- L'envoi de message passe par la messagerie après validation du brouillon :
  l'API d'écriture des communications n'est pas documentée publiquement.
- Certains PDF scannés ne contiennent pas de texte : dépose une photo, Gemini
  s'en charge.
- La voix neuronale a besoin d'Internet (le texte part chez Microsoft, comme
  pour la transcription). Hors connexion, Jarvis utilise la voix SAPI locale.
- Le mot d'activation « Hey Jarvis » est un module facultatif, absent de
  l'installateur : on le télécharge depuis les réglages (78 Mo, ~250 Mo une fois
  décompressé). Sans lui, `Ctrl + Alt + Espace` reste le geste pour parler.
- Quand le module est actif, le micro reste ouvert en permanence : rien n'est
  conservé ni envoyé tant que la phrase n'a pas été prononcée, mais c'est à
  savoir si tu parles de choses privées à côté du PC.

## Construire Jarvis.exe

Sur un PC Windows avec Python 3.11+ :

1. `build.bat` installe les dépendances, fabrique `design/jarvis.ico`, puis
   produit la version portable dans `dist\Jarvis\Jarvis.exe` (~110 Mo).
2. Il enchaîne avec l'installateur si Inno Setup 6 est présent
   (`winget install JRSoftware.InnoSetup` — le script cherche l'outil dans le
   profil utilisateur comme dans `Program Files`). Le fichier sort dans
   `installer\Output\Jarvis-Setup-1.0.0.exe` (~36 Mo).
3. `Jarvis.exe --voice-probe` écrit dans `jarvis.log` si la voix neuronale
   répond : pratique quand un réseau d'établissement la bloque.
   `Jarvis.exe --wake-probe` fait de même pour le module d'écoute (il vérifie
   que le modèle se charge depuis le dossier téléchargé).
4. `tools/pack_wake.py` régénère `wake-lock.json`, la liste des roues et des
   modèles à télécharger, avec leurs empreintes SHA-256. À relancer seulement
   si on change les versions de numpy, scipy, scikit-learn, onnxruntime ou
   openWakeWord.

L'archive contient aussi `.github/workflows/build-windows.yml` : pousser un tag
`v1.0.0` faisait construire l'installateur par GitHub Actions.

## Architecture

```
app/
  ent/       auth OIDC + CAS, client de l'API Skolengo
  moodle/    session CAS partagée, AJAX Moodle
  courses.py bibliothèque locale (PDF, DOCX, photos)
  llm.py     Groq → Gemini → OpenRouter, bascule automatique
  tools.py   outils exposés au modèle
  agent.py   boucle agentique + briefings
  proactive.py  détection des signaux et prise de parole
  voice.py   micro, Whisper, six voix neuronales edge-tts, nettoyage du texte
  ecoute.py  mot d'activation facultatif : téléchargement, vérification, écoute
  hotkey.py  crochet clavier bas niveau (push-to-talk)
  ui/        boule animée, fenêtre plein écran, légende, icône de notification
  main.py    assemblage
```

L'interface est en Qt (PyQt6). Une fois installé, Jarvis occupe 115 Mo sur le
disque et ~145 Mo de mémoire : raisonnable sur 8 Go.
