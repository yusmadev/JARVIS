# Prompt à donner à Claude — site de directions visuelles pour Jarvis

Copie tout ce qui suit dans une nouvelle conversation, sans rien ajouter.

---

Tu vas travailler sur **Jarvis**, une application Windows existante. Ta mission : produire un **site** qui présente plusieurs directions visuelles possibles pour cette application, sans en privilégier une, puis, quand je t'aurai dit laquelle je choisis, me **décrire ce style choisi** assez précisément pour qu'il serve de brief.

Tu ne dois imposer aucun style dès le départ. Pas de palette imposée, pas de typographie imposée, pas de « direction recommandée ». Ton travail est d'explorer, de rendre chaque piste crédible et lisible, et de me laisser choisir.

## 1. Le projet, factuellement

Jarvis est un assistant scolaire de bureau pour un lycéen français, sur son PC personnel. C'est une application C# / .NET 10 / WPF, Windows uniquement, composée de deux fenêtres :

- une **boule flottante**, transparente, toujours au-dessus des autres fenêtres, déplaçable, dont le diamètre va de 40 à 120 px. Elle change d'apparence selon quatre états : repos, écoute, parole, réflexion.
- une **fenêtre principale** qui contient quatre pages : une discussion avec l'IA, l'emploi du temps de la semaine, le cahier de textes (devoirs et échéances), des réglages.

Ce qu'il fait : il écoute (« Hey Jarvis » met la boule en écoute sans ouvrir la fenêtre), il répond à l'écrit et à l'oral, il s'interrompt quand on lui parle par-dessus, il affiche les cours et les devoirs importés de l'ENT du lycée, et il aide à travailler le soir.

Le contexte d'usage compte plus que le style : un seul utilisateur, tard, fatigué, sur un écran de 1280 à 1920 px, avec la boule qui reste visible par-dessus les autres applications pendant qu'il travaille.

## 2. Contraintes techniques, non négociables

Elles limitent ce qui est réalisable, pas ce que ça doit évoquer.

- WPF, sans paquet supplémentaire : ce qui se dessine doit se dessiner avec ce que WPF fournit (formes, brushes, DrawingBrush, animations, effets). Pas de bibliothèque d'icônes, pas de police téléchargée.
- Deux familles typographiques maximum, dont au moins une disponible sur un Windows standard.
- L'interface doit tenir à 100 %, 125 % et 150 % de mise à l'échelle Windows.
- Les animations doivent avoir un chemin sans animation (réglage système « animations réduites »).
- Cibles cliquables d'au moins 32 px, focus clavier visible.
- La grille d'emploi du temps doit rester alignée en défilant verticalement.

## 3. Le livrable : un site autonome

Un seul fichier `index.html`, autonome (CSS et JS inline, aucune dépendance externe, aucune image distante, aucune police distante). Le site s'ouvre en double-cliquant dessus et doit être lisible aussi bien à 1440 px qu'à 430 px de large.

Il présente **trois ou quatre directions visuelles réellement différentes** — pas trois variantes de la même chose. Chacune doit être assez aboutie pour qu'on puisse se projeter, et assez honnête pour qu'on voie ses limites.

Pour chaque direction, le site doit montrer :

1. **Un nom et une intention en une phrase** — ce que la direction cherche à faire ressentir, et à quel moment de la journée elle correspond.
2. **La palette** : les couleurs en pastilles avec leur code hexadécimal et leur rôle (fond, surface, texte, texte secondaire, filet, accent d'action, état d'écoute, état de réflexion, erreur). Pas plus de huit couleurs utiles.
3. **La typographie** : les deux familles réellement disponibles sous Windows, leurs tailles et leur rôle, avec un spécimen écrit en vrai.
4. **La boule dans ses quatre états**, à taille réelle (40 px et 96 px), animée si la direction le justifie.
5. **Un écran de discussion** avec une question d'élève et une réponse de Jarvis, un champ de saisie et le bouton micro.
6. **Un extrait d'emploi du temps** : colonne d'heures, cinq jours, un cours de deux heures, aujourd'hui mis en évidence.
7. **Les règles de mouvement** : ce qui bouge, quand, pendant combien de temps, et ce qui ne bouge jamais.
8. **Une fiche de style rédigée** : trois à cinq phrases en prose qui décrivent la direction comme on décrirait un objet à quelqu'un qui ne l'a pas vu, plus une liste « à faire / à éviter » propre à cette direction.

Termine le site par un **tableau de comparaison honnête** (densité, chaleur, lisibilité de nuit, tenue à 125 %, effort d'implémentation en WPF) et par une courte section « comment choisir » qui explique ce qu'il faut regarder, sans désigner de gagnant. Une fonctionnalité utile : un sélecteur d'état (repos / écoute / parole / réflexion) qui s'applique à la boule de la direction affichée, et un moyen simple de basculer d'une direction à l'autre sans recharger la page.

## 4. Comment doivent être les directions

Cherche des partis pris franchement distincts, par exemple : quelque chose de très sobre et instrumenté ; quelque chose de chaleureux et manuscrit ; quelque chose de dense et tabulaire, proche d'un emploi du temps papier ; quelque chose de minimal, réduit à une ligne et une boule. Ce sont des exemples de registres, pas une liste à suivre : choisis les directions qui te semblent les plus justes pour ce projet, et explique en une phrase pourquoi ces directions-là plutôt que d'autres.

Chaque direction doit assumer un point faible et le dire. Une direction sans défaut annoncé n'est pas crédible.

Le contenu doit être écrit en français, avec des données plausibles (vraies matières de première, vrais horaires, vrais types de devoirs), jamais du faux texte du type « Lorem ipsum ».

Ne cherche pas à deviner ce que je préfère. Ne me propose pas une synthèse des quatre au milieu du site.

## 5. Le dernier livrable : décrire le style que je choisis

Quand le site est prêt, arrête-toi et demande-moi quelle direction je retiens (ou demande-moi de décrire le mélange que je veux, si je choisis des éléments de plusieurs).

Une fois que je te l'ai dit, ta réponse finale doit **uniquement** décrire le style retenu, sous une forme directement réutilisable comme brief :

- un paragraphe d'intention (ce que ça doit évoquer, dans quelles conditions d'usage) ;
- la palette définitive en tableau, avec rôle et code hexadécimal ;
- les deux familles typographiques, leurs tailles et leur usage ;
- la géométrie : rayons, épaisseurs de filets, espacements, grille ;
- le comportement de la boule dans les quatre états ;
- les règles de mouvement et ce qui est interdit ;
- cinq à huit puces « ce qui fait ce style » et autant de « ce qui le casse ».

N'écris rien sur les directions que je n'ai pas choisies. Pas de comparatif, pas de « j'aurais aussi pu ». Pas de code, pas de XAML : seulement la description du style, en prose et en tableaux, pour que je puisse la donner telle quelle à la personne qui implémentera l'interface.

## 6. Ce que je ne veux pas

- Un style imposé d'entrée, une « recommandation » ou un favori caché.
- Quatre directions déclinées de la même palette.
- Des cartes de même rayon avec la même ombre douce partout, un fond presque noir avec un accent acide, des étiquettes en capitales espacées au-dessus des titres, des séparateurs en points médians.

## 7. Format de travail

Travaille par étapes courtes et dis-moi ce que tu fais : d'abord les directions et leur intention, puis le site complet, puis la question du choix. Ne produis pas la description finale avant que je te l'aie demandé.
