namespace Jarvis.Core;

/// <summary>État d'un fournisseur pour l'affichage des réglages.</summary>
public sealed record LlmStatus(string Provider, string Label, bool Ready, TimeSpan Wait, string LastError);

/// <summary>
/// Disjoncteur des fournisseurs : un service qui vient de refuser (429, 5xx,
/// réseau) est mis en quarantaine un moment, de plus en plus longtemps. Jarvis
/// passe au suivant sans faire attendre l'élève, puis y revient tout seul.
/// </summary>
public static class LlmHealth
{
    private sealed class State
    {
        public int Fails;
        public DateTime Until = DateTime.MinValue;
        public string LastError = "";
    }

    private static readonly Dictionary<string, State> States = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    /// <summary>
    /// Le nom affiché d'un fournisseur. C'est la seule table : la cascade, les
    /// réglages et les erreurs passent tous par ici, sinon un fournisseur ajouté
    /// s'affichait en minuscules (« cerebras ») dans la ligne d'état.
    /// </summary>
    public static string LabelOf(string name) => name switch
    {
        "groq" => "Groq",
        "cerebras" => "Cerebras",
        "mistral" => "Mistral",
        "gemini" => "Gemini",
        "openrouter" => "OpenRouter",
        "unorouter" => "UnoRouter",
        "ollama" => "Modèle local",
        _ => name,
    };

    public static bool Ready(string name)
    {
        lock (Gate)
        {
            return !States.TryGetValue(name, out State? state) || state.Until <= DateTime.UtcNow;
        }
    }

    public static TimeSpan Wait(string name)
    {
        lock (Gate)
        {
            return States.TryGetValue(name, out State? state) && state.Until > DateTime.UtcNow
                ? state.Until - DateTime.UtcNow
                : TimeSpan.Zero;
        }
    }

    public static void Ok(string name)
    {
        lock (Gate)
        {
            if (States.TryGetValue(name, out State? state))
            {
                state.Fails = 0;
                state.Until = DateTime.MinValue;
                state.LastError = "";
            }
        }
    }

    /// <summary>Un échec : 20 s, 40 s, 80 s… plafonné à 15 min, ou le délai demandé.</summary>
    public static void Fail(string name, string message, TimeSpan? retryAfter = null)
    {
        lock (Gate)
        {
            if (!States.TryGetValue(name, out State? state))
            {
                state = new State();
                States[name] = state;
            }
            state.Fails = Math.Min(state.Fails + 1, 8);
            state.LastError = message;
            TimeSpan wait = retryAfter ?? TimeSpan.FromSeconds(
                Math.Min(900, 20 * Math.Pow(2, state.Fails - 1)));
            state.Until = DateTime.UtcNow + wait;
        }
    }

    public static IReadOnlyList<LlmStatus> Snapshot(IEnumerable<string> order)
    {
        var list = new List<LlmStatus>();
        foreach (string name in order)
        {
            TimeSpan wait = Wait(name);
            string error;
            lock (Gate)
            {
                error = States.TryGetValue(name, out State? state) ? state.LastError : "";
            }
            list.Add(new LlmStatus(name, LabelOf(name), wait == TimeSpan.Zero, wait, error));
        }
        return list;
    }
}
