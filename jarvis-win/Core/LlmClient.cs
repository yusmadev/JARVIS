using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

/// <summary>Un message du fil. Le texte grandit pendant que la réponse arrive.</summary>
public sealed class ChatMessage : INotifyPropertyChanged
{
    private string _text;
    private string _searchText = "";
    private string _searchSource = "";

    public ChatMessage(string role, string text)
    {
        Role = role;
        _text = text;
    }

    public string Role { get; }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
            {
                return;
            }
            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }

    /// <summary>
    /// Le texte sans syntaxe Markdown, gardé pour la recherche : elle le relit à
    /// chaque frappe, et le message ne change plus une fois la réponse finie.
    /// </summary>
    public string SearchText
    {
        get
        {
            if (_searchSource != _text)
            {
                _searchText = TextClean.Plain(_text);
                _searchSource = _text;
            }
            return _searchText;
        }
    }

    private string _activity = "";

    /// <summary>
    /// La trace des outils appelés pour cette réponse : « devoir_fait → … ».
    /// Vide quand la réponse n'a demandé aucun outil, et absente des fils
    /// restaurés — c'est une trace de session, pas un contenu de discussion.
    /// </summary>
    public string Activity
    {
        get => _activity;
        set
        {
            if (_activity == value)
            {
                return;
            }
            _activity = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Activity)));
        }
    }

    private ThinkingState? _thinking;

    /// <summary>
    /// Le raisonnement de cette réponse : sa carte, ouverte pendant qu'elle se
    /// prépare puis repliée. Nul pour les questions, les réponses sans
    /// raisonnement et les fils restaurés — comme la trace des outils.
    /// </summary>
    public ThinkingState? Thinking
    {
        get => _thinking;
        set
        {
            if (ReferenceEquals(_thinking, value))
            {
                return;
            }
            _thinking = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thinking)));
        }
    }

    public DateTime SentAt { get; init; } = DateTime.Now;

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class LlmException(string message, TimeSpan? retryAfter = null) : Exception(message)
{
    /// <summary>Délai demandé par le fournisseur avant de réessayer (limite de débit).</summary>
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>Un appel d'outil demandé par le modèle.</summary>
public sealed record ToolCall(string Id, string Name, string Arguments);

/// <summary>Ce que le modèle a demandé pour ce tour : des outils, ou rien.</summary>
public sealed record ToolTurn(string Provider, IReadOnlyList<ToolCall> Calls);

/// <summary>Un tour de conversation tel qu'il part vers l'API, outils compris.</summary>
public sealed record TurnMessage(string Role, string Content, string? ToolCallId = null,
    IReadOnlyList<ToolCall>? Calls = null)
{
    public static TurnMessage Invite(string text) => new("user", text);

    public static TurnMessage ToolResult(ToolCall call, string content) => new("tool", content, call.Id);

    public static TurnMessage AssistantCalls(IReadOnlyList<ToolCall> calls) => new("assistant", "", Calls: calls);
}


/// <summary>Un seul client pour les trois fournisseurs compatibles, avec repli en cascade.</summary>
public sealed class LlmClient(AppConfig config, SecretStore secrets, ToolBox? toolbox = null)
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(90),
    };

    /// <summary>
    /// Le fournisseur qui a répondu en dernier. Nul tant qu'aucune réponse n'est
    /// arrivée : l'indicateur affiche alors le premier fournisseur configuré
    /// plutôt qu'un « hors ligne » qui faisait croire à une panne au démarrage.
    /// </summary>
    private string? _answered;

    public string ProviderLabel => _answered ?? "hors ligne";

    /// <summary>Dernier refus rencontré en demandant un appel d'outil (diagnostic).</summary>
    public string LastToolError { get; private set; } = "";

    /// <summary>Début de la dernière réponse d'outil, pour comprendre un refus (diagnostic).</summary>
    public string LastToolRaw { get; private set; } = "";

    /// <summary>
    /// Une clé, ou un Ollama réellement en écoute. Compter « ollama » dans la
    /// liste ne suffisait pas : Ollama éteint, l'indicateur annonçait quand même
    /// un fournisseur prêt.
    /// </summary>
    public bool HasAnyKey
    {
        get
        {
            Ollama.Kick();
            return config.Llm.Order.Any(secrets.Has) ||
                   (config.Llm.Order.Contains("ollama") && Ollama.Running);
        }
    }

    /// <summary>Le modèle local n'a pas de clé : il suffit qu'il tourne.</summary>
    private string KeyFor(string name) => name == "ollama" ? "local" : secrets.Get(name);

    private static bool Usable(string name, string key) =>
        name == "ollama" || !string.IsNullOrWhiteSpace(key);

    /// <summary>
    /// Les fournisseurs réellement tentables, dans l'ordre, en laissant de côté
    /// ceux qui viennent d'échouer. Si tout le monde est en quarantaine, on
    /// retente celui dont le délai expire le plus tôt plutôt que de bloquer.
    /// </summary>
    /// <summary>Le texte affiché quand aucune clé n'existe : une seule source.</summary>
    private const string NoKeyMessage =
        "Aucune clé d'API configurée. Le plus simple : Réglages → Clés, puis " +
        "« Installer le modèle local » (aucune clé, aucun compte). Sinon, une clé Groq " +
        "gratuite suffit pour le texte et la dictée.";

    /// <summary>
    /// La durée de mise à l'écart d'un fournisseur. Le quota gratuit d'OpenRouter
    /// ne se recharge qu'à minuit Pacifique : le retenter toutes les 15 minutes
    /// ferait échouer chaque message avant de basculer sur un autre fournisseur.
    /// </summary>
    private static TimeSpan? CooldownFor(string name, Exception ex) =>
        name == "openrouter" && LlmErrors.IsFreeDailyLimit(ex.Message)
            ? LlmErrors.UntilPacificMidnight()
            : (ex as LlmException)?.RetryAfter;

    /// <summary>
    /// Ce que l'élève lit quand plus rien ne répond. Un quota gratuit épuisé a
    /// droit à sa propre explication : « tous les fournisseurs ont échoué » suivi
    /// du JSON anglais d'OpenRouter ne dit rien à un lycéen.
    /// </summary>
    private static string Summarize(List<string> failures)
    {
        if (failures.Count == 0)
        {
            return NoKeyMessage;
        }
        if (failures.Any(failure => LlmErrors.IsFreeDailyLimit(failure)))
        {
            return LlmErrors.OpenRouterDailyLimit;
        }
        return "Tous les fournisseurs ont échoué.\n" + string.Join("\n", failures);
    }

    private List<(string Name, string Key)> Candidates(string? prefer = null)
    {
        var all = new List<(string Name, string Key)>();
        foreach (string name in config.Llm.Order)
        {
            string key = KeyFor(name);
            if (Usable(name, key))
            {
                all.Add((name, key));
            }
        }
        if (all.Count == 0)
        {
            return all;
        }
        var ready = all.Where(item => LlmHealth.Ready(item.Name)).ToList();
        if (ready.Count == 0)
        {
            ready.Add(all.OrderBy(item => LlmHealth.Wait(item.Name)).First());
        }
        if (!string.IsNullOrEmpty(prefer))
        {
            (string Name, string Key) preferred = ready.FirstOrDefault(item => item.Name == prefer);
            if (preferred.Name is not null)
            {
                ready.Remove(preferred);
                ready.Insert(0, preferred);
            }
        }
        return ready;
    }

    /// <summary>
    /// Le libellé de l'indicateur : aucune clé, le dernier fournisseur qui a
    /// répondu, ou à défaut le premier fournisseur réellement configuré. Sans
    /// cette dernière étape, un élève qui venait de coller sa clé voyait
    /// « hors ligne » et un point gris jusqu'à son premier message.
    /// </summary>
    public string Describe()
    {
        if (!HasAnyKey)
        {
            return "aucune clé d'API";
        }
        if (_answered is not null)
        {
            return _answered;
        }
        foreach (string name in config.Llm.Order)
        {
            // Une vraie clé d'abord : le modèle local n'est qu'un secours, et
            // sans Ollama lancé le point serait vert pour rien.
            if (name != "ollama" && secrets.Has(name) && LlmHealth.Ready(name))
            {
                return LlmHealth.LabelOf(name) + " · prêt";
            }
        }
        return config.Llm.Order.Contains("ollama") && Ollama.Running
            ? "Modèle local · prêt"
            : "aucune clé d'API";
    }

    public async Task<string> CompleteAsync(IReadOnlyList<ChatMessage> history, string systemPrompt,
        CancellationToken token = default)
    {
        var failures = new List<string>();
        foreach ((string name, string key) in Candidates())
        {
            try
            {
                string text = await CompleteProviderAsync(name, key, history, systemPrompt, token);
                _answered = Label(name);
                LlmHealth.Ok(name);
                return text.Trim();
            }
            // IOException : le flux se coupe en cours de lecture. Même filtre que
            // StreamAsync, sinon le fournisseur suivant n'était pas essayé.
            catch (Exception ex) when (ex is LlmException or HttpRequestException or JsonException
                or TaskCanceledException or IOException)
            {
                if (token.IsCancellationRequested)
                {
                    throw;
                }
                LlmHealth.Fail(name, ex.Message, CooldownFor(name, ex));
                failures.Add($"{name} : {ex.Message}");
            }
        }

        throw new LlmException(Summarize(failures));
    }

    /// <summary>
    /// Le même tour, mais lu au fil de l'eau : les premières phrases partent à la
    /// voix pendant que la suite se génère. Un fournisseur qui casse en route
    /// laisse sa réponse partielle plutôt que de tout recommencer.
    /// </summary>
    public async Task<string> StreamAsync(IReadOnlyList<TurnMessage> turns, string systemPrompt,
        string? preferProvider, Action<string> onDelta, CancellationToken token = default,
        Action<string>? onReasoning = null)
    {
        var failures = new List<string>();
        foreach ((string name, string key) in Candidates(preferProvider))
        {
            var received = new StringBuilder();
            void Push(string delta)
            {
                received.Append(delta);
                onDelta(delta);
            }

            try
            {
                await StreamProviderAsync(name, key, turns, systemPrompt, Push, onReasoning, token);
                _answered = Label(name);
                LlmHealth.Ok(name);
                return received.ToString().Trim();
            }
            catch (Exception ex) when (ex is LlmException or HttpRequestException or JsonException
                or TaskCanceledException or IOException)
            {
                if (token.IsCancellationRequested)
                {
                    throw;
                }
                if (received.Length > 0)
                {
                    // La réponse a déjà commencé : on la garde, elle est utile.
                    _answered = Label(name);
                    LlmHealth.Ok(name);
                    return received.ToString().Trim();
                }
                LlmHealth.Fail(name, ex.Message, CooldownFor(name, ex));

                // Limite de débit : le fournisseur indique combien de temps attendre.
                // Rien n'a encore été affiché, une seule reprise suffit. Un quota
                // journalier épuisé n'est pas une limite de débit : le réessayer
                // tout de suite ne peut pas réussir.
                if (ex is LlmException { RetryAfter: { } wait } &&
                    wait <= TimeSpan.FromSeconds(10) &&
                    !LlmErrors.IsFreeDailyLimit(ex.Message))
                {
                    await Task.Delay(wait + TimeSpan.FromMilliseconds(250), token);
                    try
                    {
                        await StreamProviderAsync(name, key, turns, systemPrompt, Push, onReasoning, token);
                        _answered = Label(name);
                        LlmHealth.Ok(name);
                        return received.ToString().Trim();
                    }
                    catch (Exception second) when (second is LlmException or HttpRequestException
                        or JsonException or TaskCanceledException or IOException)
                    {
                        if (token.IsCancellationRequested)
                        {
                            throw;
                        }
                        if (received.Length > 0)
                        {
                            _answered = Label(name);
                            LlmHealth.Ok(name);
                            return received.ToString().Trim();
                        }
                        LlmHealth.Fail(name, second.Message, CooldownFor(name, second));
                        failures.Add($"{name} : {second.Message}");
                        continue;
                    }
                }
                failures.Add($"{name} : {ex.Message}");
            }
        }

        throw new LlmException(Summarize(failures));
    }

    /// <summary>Envoie le tour au fournisseur, avec le modèle vérifié si celui enregistré a disparu.</summary>
    private async Task StreamProviderAsync(string name, string key, IReadOnlyList<TurnMessage> turns,
        string systemPrompt, Action<string> onDelta, Action<string>? onReasoning, CancellationToken token)
    {
        string model = ModelFor(name);
        try
        {
            await StreamOnceAsync(name, key, model, turns, systemPrompt, onDelta, onReasoning, token);
        }
        catch (LlmException ex) when (IsModelUnavailable(ex.Message) && DefaultModel(name) != model)
        {
            await StreamOnceAsync(name, key, DefaultModel(name), turns, systemPrompt, onDelta, onReasoning, token);
        }
    }

    private Task StreamOnceAsync(string name, string key, string model, IReadOnlyList<TurnMessage> turns,
        string systemPrompt, Action<string> onDelta, Action<string>? onReasoning,
        CancellationToken token) =>
        name switch
        {
            "groq" => OpenAiStreamAsync("https://api.groq.com/openai/v1/chat/completions", key, model,
                turns, systemPrompt, onDelta, onReasoning, token),
            "cerebras" => OpenAiStreamAsync("https://api.cerebras.ai/v1/chat/completions", key, model,
                turns, systemPrompt, onDelta, onReasoning, token),
            "mistral" => OpenAiStreamAsync("https://api.mistral.ai/v1/chat/completions", key, model,
                turns, systemPrompt, onDelta, onReasoning, token),
            "gemini" => OpenAiStreamAsync(
                "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", key, model,
                turns, systemPrompt, onDelta, onReasoning, token),
            "openrouter" => OpenAiStreamAsync("https://openrouter.ai/api/v1/chat/completions", key, model,
                turns, systemPrompt, onDelta, onReasoning, token),
            "unorouter" => OpenAiStreamAsync("https://api.unorouter.com/v1/chat/completions", key, model,
                turns, systemPrompt, onDelta, onReasoning, token),
            "ollama" => OpenAiStreamAsync("http://127.0.0.1:11434/v1/chat/completions", key, model,
                turns, systemPrompt, onDelta, onReasoning, token),
            _ => throw new LlmException($"Fournisseur inconnu : {name}."),
        };

    private async Task<string> CompleteProviderAsync(string name, string key,
        IReadOnlyList<ChatMessage> history, string systemPrompt, CancellationToken token)
    {
        string model = ModelFor(name);
        try
        {
            return await CompleteOnceAsync(name, key, model, history, systemPrompt, token);
        }
        catch (LlmException ex) when (IsModelUnavailable(ex.Message) && DefaultModel(name) != model)
        {
            return await CompleteOnceAsync(name, key, DefaultModel(name), history, systemPrompt, token);
        }
    }

    private Task<string> CompleteOnceAsync(string name, string key, string model,
        IReadOnlyList<ChatMessage> history, string systemPrompt, CancellationToken token) =>
        name switch
        {
            "groq" => OpenAiStyleAsync("https://api.groq.com/openai/v1/chat/completions", key, model,
                history, systemPrompt, token),
            "cerebras" => OpenAiStyleAsync("https://api.cerebras.ai/v1/chat/completions", key, model,
                history, systemPrompt, token),
            "mistral" => OpenAiStyleAsync("https://api.mistral.ai/v1/chat/completions", key, model,
                history, systemPrompt, token),
            "gemini" => OpenAiStyleAsync(
                "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", key, model,
                history, systemPrompt, token),
            "openrouter" => OpenAiStyleAsync("https://openrouter.ai/api/v1/chat/completions", key, model,
                history, systemPrompt, token),
            "unorouter" => OpenAiStyleAsync("https://api.unorouter.com/v1/chat/completions", key, model,
                history, systemPrompt, token),
            "ollama" => OpenAiStyleAsync("http://127.0.0.1:11434/v1/chat/completions", key, model,
                history, systemPrompt, token),
            _ => throw new LlmException($"Fournisseur inconnu : {name}."),
        };

    private async Task OpenAiStreamAsync(string url, string key, string model,
        IReadOnlyList<TurnMessage> turns, string systemPrompt, Action<string> onDelta,
        Action<string>? onReasoning, CancellationToken token)
    {
        var messages = new List<object>
        {
            new { role = "system", content = systemPrompt },
        };
        messages.AddRange(turns.Select(TurnJson));
        var payload = new
        {
            model,
            messages,
            temperature = config.Llm.Temperature,
            max_tokens = 900,
            stream = true,
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await Http.SendAsync(request,
            HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync(token);
            throw new LlmException($"HTTP {(int)response.StatusCode} {Shorten(body)}", RetryDelay(body, response));
        }

        await using Stream stream = await response.Content.ReadAsStreamAsync(token);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        bool any = false;
        string finish = "";
        int reasoningChars = 0;
        while (true)
        {
            string? line = await reader.ReadLineAsync(token);
            if (line is null)
            {
                break;
            }
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }
            string data = line[5..].Trim();
            if (data == "[DONE]")
            {
                break;
            }
            if (data.Length == 0)
            {
                continue;
            }
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(data);
            }
            catch (JsonException)
            {
                continue;
            }
            using (document)
            {
                // Groq et OpenRouter répondent parfois 200 puis glissent l'erreur
                // dans le flux (limite de débit, modèle saturé). Sans cela, Jarvis
                // annonçait « réponse vide » au lieu de la vraie cause.
                if (document.RootElement.TryGetProperty("error", out JsonElement error))
                {
                    throw new LlmException(StreamMessage(error), RetryDelay(error.ToString(), null));
                }
                if (!document.RootElement.TryGetProperty("choices", out JsonElement choices) ||
                    choices.GetArrayLength() == 0)
                {
                    continue;
                }
                if (choices[0].TryGetProperty("finish_reason", out JsonElement finishElement) &&
                    finishElement.ValueKind == JsonValueKind.String)
                {
                    finish = finishElement.GetString() ?? "";
                }
                if (!choices[0].TryGetProperty("delta", out JsonElement delta))
                {
                    continue;
                }
                // La réflexion du modèle (gpt-oss, nemotron) arrive à part du
                // texte : on la transmet pendant qu'elle s'écrit, comme le font
                // les interfaces grand public. Certains fournisseurs l'appellent
                // « reasoning », d'autres « reasoning_content ».
                string? thought = null;
                if (delta.TryGetProperty("reasoning", out JsonElement reasoning))
                {
                    thought = ReasoningText(reasoning);
                }
                if (thought is null &&
                    delta.TryGetProperty("reasoning_content", out JsonElement reasoningContent))
                {
                    thought = ReasoningText(reasoningContent);
                }
                if (!string.IsNullOrEmpty(thought))
                {
                    reasoningChars += thought.Length;
                    onReasoning?.Invoke(thought);
                }
                if (!delta.TryGetProperty("content", out JsonElement content) ||
                    content.ValueKind != JsonValueKind.String)
                {
                    continue;
                }
                string piece = content.GetString() ?? "";
                if (piece.Length > 0)
                {
                    any = true;
                    onDelta(piece);
                }
            }
        }

        if (!any)
        {
            throw new LlmException(finish == "length"
                ? "réponse vide : le budget de sortie a été épuisé avant le moindre mot"
                : reasoningChars > 0
                    ? "réponse vide : le modèle n'a produit que du raisonnement"
                    : "réponse vide : le fournisseur n'a rien renvoyé");
        }
    }

    /// <summary>Le texte d'un morceau de raisonnement, si le fournisseur en donne un.</summary>
    private static string? ReasoningText(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Object when element.TryGetProperty("content", out JsonElement content) &&
                                   content.ValueKind == JsonValueKind.String
            => content.GetString(),
        _ => null,
    };

    /// <summary>Demande au modèle s'il veut appeler un outil.</summary>
    public async Task<ToolTurn> ProposeToolsAsync(IReadOnlyList<TurnMessage> turns, string systemPrompt,
        bool requireTool = false, CancellationToken token = default)
    {
        foreach ((string name, string key) in Candidates())
        {
            string? url = name switch
            {
                "groq" => "https://api.groq.com/openai/v1/chat/completions",
                "cerebras" => "https://api.cerebras.ai/v1/chat/completions",
                "mistral" => "https://api.mistral.ai/v1/chat/completions",
                "gemini" => "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
                "openrouter" => "https://openrouter.ai/api/v1/chat/completions",
                "unorouter" => "https://api.unorouter.com/v1/chat/completions",
                "ollama" => "http://127.0.0.1:11434/v1/chat/completions",
                _ => null,
            };
            if (url is null)
            {
                continue;
            }

            try
            {
                IReadOnlyList<ToolCall> calls = await ToolRoundProviderAsync(name, url, key,
                    turns, systemPrompt, requireTool, token);
                _answered = Label(name);
                LlmHealth.Ok(name);
                return new ToolTurn(name, calls);
            }
            catch (Exception ex) when (ex is LlmException or HttpRequestException or JsonException
                or TaskCanceledException or IOException)
            {
                if (token.IsCancellationRequested)
                {
                    throw;
                }
                LastToolError = LlmHealth.LabelOf(name) + " : " + ex.Message;
                LlmHealth.Fail(name, ex.Message, (ex as LlmException)?.RetryAfter);
            }
        }
        return new ToolTurn("", []);
    }

    private async Task<IReadOnlyList<ToolCall>> ToolRoundProviderAsync(string name, string url, string key,
        IReadOnlyList<TurnMessage> turns, string systemPrompt, bool requireTool, CancellationToken token)
    {
        string model = ModelFor(name);
        try
        {
            return await OpenAiToolRoundAsync(url, key, model, turns, systemPrompt, requireTool, token);
        }
        catch (LlmException ex) when (IsModelUnavailable(ex.Message) && DefaultModel(name) != model)
        {
            return await OpenAiToolRoundAsync(url, key, DefaultModel(name), turns, systemPrompt, requireTool, token);
        }
    }

    private async Task<IReadOnlyList<ToolCall>> OpenAiToolRoundAsync(string url, string key, string model,
        IReadOnlyList<TurnMessage> turns, string systemPrompt, bool requireTool, CancellationToken token)
    {
        var messages = new List<object>
        {
            new { role = "system", content = systemPrompt },
        };
        messages.AddRange(turns.Select(TurnJson));
        using JsonDocument toolsDocument = JsonDocument.Parse(
            toolbox?.ToolsSchema(config.Control.Enabled) ?? ToolBox.SchemaFor(config.Control.Enabled));
        var payload = new
        {
            model,
            messages,
            temperature = config.Llm.Temperature,
            // Les modèles à raisonnement (gpt-oss, nemotron) comptent leur
            // réflexion dans ce budget : à 400, ils étaient coupés
            // (« finish_reason: length ») avant d'écrire l'appel d'outil.
            max_tokens = 2400,
            tools = toolsDocument.RootElement.Clone(),
            tool_choice = requireTool ? "required" : "auto",
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string body = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new LlmException($"HTTP {(int)response.StatusCode} {Shorten(body)}");
        }

        LastToolRaw = body.Length > 700 ? body[..700] + "…" : body;
        using JsonDocument document = JsonDocument.Parse(body);
        JsonElement choices = document.RootElement.GetProperty("choices");
        if (choices.GetArrayLength() == 0 ||
            !choices[0].TryGetProperty("message", out JsonElement message) ||
            !message.TryGetProperty("tool_calls", out JsonElement calls) ||
            calls.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<ToolCall>();
        foreach (JsonElement call in calls.EnumerateArray())
        {
            if (!call.TryGetProperty("function", out JsonElement function) ||
                !function.TryGetProperty("name", out JsonElement nameElement))
            {
                continue;
            }
            string id = call.TryGetProperty("id", out JsonElement idElement) && idElement.ValueKind == JsonValueKind.String
                ? idElement.GetString() ?? ""
                : Guid.NewGuid().ToString("N");
            string arguments = function.TryGetProperty("arguments", out JsonElement args) &&
                               args.ValueKind == JsonValueKind.String
                ? args.GetString() ?? "{}"
                : "{}";
            list.Add(new ToolCall(id, nameElement.GetString() ?? "", arguments));
        }
        return list;
    }

    /// <summary>Un tour au format OpenAI : texte, appel d'outil, ou résultat d'outil.</summary>
    private static object TurnJson(TurnMessage turn)
    {
        if (turn.Role == "assistant" && turn.Calls is { Count: > 0 })
        {
            return new
            {
                role = "assistant",
                content = (string?)null,
                tool_calls = turn.Calls.Select(call => new
                {
                    id = call.Id,
                    type = "function",
                    function = new { name = call.Name, arguments = call.Arguments },
                }).ToArray(),
            };
        }
        if (turn.Role == "tool")
        {
            return new { role = "tool", tool_call_id = turn.ToolCallId, content = turn.Content };
        }
        return new { role = turn.Role, content = turn.Content };
    }

    private static string Label(string provider) => LlmHealth.LabelOf(provider);

    public string ModelFor(string provider) =>
        config.Llm.Models.TryGetValue(provider, out string? model) && !string.IsNullOrWhiteSpace(model)
            ? model
            : DefaultModel(provider);

    /// <summary>Le modèle vérifié de chaque fournisseur, outils compris.</summary>
    public static string DefaultModel(string provider) => provider switch
    {
        "groq" => "openai/gpt-oss-120b",
        // OpenRouter ouvre un quota gratuit par compte, obtenu en un clic ;
        // Groq et Mistral servent de secours quand ce quota est épuisé. Les
        // branches Cerebras et Gemini restent pour une configuration payante
        // écrite à la main, hors cascade par défaut.
        "cerebras" => "gpt-oss-120b",
        "mistral" => "mistral-small-latest",
        "gemini" => "gemini-2.5-flash",
        "unorouter" => "gpt-oss-120b:free",
        "ollama" => "qwen2.5:0.5b",
        _ => "nvidia/nemotron-3.5-lightning:free",
    };

    /// <summary>Le fournisseur dit que ce modèle n'existe plus ou n'est plus gratuit.</summary>
    public static bool IsModelUnavailable(string message) =>
        message.Contains("available for free", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("model_not_found", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("does not exist or you do not have access", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("no endpoints found", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("is not a valid model", StringComparison.OrdinalIgnoreCase);

    private static readonly Regex RetryHint = new(@"try again in\s+([\d.]+)\s*(ms|s)\b",
        RegexOptions.IgnoreCase);

    /// <summary>Le délai demandé par le fournisseur avant de réessayer.</summary>
    private static TimeSpan? RetryDelay(string? body, HttpResponseMessage? response)
    {
        if (response?.Headers.RetryAfter?.Delta is { } delta)
        {
            return delta;
        }
        if (body is null)
        {
            return null;
        }
        Match match = RetryHint.Match(body);
        if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out double value))
        {
            return null;
        }
        return match.Groups[2].Value.Equals("ms", StringComparison.OrdinalIgnoreCase)
            ? TimeSpan.FromMilliseconds(value)
            : TimeSpan.FromSeconds(value);
    }

    /// <summary>Le texte d'un événement d'erreur reçu dans un flux.</summary>
    private static string StreamMessage(JsonElement error)
    {
        if (error.ValueKind == JsonValueKind.String)
        {
            return error.GetString() ?? "erreur du fournisseur";
        }
        if (error.ValueKind == JsonValueKind.Object &&
            error.TryGetProperty("message", out JsonElement message) &&
            message.ValueKind == JsonValueKind.String)
        {
            return message.GetString() ?? "erreur du fournisseur";
        }
        return Shorten(error.ToString());
    }

    private async Task<string> OpenAiStyleAsync(string url, string key, string model,
        IReadOnlyList<ChatMessage> history, string systemPrompt, CancellationToken token)
    {
        var messages = new List<object>
        {
            new { role = "system", content = systemPrompt },
        };
        messages.AddRange(history.Select(m => (object)new { role = m.Role, content = m.Text }));
        var payload = new
        {
            model,
            messages,
            temperature = config.Llm.Temperature,
            max_tokens = 900,
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string body = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new LlmException($"HTTP {(int)response.StatusCode} {Shorten(body)}");
        }

        using JsonDocument doc = JsonDocument.Parse(body);
        JsonElement choices = doc.RootElement.GetProperty("choices");
        if (choices.GetArrayLength() == 0)
        {
            throw new LlmException("réponse vide");
        }
        return choices[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    private static string Shorten(string body) => body.Length <= 220 ? body : body[..220] + "…";
}
