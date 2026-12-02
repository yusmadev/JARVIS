# Composants tiers

Jarvis embarque les composants ci-dessous. Cette liste remplit l'obligation
d'attribution des licences permissives ; elle ne remplace pas le texte intégral
des licences, disponible aux adresses indiquées.

## Livrés dans l'application

| Composant | Version | Licence | Usage |
|---|---|---|---|
| .NET 10 / WPF (Microsoft) | 10.0 | MIT | exécution |
| Microsoft.ML.OnnxRuntime | 1.23.2 | MIT | modèles ONNX (mot d'activation) |
| NAudio | 2.2.1 | MIT | capture et lecture audio |
| System.Speech (Microsoft) | 10.0.0 | MIT | voix Windows |
| Microsoft.Web.WebView2 (SDK) | 1.0.4370.26 | licence Microsoft | affichage des pages |
| KokoroSharp | 0.8.5 | MIT | moteur de voix locale |
| MisakiSharp | 2.2.0 | Apache-2.0 | phonémisation (portage C#, sans espeak-ng) |
| Runtime Microsoft Edge WebView2 | fourni par Windows | propriétaire Microsoft, redistribué par Microsoft | rendu des pages |
| Outfit (Rodrigo Fuenzalida) | variable, instancié en TTF | SIL Open Font License 1.1 | police des titres |
| Inter (Rasmus Andersson) | variable, instancié en TTF | SIL Open Font License 1.1 | police du texte |

- MIT : <https://opensource.org/license/mit>
- WebView2 : <https://learn.microsoft.com/microsoft-edge/webview2/>
- SIL OFL 1.1 : <https://openfontlicense.org/> — les textes complets des deux
  polices sont livrés dans `Assets/Fonts/OFL-Outfit.txt` et
  `Assets/Fonts/OFL-Inter.txt`.

## Téléchargé à la demande (absent de l'installeur)

| Composant | Licence | Usage |
|---|---|---|
| modèles openWakeWord (ONNX), © David Scripka | Apache-2.0 | détection du mot d'activation |
| modèle Kokoro 82M (ONNX, © hexgrad), voix `ff_siwis` | Apache-2.0 | voix locale facultative |

Texte de la licence : <https://www.apache.org/licenses/LICENSE-2.0>

Si ces modèles sont un jour livrés avec l'application, joignez le texte
Apache-2.0 et conservez la mention de copyright.

## Services appelés (aucun code embarqué)

- Fournisseur de modèle (Groq, OpenRouter, Ollama local…) : les messages partent
  chez le fournisseur réglé par l'élève.
- Voix naturelles Edge : le texte à lire est envoyé à Microsoft le temps de la
  synthèse.
- ElevenLabs, si une clé est réglée : le texte à lire part chez ElevenLabs.
- ENT et Moodle de l'établissement : les pages sont lues avec la session de
  l'élève, sur son ordinateur.

## Outils de fabrication (non livrés)

- Inno Setup — compilation de l'installeur.
- xunit — tests ; le projet `Jarvis.Tests` n'est pas publié.

## Code extérieur non repris

Aucun code des projets AGPL ou GPL examinés lors de la revue des dépôts n'est
intégré : seuls des concepts (liste noire d'applications, état présent, rapport
caviardé) ont été réécrits ici, en C#.
