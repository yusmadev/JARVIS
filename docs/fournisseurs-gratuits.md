# Fournisseurs gratuits pour Jarvis

Relevé du 27 novembre 2026. Les quotas changent souvent : vérifie la page
« limits » du fournisseur avant de t'appuyer dessus. Aucune clé ne doit être
écrite dans le dépôt : Jarvis les range dans son coffre local (`SecretStore`).

## Modèles de langage (LLM)

| Fournisseur | Palier gratuit | Ce qu'il faut savoir |
|---|---|---|
| **Groq** | 30 req/min, 1 000 req/jour, 8 000 tokens/min, 200 000 tokens/jour sur `gpt-oss-120b`, `gpt-oss-20b` et Qwen | Déjà pris en charge par Jarvis (fournisseur `groq`). Rapide, sans carte bancaire. Le plafond de tokens est la vraie limite. |
| **OpenRouter** | modèles `:free` : 20 req/min, 50 req/jour (1 000/jour après 10 $ de crédits achetés) | Déjà pris en charge (`openrouter`). Le catalogue gratuit change souvent ; Jarvis sait retomber sur un autre modèle. |
| **Cloudflare Workers AI** | 10 000 « neurons »/jour, 300 req/min | Gratuit sur le plan Workers. Il faudrait ajouter le fournisseur (endpoint compatible OpenAI). Attention : les modèles lourds demandent le plan payant. |
| **Mistral (mode Free)** | allocation mensuelle, limites par modèle dans la console | Sans carte bancaire. Endpoint compatible OpenAI (`https://api.mistral.ai/v1`) : ajout possible comme fournisseur. Les prompts peuvent servir à l'entraînement sauf opt-out. |
| **Google AI Studio (Gemini)** | palier gratuit par modèle et par projet, quotas affichés dans AI Studio | **Inutilisable ici** : les conditions de l'API réservent le palier gratuit aux applications qui ne servent pas d'utilisateurs dans l'EEE (donc pas la France), exigent 18 ans et interdisent une application destinée aux moins de 18 ans. Le contenu gratuit peut aussi servir à entraîner Google. Retiré de la cascade. |
| **Cerebras** | plus de palier gratuit depuis juillet 2026 : essai de 5 $ valable 30 jours, **carte bancaire obligatoire** | Retiré de la cascade. Une clé déjà saisie ne sert qu'à un compte payant. |
| **Ollama (local)** | illimité, aucune clé | Déjà pris en charge (`ollama`). Le plus sûr pour la vie privée ; qualité dépend du modèle et de la machine. |

Ordre par défaut de Jarvis : **OpenRouter → Groq → Mistral → UnoRouter → Ollama**.
OpenRouter vient en tête parce qu'il s'obtient en un clic depuis la fenêtre de
premier lancement, sans recopier de clé.

## Voix

| Fournisseur | Palier gratuit | Remarque |
|---|---|---|
| **Groq Whisper** | 20 req/min, 2 000 req/jour | Déjà utilisé par Jarvis pour la dictée (`groq`). |
| **Edge TTS** | gratuit, sans clé | Déjà utilisé pour la voix hors ligne. |
| **Piper** | gratuit, local | Synthèse hors ligne, aucune connexion ; à ajouter si tu veux une voix locale de meilleure qualité. |

## Images (recherche / banques)

| Fournisseur | Palier gratuit | Conditions à respecter |
|---|---|---|
| **Pexels** | 200 req/h, 20 000 req/mois ; illimité gratuit sur demande | Lien visible vers Pexels et crédit du photographe. **Nouvelles clés en pause** depuis fin 2026 : vérifie si tu peux en obtenir une. |
| **Unsplash** | 50 req/h en mode démo, 1 000 req/h après approbation « production » | Attribution photographe + Unsplash, et hotlink de `photo.urls` obligatoire. |
| **Pixabay** | 100 req/60 s, 500 résultats max par requête | Mise en cache 24 h, pas de hotlink permanent, pas de téléchargement massif. |
| **Openverse** | sans clé ; environ 20 req/min et 200 req/jour en anonyme | Licences Creative Commons : chaque résultat porte sa licence et son attribution. Certaines sont non commerciales. |
| **Wikimedia Commons** | sans clé ; 10 req/min en anonyme, 200 req/min avec un `User-Agent` correct | Licence propre à chaque fichier ; idéal pour les images historiques et scientifiques. |

Pour une future fonction « illustre ce paragraphe » dans le tableau blanc, le
plus simple est **Pexels** ou **Pixabay** (photo réelle), et **Wikimedia
Commons** pour les documents historiques. Unsplash impose le hotlink, donc
l'image dépend du réseau ; Pexels et Pixabay autorisent un téléchargement
local, préférable pour un tableau hors ligne.

## Ce qui n'est pas gratuit (ou plus)

- Bing Image Search : API retirée en 2025.
- Google Custom Search JSON : fermé aux nouveaux clients, arrêt annoncé au 1er janvier 2027.
- ElevenLabs : palier gratuit très court, à vérifier avant de s'y appuyer.
