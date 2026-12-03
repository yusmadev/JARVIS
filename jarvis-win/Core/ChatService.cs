using System.Collections.ObjectModel;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Jarvis.Core;

/// <summary>La conversation : historique, appel du modèle, réponse à voix haute.</summary>
public sealed class ChatService
{
    private const int MaxTurns = 24;
    private readonly AppConfig _config;
    private readonly SecretStore _secrets;
    private readonly LlmClient _llm;
    private readonly Voice _voice;
    private readonly SchoolContext? _school;
    private readonly Brain? _brain;
    private readonly ToolBox? _tools;
    private readonly Skills? _skills;
    private readonly SynchronizationContext _ui;
    private readonly List<ChatMessage> _history = new();
    private CancellationTokenSource? _active;

    public ChatService(AppConfig config, SecretStore secrets, Voice voice, SchoolContext? school = null,
        Brain? brain = null, ToolBox? tools = null, Skills? skills = null)
    {
        _config = config;
        _secrets = secrets;
        _voice = voice;
        _school = school;
        _brain = brain;
        _tools = tools;
        _skills = skills;
        _llm = new LlmClient(config, secrets, tools);
        _ui = SynchronizationContext.Current ?? new SynchronizationContext();
        _voice.SpeakingChanged += speaking => OnUi(() => SpeakingChanged?.Invoke(speaking));
        Restore();
    }

    public ObservableCollection<ChatMessage> Messages { get; } = new();

    public bool IsBusy { get; private set; }

    public string ProviderLabel => _llm.Describe();

    /// <summary>Vrai dès qu'un fournisseur est configuré : l'indicateur en dépend.</summary>
    public bool HasProvider => _llm.HasAnyKey;

    public event Action<bool>? BusyChanged;

    public event Action<bool>? SpeakingChanged;

    /// <summary>Prévenu quand la réponse dit qu'aucune clé n'est configurée.</summary>
    public event Action? KeyMissing;

    /// <summary>Le début d'une réponse : l'interface efface la réflexion précédente.</summary>
    public event Action? ThinkingStarted;

    /// <summary>Un morceau du raisonnement du modèle, affiché au fil de l'eau.</summary>
    public event Action<string>? ThinkingChanged;

    /// <summary>Une étape d'outil, affichée pendant que la tâche se fait.</summary>
    public event Action<string>? StepChanged;

    /// <summary>
    /// La réponse finale, une fois complète : la bulle de bureau s'en sert. Un
    /// message ajouté vide puis rempli ne prévenait personne, si bien que la
    /// bulle ne sortait que pour les erreurs.
    /// </summary>
    public event Action<string>? Replied;

    public void Clear()
    {
        Messages.Clear();
        _history.Clear();
        ChatStore.Delete();
    }

    /// <summary>Une discussion neuve : le fil et son fichier disparaissent.</summary>
    public void Reset()
    {
        Stop();
        Clear();
    }

    /// <summary>
    /// Interrompt la réponse en cours. Le texte déjà reçu reste dans le fil :
    /// l'élève voit où Jarvis s'est arrêté.
    /// </summary>
    public void Stop()
    {
        try
        {
            _active?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // La réponse vient de se terminer : il n'y a plus rien à couper.
        }
        _voice.Stop();
    }

    /// <summary>Le fil de la veille, remis dans la fenêtre au démarrage.</summary>
    private void Restore()
    {
        foreach (StoredTurn turn in ChatStore.Load())
        {
            var message = new ChatMessage(turn.Role, turn.Text)
            {
                SentAt = turn.At == default ? DateTime.Now : turn.At,
            };
            Messages.Add(message);
            _history.Add(new ChatMessage(message.Role, message.Text));
        }
        while (_history.Count > MaxTurns)
        {
            _history.RemoveAt(0);
        }
    }

    /// <summary>
    /// Écrit le fil sur le disque : il survit à la fermeture. Passe par le thread
    /// UI : une réponse ajoutée depuis un thread de pool n'y est encore qu'en
    /// file d'attente, et la sauvegarde emporterait un fil incomplet.
    /// </summary>
    private void Persist() => OnUi(() => ChatStore.Save(Messages));

    /// <summary>
    /// Envoie un tour. <paramref name="speak"/> est faux pour un message tapé :
    /// seules les questions posées à la voix sont lues à haute voix.
    /// </summary>
    public async Task SendAsync(string text, bool speak = true)
    {
        text = text.Trim();
        if (text.Length == 0 || IsBusy)
        {
            return;
        }

        // Une nouvelle question coupe la lecture précédente, tapée ou parlée :
        // sinon les phrases de deux réponses se mélangent dans la file de voix.
        _voice.Stop();

        Append("user", text);
        _history.Add(new ChatMessage("user", text));
        if (_history.Count > MaxTurns)
        {
            _history.RemoveRange(0, _history.Count - MaxTurns);
        }

        IsBusy = true;
        OnUi(() => BusyChanged?.Invoke(true));
        _active?.Dispose();
        _active = new CancellationTokenSource();
        CancellationToken token = _active.Token;
        var all = new StringBuilder();
        var pending = new StringBuilder();
        ChatMessage? reply = null;
        try
        {
            // Le raisonnement du modèle s'affiche pendant qu'il cherche :
            // l'élève voit ce qui se passe au lieu de trois points muets.
            OnUi(() => ThinkingStarted?.Invoke());
            string facts = "";
            string memory = _brain?.Recall(text) ?? "";
            string skills = _skills?.PromptFor(text) ?? "";
            if (_school is not null && SchoolContext.Wants(text))
            {
                try
                {
                    facts = await _school.BuildAsync(text);
                }
                catch (Ent.EntAuthException ex)
                {
                    Reply(ex.Message, speak);
                    return;
                }
                catch (Exception ex)
                {
                    facts = "Les données de l'école n'ont pas pu être lues : " + ex.Message;
                }
            }

            // Le modèle peut demander lui-même les données dont il a besoin
            // (emploi du temps, devoirs, Moodle, notes) au lieu de les deviner.
            var turns = _history.Select(message => new TurnMessage(message.Role, message.Text)).ToList();
            string provider = "";
            bool action = WantsComputer(text) && _config.Control.Enabled;
            bool board = WantsBoard(text);
            bool homework = _config.Ent.StudentId.Length > 0 && WantsHomeworkDone(text);

            // « Oublie ça » : le journal se purge sur demande, sans passer par le
            // modèle — sinon il répondrait qu'il a oublié sans rien effacer.
            if (_brain is not null && WantsForget(text))
            {
                bool everything = HasFoldedWord(text, "tout", "toute", "memoire",
                    "journal", "conversation", "conversations");
                int removed = await _brain.ForgetAsync(everything ? null : text);
                string done = removed == 0
                    ? "Je n'ai rien trouvé à oublier : le journal ne contenait pas ça."
                    : $"C'est oublié : {removed} échange{(removed > 1 ? "s" : "")} " +
                      $"retiré{(removed > 1 ? "s" : "")} du journal.";
                Reply(done, speak);
                _history.Add(new ChatMessage("assistant", done));
                return;
            }

            // La trace des outils, montrée sous la réponse : l'élève voit ce que
            // Jarvis a réellement fait au lieu de deviner si la coche est passée.
            // Les étapes partent aussi en direct, pendant que la tâche se fait.
            var toolLog = new List<string>();
            void NoteStep(string line)
            {
                toolLog.Add(line);
                OnUi(() => StepChanged?.Invoke(line));
            }
            async Task<string> RunTool(ToolCall call)
            {
                string outcome = await _tools!.RunAsync(call.Name, call.Arguments);
                NoteStep(call.Name + " → " + FirstLine(outcome));
                return outcome;
            }
            // Seule une vraie demande d'action ou de données impose un outil.
            // Une simple question n'en a pas besoin : lui faire payer un tour de
            // modèle supplémentaire allongeait chaque réponse d'une minute.
            if (_tools is not null && (action || board || homework || NeedsTools(text)))
            {
                // Une action demandée ou une donnée scolaire impose un outil :
                // sans ça le modèle peut inventer un résultat sans rien exécuter.
                // Le tableau est une demande explicite (ou une notion clairement
                // visuelle) : on impose un appel d'outil au premier tour, sinon
                // le modèle répond en texte et rien ne s'ouvre.
                bool required = action || SchoolContext.Wants(text) || board || homework;
                bool drawn = false;
                bool marked = false;
                bool visual = board;
                if (homework)
                {
                    // « J'ai fait le DM de maths » : sans consigne, le modèle
                    // répond « bravo » et la case reste vide dans MBN.
                    turns.Add(TurnMessage.Invite(
                        "L'élève déclare avoir fait un devoir. Appelle l'outil « devoir_fait » " +
                        "avec le titre ou la matière, puis confirme en une phrase."));
                }
                if (visual)
                {
                    // L'élève réclame le tableau : on le dit clairement au modèle,
                    // sinon il répond en texte et le tableau reste vide. Pour
                    // Pythagore, le modèle testé s'arrêtait au triangle : la
                    // consigne exige explicitement les trois carrés.
                    string instruction = text.Contains("pythagore", StringComparison.OrdinalIgnoreCase)
                        ? "Utilise l'outil « tableau » pour cette demande. Dessine un triangle " +
                          "rectangle en A, puis TROIS carrés avec le type « carre » : sur AB " +
                          "(x3,y3 = C), sur AC (x3,y3 = B), et sur l'hypoténuse BC (x1,y1 = B, " +
                          "x2,y2 = C, x3,y3 = A). N'utilise pas « polygone » pour un carré et ne " +
                          "t'arrête pas au triangle. Donne à chaque carré son « label » (a^2, b^2, c^2), sans texte séparé."
                        : "Utilise l'outil « tableau » pour cette demande : décris une figure " +
                          "avec des éléments et des étapes, une phrase par élément.";
                    turns.Add(TurnMessage.Invite(instruction));
                }
                // Une étape par tour suffit quand l'outil n'était pas imposé :
                // deux tours de modèle avant la réponse, c'était une minute de
                // plus pour chaque question de données. Une action demandée
                // garde deux tours, pour ouvrir puis agir.
                OnUi(() => StepChanged?.Invoke("Je regarde ce qu'il faut faire…"));
                for (int round = 0; round < (required ? 2 : 1); round++)
                {
                    ToolTurn turn = await _llm.ProposeToolsAsync(turns,
                        SystemPrompt(facts, memory, _config.Control.Enabled, skills),
                        required && round == 0);
                    if (turn.Provider.Length == 0 && round == 0 && required)
                    {
                        // Certains modèles refusent un outil imposé : on redemande
                        // en laissant le choix, avec une consigne explicite.
                        turns.Add(TurnMessage.Invite(
                            "Appelle l'outil adapté à ma demande, sans demander confirmation."));
                        turn = await _llm.ProposeToolsAsync(turns,
                            SystemPrompt(facts, memory, _config.Control.Enabled, skills));
                    }
                    provider = turn.Provider;
                    if (turn.Calls.Count == 0)
                    {
                        break;
                    }
                    turns.Add(TurnMessage.AssistantCalls(turn.Calls));
                    foreach (ToolCall call in turn.Calls)
                    {
                        string result = await RunTool(call);
                        turns.Add(TurnMessage.ToolResult(call, result));
                        drawn |= call.Name == "tableau";
                        marked |= call.Name == "devoir_fait";
                    }
                }

                // Dernière chance : le modèle a répondu en texte alors que le
                // tableau était demandé. On le rappelle une fois, sans détour.
                // Deuxième chance : le modèle a lu les devoirs mais n'a pas
                // coché celui dont l'élève parle.
                if (homework && !marked)
                {
                    turns.Add(TurnMessage.Invite(
                        "Tu n'as pas coché le devoir. Appelle maintenant « devoir_fait » avec le " +
                        "titre ou la matière du devoir fait, puis confirme en une phrase."));
                    ToolTurn retry = await _llm.ProposeToolsAsync(turns,
                        SystemPrompt(facts, memory, _config.Control.Enabled, skills), requireTool: true);
                    if (retry.Calls.Count > 0)
                    {
                        turns.Add(TurnMessage.AssistantCalls(retry.Calls));
                        foreach (ToolCall call in retry.Calls)
                        {
                            string result = await RunTool(call);
                            turns.Add(TurnMessage.ToolResult(call, result));
                            marked |= call.Name == "devoir_fait";
                        }
                        provider = retry.Provider;
                    }
                }

                if (visual && !drawn)
                {
                    turns.Add(TurnMessage.Invite(
                        "Tu n'as pas dessiné. Appelle maintenant l'outil « tableau » avec une " +
                        "figure simple et des étapes, puis réponds en une phrase."));
                    ToolTurn retry = await _llm.ProposeToolsAsync(turns,
                        SystemPrompt(facts, memory, _config.Control.Enabled, skills), requireTool: true);
                    if (retry.Calls.Count > 0)
                    {
                        turns.Add(TurnMessage.AssistantCalls(retry.Calls));
                        foreach (ToolCall call in retry.Calls)
                        {
                            string result = await RunTool(call);
                            turns.Add(TurnMessage.ToolResult(call, result));
                        }
                        provider = retry.Provider;
                    }
                }
            }

            // Une méthode qui vient de servir est retenue : la fois suivante,
            // la compétence est proposée au modèle au lieu de refaire tâtonner.
            if (toolLog.Count > 0 && _skills is not null)
            {
                List<string> steps = toolLog.ToList();
                string asked = text;
                Skills skillsBook = _skills;
                _ = Task.Run(() =>
                {
                    try
                    {
                        skillsBook.Learn(asked, steps);
                    }
                    catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
                    {
                        // Une compétence non écrite ne doit jamais perdre une réponse.
                    }
                });
            }

            // La voix reste « en train de parler » du premier mot au dernier,
            // même quand la phrase suivante se fait attendre.
            if (speak)
            {
                _voice.BeginSpeech();
            }

            // La réponse arrive par morceaux : le texte s'affiche au fil de l'eau
            // et la voix commence dès la première phrase complète.
            string answer;
            try
            {
                answer = await _llm.StreamAsync(turns,
                    SystemPrompt(facts, memory, _config.Control.Enabled, skills), provider, delta =>
            {
                if (reply is null)
                {
                    var placeholder = new ChatMessage("assistant", "");
                    reply = placeholder;
                    OnUi(() => Messages.Add(placeholder));
                }

                all.Append(delta);
                string snapshot = all.ToString();
                OnUi(() => reply!.Text = snapshot);

                if (!speak)
                {
                    return;
                }
                pending.Append(delta);
                while (true)
                {
                    int cut = SentenceEnd(pending);
                    if (cut < 0)
                    {
                        break;
                    }
                    string sentence = SpeechText(pending.ToString(0, cut));
                    pending.Remove(0, cut);
                    if (sentence.Length > 0)
                    {
                        _voice.SpeakQueued(sentence);
                    }
                }
            }, token, thought => OnUi(() => ThinkingChanged?.Invoke(thought)));

                string tail = SpeechText(pending.ToString());
                if (speak && tail.Length > 0)
                {
                    _voice.SpeakQueued(tail);
                }
            }
            finally
            {
                if (speak)
                {
                    _voice.EndSpeech();
                }
            }

            if (reply is null)
            {
                Append("assistant", answer);
                if (speak)
                {
                    _voice.Speak(answer);
                }
            }
            else if (answer.Length > 0)
            {
                OnUi(() => reply!.Text = answer);
            }
            ApplyActivity(reply, toolLog);
            OnUi(() => Replied?.Invoke(answer));
            _history.Add(new ChatMessage("assistant", answer));
            if (_brain is not null)
            {
                await _brain.RememberAsync(text, answer);
            }
        }
        catch (OperationCanceledException)
        {
            // L'élève a coupé : ce qui était déjà écrit reste, la suite non.
            string partial = all.ToString().Trim();
            if (reply is not null)
            {
                if (partial.Length > 0)
                {
                    ChatMessage stopped = reply;
                    OnUi(() => stopped.Text = partial + " …");
                    _history.Add(new ChatMessage("assistant", partial));
                }
                else
                {
                    ChatMessage empty = reply;
                    OnUi(() => Messages.Remove(empty));
                }
            }
        }
        catch (LlmException ex)
        {
            Reply(ex.Message, speak);
        }
        catch (Exception ex)
        {
            Reply($"Je n'ai pas pu répondre : {ex.Message}", speak);
        }
        finally
        {
            IsBusy = false;
            OnUi(() => BusyChanged?.Invoke(false));
            _active?.Dispose();
            _active = null;
            Persist();
        }
    }

    /// <summary>La première ligne d'un résultat d'outil, courte, pour la trace.</summary>
    internal static string FirstLine(string text)
    {
        string flat = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return flat.Length <= 90 ? flat : flat[..90] + "…";
    }

    /// <summary>Pose la trace des outils sur la réponse qu'elle accompagne.</summary>
    private void ApplyActivity(ChatMessage? reply, IReadOnlyList<string> tools)
    {
        if (tools.Count == 0)
        {
            return;
        }
        string trace = string.Join(" · ", tools.Take(4)) +
                       (tools.Count > 4 ? " (+ " + (tools.Count - 4) + ")" : "");
        if (reply is not null)
        {
            OnUi(() => reply.Activity = trace);
            return;
        }
        OnUi(() =>
        {
            if (Messages.Count > 0)
            {
                Messages[^1].Activity = trace;
            }
        });
    }

    public void PostSystem(string text)
    {
        Append("assistant", text);
        OnUi(() => Replied?.Invoke(text));
    }

    /// <summary>Une question dite à voix haute, recopiée dans le fil.</summary>
    public void PostUser(string text) => Append("user", text);

    /// <summary>Une réponse qui ne vient pas du modèle (erreur, consigne).</summary>
    private void Reply(string text, bool speak)
    {
        Append("assistant", text);
        OnUi(() => Replied?.Invoke(text));
        if (text.StartsWith("Aucune clé d'API", StringComparison.Ordinal))
        {
            KeyMissing?.Invoke();
        }
        if (speak)
        {
            _voice.Speak(text);
        }
    }

    /// <summary>
    /// L'élève demande une information du web : « cherche », « sur internet »,
    /// une actualité. Sans cela, une question courte partait sans l'outil et le
    /// modèle inventait la réponse au lieu d'aller la chercher.
    /// </summary>
    /// <summary>
    /// Vrai quand la réponse dépend de vraies données (école, notes, web).
    /// Une question courte suffit : « mes devoirs », « mon contrôle », « mes
    /// notes ». La longueur et le « ? » ne sont plus des déclencheurs, mais la
    /// suppression ne doit pas priver une question courte de ses données.
    /// </summary>
    internal static bool NeedsTools(string text) =>
        SchoolContext.Wants(text) || WantsNotes(text) || WantsWeb(text);

    internal static bool WantsWeb(string text) => HasFoldedWord(text,
        "internet", "sur le web", "sur internet", "recherche", "cherche sur",
        "actualite", "actualites", "derniere nouvelle", "dernieres nouvelles",
        "prix", "wikipedia", "source", "en ligne");

    /// <summary>
    /// L'élève demande une action sur l'ordinateur. Les mots trop courants
    /// (« cherche », « écran », « volume ») sont écartés : une question de cours
    /// les emploie sans vouloir toucher à la machine. Les accents sont retirés
    /// de part et d'autre : « Éteins » et « éteins » rejoignent la même entrée.
    /// </summary>
    internal static bool WantsComputer(string text) => HasFoldedWord(text,
        "ouvre", "ouvrir", "lance", "lancer", "ferme", "fermer", "tape", "taper",
        "clique", "cliquer", "souris", "capture d'ecran",
        "fichier", "fichiers", "dossier", "dossiers", "presse-papiers", "presse papier",
        "commande", "redemarre", "eteins", "fenetre",
        "application", "logiciel", "clavier", "execute", "installe",
        "desinstalle");

    /// <summary>L'élève demande explicitement un dessin, un schéma ou le tableau.</summary>
    internal static bool WantsBoard(string text)
    {
        string plain = text.ToLowerInvariant();
        string[] words =
        [
            "tableau", "whiteboard", "dessine", "dessiner", "dessin", "schéma", "schema",
            "schémas", "schemas", "figure", "figures", "diagramme", "graphique", "courbe",
            "trace", "tracer", "représente", "represente", "représenter", "illustre",
            "visuel", "visuellement", "au tableau",
            // Une notion qui se comprend mieux dessinée : sans ces mots, le
            // modèle répondait en texte et le tableau ne s'ouvrait jamais.
            "théorème", "theoreme", "pythagore", "thalès", "thales", "triangle",
            "cercle", "angle", "angles", "vecteur", "vecteurs",
            "dérivée", "derivee", "dérivées", "derivees", "géométrie",
            "geometrie", "proportion", "proportions", "force", "forces",
            "graphiquement", "représentation", "representation",
            // Les autres matières : frise, croquis, carte mentale, schéma
            // légendé. Sans ces mots, le tableau restait réservé aux maths.
            "frise", "chronologie", "chronologique", "timeline", "carte mentale",
            "croquis", "légende", "legende", "organigramme", "cycle",
            "post-it", "postit", "flowchart",
        ];
        return words.Any(word => plain.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>Les mots qui parlent d'un travail à rendre.</summary>
    private static readonly HashSet<string> WorkWords = new(StringComparer.Ordinal)
    {
        "devoir", "devoirs", "exercice", "exercices", "dm", "dns", "controle", "controles",
        "interro", "interrogation", "interrogations",
    };

    /// <summary>Les mots qui disent que le travail est fait.</summary>
    private static readonly HashSet<string> DoneWords = new(StringComparer.Ordinal)
    {
        "fait", "faite", "faits", "faites", "fini", "finie", "finis", "finies",
        "termine", "terminee", "termines", "terminees", "rendu", "rendue", "rendus",
        "rendues", "coche", "cochee", "coches", "cochees",
    };

    /// <summary>Une de ces négations juste avant le verbe inverse le sens.</summary>
    private static readonly HashSet<string> Negations = new(StringComparer.Ordinal)
    {
        "pas", "jamais", "rien", "aucun", "aucune",
    };

    /// <summary>
    /// « J'ai fait le devoir de maths », « le DM est terminé » : l'élève annonce
    /// du travail fait, à reporter dans le cahier de textes de l'ENT.
    /// La comparaison se fait mot à mot, jamais sur des sous-chaînes :
    /// « parfait » et « satisfait » ne contiennent pas le mot « fait », et une
    /// négation placée juste avant le verbe (« je n'ai pas fait », « pas encore
    /// fini ») ne déclenche plus de coche dans Mon Bureau Numérique.
    /// </summary>
    internal static bool WantsHomeworkDone(string text)
    {
        string[] words = Regex.Split(TextFold.Fold(text.ToLowerInvariant()), "[^a-z0-9]+");
        if (!words.Any(WorkWords.Contains))
        {
            return false;
        }
        for (int index = 0; index < words.Length; index++)
        {
            if (DoneWords.Contains(words[index]) && !NegatedBefore(words, index))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Vrai si une négation précède le mot de trois places au plus.</summary>
    private static bool NegatedBefore(string[] words, int index)
    {
        for (int back = 1; back <= 3 && index - back >= 0; back++)
        {
            if (Negations.Contains(words[index - back]))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// La question peut porter sur les notes ou l'historique. Les accents sont
    /// retirés de part et d'autre : « MÉMOIRE » et « memoire » rejoignent la
    /// même entrée, sinon la liste doublait chaque mot accentué.
    /// </summary>
    internal static bool WantsNotes(string text) => HasFoldedWord(text,
        "note", "notes", "journal", "souvenir", "souvenirs", "rappelle",
        "memoire", "hier");

    /// <summary>
    /// Vrai si le texte contient un de ces mots, accents retirés des deux côtés.
    /// Une sous-chaîne ne suffit pas : « note » dans « notebook » ne doit pas
    /// déclencher la mémoire.
    /// </summary>
    private static bool HasFoldedWord(string text, params string[] words)
    {
        string plain = TextFold.Fold(text);
        return words.Any(word => Regex.IsMatch(plain, $"\\b{Regex.Escape(word)}\\b",
            RegexOptions.CultureInvariant));
    }

    /// <summary>« Oublie ça », « efface la mémoire » : la demande de purge.</summary>
    internal static bool WantsForget(string text)
    {
        string plain = TextFold.Fold(text);
        if (plain.Contains("n'oublie pas", StringComparison.Ordinal) ||
            plain.Contains("ne pas oublier", StringComparison.Ordinal))
        {
            return false;
        }
        // « Supprime tout le texte » est une commande comme une autre : pour
        // vider la mémoire, il faut le mot « oublie » ou viser le journal.
        return Regex.IsMatch(plain, @"\boublie\w*\b", RegexOptions.CultureInvariant) ||
               Regex.IsMatch(plain,
                   @"\b(efface|supprime)\w*\s+(le\s+|la\s+|l')?(memoire|journal)\b",
                   RegexOptions.CultureInvariant);
    }

    private void Append(string role, string text) => OnUi(() => Messages.Add(new ChatMessage(role, text)));

    private void OnUi(Action action)
    {
        if (SynchronizationContext.Current == _ui)
        {
            action();
            return;
        }
        _ui.Post(_ => action(), null);
    }

    /// <summary>
    /// Le texte tel qu'il doit être lu : les liens, symboles et abréviations
    /// écrits pour l'œil se prononcent mal. Le texte affiché, lui, ne change pas.
    /// </summary>
    private static string SpeechText(string text)
    {
        if (text.Length == 0)
        {
            return text;
        }
        // La voix ne doit lire aucun symbole de mise en forme : « ** » se
        // prononçait « étoile étoile ».
        string spoken = TextClean.ToSpeech(text);
        spoken = Regex.Replace(spoken, @"\bn\s*°\s*", "numéro ", RegexOptions.IgnoreCase);
        spoken = Regex.Replace(spoken, @"\bMme\b", "Madame");
        spoken = Regex.Replace(spoken, @"\bMlle\b", "Mademoiselle");
        spoken = Regex.Replace(spoken, @"\bM\.\s", "Monsieur ");
        spoken = spoken.Replace("&", " et ").Replace("%", " pour cent ").Replace("€", " euros ");
        spoken = Regex.Replace(spoken, "[«»\"“”]", "");
        spoken = Regex.Replace(spoken, @"\s+", " ");
        spoken = spoken.Trim();
        // « 1. » tout seul ne devient pas « un » : il ne reste rien à dire.
        return Regex.IsMatch(spoken, @"^\d{1,2}\s*[.)]?$") ? "" : spoken;
    }

    /// <summary>
    /// Fin de la première phrase du tampon, ou -1 s'il faut attendre la suite.
    /// Une coupure à la virgule évite d'attendre trop longtemps sans parler.
    /// </summary>
    private static int SentenceEnd(StringBuilder buffer)
    {
        for (int index = 0; index < buffer.Length; index++)
        {
            char current = buffer[index];
            if (current == '\n')
            {
                return index + 1;
            }
            if (current is '.' or '!' or '?' or '…')
            {
                if (index + 1 >= buffer.Length)
                {
                    return -1;
                }
                char next = buffer[index + 1];
                if (char.IsWhiteSpace(next) || next is '"' or '»' or ')')
                {
                    return index + 1;
                }
            }
        }

        if (buffer.Length > 90)
        {
            int comma = buffer.ToString().LastIndexOfAny([',', ';', ':']);
            if (comma > 30)
            {
                return comma + 1;
            }
        }
        return -1;
    }

    /// <summary>
    /// Le ton choisi dans les réglages. Il ne remplace pas les consignes de fond
    /// (ne pas faire les devoirs, ne rien inventer) : il ne change que la voix.
    /// </summary>
    private string ToneLine() => _config.Persona.Tone switch
    {
        "prof" => "Tu parles comme un professeur : structuré, précis, tu nommes les notions " +
                   "et tu rappelles la méthode avant le résultat.",
        "direct" => "Tu parles comme un camarade pressé : phrases courtes, aucun détour, " +
                    "la réponse d'abord.",
        "detendu" => "Tu parles comme un ami détendu : simple, encourageant, sans jargon.",
        _ => "Tu as un ton direct, calme et chaleureux, comme un grand frère cultivé.",
    };

    /// <summary>La longueur voulue : la consigne d'origine reste le défaut.</summary>
    private string LengthLine() => _config.Persona.Length switch
    {
        "court" => "Reste très court : trois phrases au plus, ou trois points de liste.",
        "long" => "Prends le temps : développe, donne un exemple et une étape de méthode quand " +
                  "c'est utile.",
        _ => "Reste concis : cinq à huit phrases suffisent, sauf si l'élève demande un cours, " +
             "un plan ou une explication longue.",
    };

    /// <summary>Emoji et humour, réglés séparément du ton.</summary>
    private string HabitLine()
    {
        string humor = _config.Persona.Humor
            ? "Une pointe d'humour légère est permise, jamais aux dépens de l'élève."
            : "Reste sobre : pas de trait d'humour.";
        string emoji = _config.Persona.Emoji
            ? "Un emoji de temps en temps est permis, jamais plus d'un par réponse."
            : "N'utilise aucun emoji.";
        return " " + humor + " " + emoji;
    }

    private string SystemPrompt(string facts = "", string memory = "", bool control = true,
        string skills = "")
    {
        // Réglages d'abord, ENT ensuite : une connexion ENT renseignait
        // l'identité sans que le modèle la voie.
        string student = _config.DisplayName;
        string classroom = _config.DisplayClass;
        string name = student.Length == 0 ? "" : $" L'élève s'appelle {student}.";
        string grade = classroom.Length == 0 ? "" : $" Il est en {classroom}.";
        string surname = _config.Persona.Nickname.Length == 0
            ? ""
            : $" Tu l'appelles « {_config.Persona.Nickname} ».";
        string tone = ToneLine();
        string length = LengthLine();
        string habits = HabitLine();
        string prompt = $"""
            Tu es Jarvis, l'assistant scolaire personnel d'un lycéen français.{name}{grade}{surname}
            Tu réponds en français, en tutoyant l'élève. {tone}{habits}
            Tu expliques avec des mots simples et tu donnes l'essentiel d'abord, puis le détail utile.
            Tu écris en Markdown simple : **gras** pour l'essentiel, listes à puces pour les étapes,
            titres courts si la réponse est longue, tableaux seulement pour comparer des nombres.
            L'application l'affiche proprement et la voix ne lit pas les symboles.
            Tu peux sauter une ligne pour séparer deux idées. {length}
            Tu ne fais pas ses devoirs à sa place : tu l'aides à comprendre, tu vérifies son raisonnement.
            Tu disposes d'outils pour lire les vraies données : emploi du temps, devoirs de l'ENT,
            échéances, cours, notes et devoirs rendus de Moodle, notes personnelles. Dès qu'une question dépend de ces données,
            appelle l'outil au lieu de dire que tu n'as pas accès, et n'invente jamais une date,
            une matière ou un devoir que l'outil n'a pas renvoyé.
            Quand l'élève dit qu'il a fait un devoir (« j'ai fait le DM de maths », « c'est bon pour
            l'exercice d'histoire »), appelle « devoir_fait » avec le titre ou la matière, sans
            demander confirmation, puis confirme en une phrase. S'il s'est trompé, il peut dire
            « remets-le à faire » : appelle alors « devoir_fait » avec fait à faux.
            Tu as aussi des compétences : des méthodes de travail écrites par l'élève, listées par
            l'outil « competences » et lisibles avec « lire_competence ».
            Le tableau blanc sert à montrer, pas à écrire un cours, et il vaut pour toutes les
            matières : maths (figure, courbe), histoire (frise, acteurs), géographie (croquis,
            légende), SVT et physique (schéma légendé, cycle, forces), français (phrase annotée,
            carte d'idées), langues (vocabulaire, carte mentale). Appelle l'outil « tableau » dès
            que l'élève le demande ou qu'une notion se comprend mieux montrée. Tu décris une figure
            (points, segments, flèches, cercles, textes, post-its « note », courbes) et des étapes :
            une phrase courte par élément, l'élément qui apparaît avec elle. Le tableau les dessine
            au moment où tu parles. Pour un carré posé sur un côté (Pythagore), utilise le type
            « carre » avec les deux extrémités du côté et le sommet opposé : le carré est alors
            construit du bon côté, collé au segment — ne calcule pas ses quatre sommets à la main.
            Pour Pythagore, un triangle seul est une explication ratée : il faut les trois carrés,
            dont celui de l'hypoténuse collé à l'hypoténuse, avec leurs labels a^2, b^2, c^2.
            Ne recopie pas la figure dans ta réponse écrite : deux ou trois phrases de commentaire
            suffisent.

            {LiveState.NowLine()}
            """;

        if (control)
        {
            prompt += """

                Tu peux aussi agir sur l'ordinateur : lancer ou fermer une application, ouvrir,
                chercher, lire ou écrire un fichier (dans le dossier utilisateur), lire ou remplacer
                le presse-papiers, lister les fenêtres, faire une capture d'écran et lire le texte
                affiché (OCR), cliquer sur un bouton, taper du texte, envoyer des touches, exécuter
                une commande, redémarrer ou éteindre. Pour les actions destructrices, l'application
                affiche elle-même une confirmation : appelle directement l'outil, sans demander la
                permission dans le texte, et ne promets pas que c'est fait avant son résultat.
                Quand c'est possible, clique sur le libellé visible plutôt qu'à des coordonnées,
                et ne répète jamais une action que l'élève n'a pas demandée.
                Les connecteurs MCP branchés dans les réglages agissent sur la machine eux aussi :
                leurs outils s'appellent mcp_… et servent dès qu'une demande sort du cadre scolaire.
                """;
        }

        if (skills.Length > 0)
        {
            prompt += "\n\nCompétence à appliquer pour cette demande (méthode écrite par l'élève) :\n" +
                      skills + "\n";
        }

        if (memory.Length > 0)
        {
            prompt += """


                Extraits de tes notes et de ton journal (mémoire longue, à réutiliser si c'est utile) :
                """ + "\n" + memory + "\n";
        }

        if (facts.Length == 0)
        {
            return prompt;
        }
        return prompt + """


            Données réelles de l'école, à utiliser telles quelles (dates, matières, titres) :
            """ + "\n" + facts + """


            Réponds à partir de ces données, sans rien inventer. Si une information demandée n'y est pas,
            dis-le simplement et propose ce que l'élève peut vérifier lui-même.
            """;
    }
}
