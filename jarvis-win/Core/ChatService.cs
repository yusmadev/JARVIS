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

    public event Action<bool>? BusyChanged;

    public event Action<bool>? SpeakingChanged;

    /// <summary>Prévenu quand la réponse dit qu'aucune clé n'est configurée.</summary>
    public event Action? KeyMissing;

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
            bool explain = WantsExplanation(text);
            bool homework = _config.Ent.StudentId.Length > 0 && WantsHomeworkDone(text);
            if (_tools is not null && (action || board || explain || homework || SchoolContext.Wants(text) ||
                 WantsNotes(text) || WantsWeb(text) || text.Contains('?') || text.Length > 30))
            {
                // Une action demandée ou une donnée scolaire impose un outil :
                // sans ça le modèle peut inventer un résultat sans rien exécuter.
                // Le tableau est une demande explicite (ou une notion clairement
                // visuelle) : on impose un appel d'outil au premier tour, sinon
                // le modèle répond en texte et rien ne s'ouvre.
                bool required = action || SchoolContext.Wants(text) || board || homework;
                bool drawn = false;
                bool marked = false;
                bool visual = board || explain;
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
                for (int round = 0; round < 3; round++)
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
                        string result = await _tools.RunAsync(call.Name, call.Arguments);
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
                            string result = await _tools.RunAsync(call.Name, call.Arguments);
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
                            string result = await _tools.RunAsync(call.Name, call.Arguments);
                            turns.Add(TurnMessage.ToolResult(call, result));
                        }
                        provider = retry.Provider;
                    }
                }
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
            }, token);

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

    public void PostSystem(string text) => Append("assistant", text);

    /// <summary>Une question dite à voix haute, recopiée dans le fil.</summary>
    public void PostUser(string text) => Append("user", text);

    /// <summary>Une réponse qui ne vient pas du modèle (erreur, consigne).</summary>
    private void Reply(string text, bool speak)
    {
        Append("assistant", text);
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
    private static bool WantsWeb(string text)
    {
        string plain = text.ToLowerInvariant();
        string[] words =
        [
            "internet", "sur le web", "sur internet", "recherche", "cherche sur",
            "actualité", "actualite", "dernière nouvelle", "derniere nouvelle",
            "prix", "wikipédia", "wikipedia", "source", "en ligne",
        ];
        return words.Any(word => plain.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>L'élève demande une action sur l'ordinateur.</summary>
    private static bool WantsComputer(string text)
    {
        string plain = text.ToLowerInvariant();
        string[] words =
        [
            "ouvre", "ouvrir", "lance", "lancer", "ferme", "fermer", "tape", "taper",
            "clique", "cliquer", "souris", "écran", "ecran", "capture", "fichier", "dossier",
            "cherche", "presse-papiers", "presse papier", "commande", "redémarre", "redemarre",
            "éteins", "eteins", "fenêtre", "fenetre", "application", "logiciel", "clavier",
            "volume", "exécute", "execute", "installe", "désinstalle", "desinstalle",
        ];
        return words.Any(word => plain.Contains(word, StringComparison.Ordinal));
    }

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
            "cercle", "angle", "angles", "vecteur", "vecteurs", "fonction",
            "fonctions", "dérivée", "derivee", "dérivées", "derivees", "géométrie",
            "geometrie", "proportion", "proportions", "force", "forces",
            "graphiquement", "représentation", "representation",
            // Les autres matières : frise, croquis, carte mentale, schéma
            // légendé. Sans ces mots, le tableau restait réservé aux maths.
            "frise", "chronologie", "chronologique", "timeline", "carte mentale",
            "croquis", "légende", "legende", "organigramme", "arbre", "cycle",
            "post-it", "postit", "flowchart",
        ];
        return words.Any(word => plain.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>
    /// « J'ai fait le devoir de maths », « le DM est terminé » : l'élève annonce
    /// du travail fait, à reporter dans le cahier de textes de l'ENT.
    /// </summary>
    internal static bool WantsHomeworkDone(string text)
    {
        string plain = text.ToLowerInvariant();
        bool aboutWork = plain.Contains("devoir", StringComparison.Ordinal) ||
                         plain.Contains("exercice", StringComparison.Ordinal) ||
                         plain.Contains(" dm ", StringComparison.Ordinal) ||
                         plain.StartsWith("dm ", StringComparison.Ordinal) ||
                         plain.Contains(" dns ", StringComparison.Ordinal) ||
                         plain.Contains("controle", StringComparison.Ordinal) ||
                         plain.Contains("contrôle", StringComparison.Ordinal);
        bool done = plain.Contains("fait", StringComparison.Ordinal) ||
                    plain.Contains("fini", StringComparison.Ordinal) ||
                    plain.Contains("finie", StringComparison.Ordinal) ||
                    plain.Contains("terminé", StringComparison.Ordinal) ||
                    plain.Contains("termine", StringComparison.Ordinal) ||
                    plain.Contains("rendu", StringComparison.Ordinal) ||
                    plain.Contains("coché", StringComparison.Ordinal) ||
                    plain.Contains("coche", StringComparison.Ordinal);
        return aboutWork && done;
    }

    /// <summary>Une notion qui se comprend mieux montrée que racontée.</summary>
    internal static bool WantsExplanation(string text)
    {
        string plain = text.ToLowerInvariant();
        string[] words =
        [
            "explique", "expliquer", "explication", "démontre", "demontre", "démonstration",
            "demonstration", "comment", "pourquoi", "théorème", "theoreme", "démontrer",
            "geometrie", "géométrie", "fonction", "fonctions", "derivee", "dérivée",
            "vecteur", "vecteurs", "force", "forces", "proportion", "proportions", "thalès",
            "thales", "pythagore", "triangle", "cercle", "angle", "angles", "graphiquement",
            "étapes", "etapes",
        ];
        return words.Any(word => plain.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>La question peut porter sur les notes ou l'historique.</summary>
    private static bool WantsNotes(string text)
    {
        string plain = text.ToLowerInvariant();
        return plain.Contains("note", StringComparison.Ordinal) ||
               plain.Contains("journal", StringComparison.Ordinal) ||
               plain.Contains("souvenir", StringComparison.Ordinal) ||
               plain.Contains("rappelle", StringComparison.Ordinal) ||
               plain.Contains("mémoire", StringComparison.Ordinal) ||
               plain.Contains("memoire", StringComparison.Ordinal) ||
               plain.Contains("hier", StringComparison.Ordinal);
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

            Nous sommes le {DateTime.Now:d MMMM yyyy}.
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
