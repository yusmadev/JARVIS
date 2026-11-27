using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

/// <summary>Un serveur MCP déclaré dans %APPDATA%\Jarvis\mcp.json.</summary>
public sealed class McpServerSettings
{
    public string Nom { get; set; } = "";
    public string Commande { get; set; } = "";
    public List<string> Arguments { get; set; } = [];
    public string Repertoire { get; set; } = "";
    public bool Active { get; set; } = true;
}

/// <summary>Le fichier des connecteurs. Il est lisible et modifiable par l'élève.</summary>
public sealed class McpSettings
{
    public List<McpServerSettings> Serveurs { get; set; } = [];

    public static string FilePath => Path.Combine(AppConfig.Folder, "mcp.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static McpSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<McpSettings>(File.ReadAllText(FilePath), Options) ??
                       new McpSettings();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Fichier illisible : aucun connecteur plutôt qu'un plantage.
        }
        return new McpSettings();
    }

    public void Save()
    {
        try
        {
            string? directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Rien de vital : le fichier sera réécrit au prochain changement.
        }
    }

    /// <summary>Crée un exemple commenté par un serveur désactivé, pour montrer le format.</summary>
    public static void EnsureFile()
    {
        if (File.Exists(FilePath))
        {
            return;
        }
        new McpSettings
        {
            Serveurs =
            [
                new McpServerSettings
                {
                    Nom = "exemple",
                    Commande = "npx",
                    Arguments = ["-y", "@modelcontextprotocol/server-filesystem", "C:\\Users\\toi\\Documents"],
                    Active = false,
                },
            ],
        }.Save();
    }
}

/// <summary>
/// Un connecteur MCP en stdio : un petit programme lancé par Jarvis, qui parle
/// JSON-RPC sur son entrée et sa sortie. Ses outils sont ajoutés à ceux du
/// modèle, et un appel est relayé tel quel, arguments compris.
/// </summary>
public sealed class McpHost : IDisposable
{
    public sealed record McpTool(string ToolName, string Server, string Name, string Description,
        string ParametersJson);

    private McpSettings _settings;
    private readonly List<Session> _sessions = [];
    private readonly Dictionary<string, (Session Session, string Remote)> _bindings =
        new(StringComparer.Ordinal);
    private readonly List<McpTool> _tools = [];
    private readonly List<string> _errors = [];
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _started;
    private DateTime _loadedAt;
    private long _loadedSize;

    public McpHost(McpSettings settings) => _settings = settings;

    public IReadOnlyList<McpTool> Tools => _tools;

    public IReadOnlyList<string> Errors => _errors;

    public bool HasServers => _settings.Serveurs.Any(server => server.Active &&
        !string.IsNullOrWhiteSpace(server.Commande));

    /// <summary>Les serveurs sont-ils déjà lancés (une seule copie par hôte) ?</summary>
    public bool Started => _started;

    /// <summary>Nombre de serveurs réellement démarrés (diagnostic).</summary>
    public int Sessions => _sessions.Count;

    /// <summary>
    /// L'état des connecteurs **déjà lancés** : aucune deuxième copie des serveurs.
    /// Si le fichier mcp.json a changé, on recharge les mêmes serveurs ; sinon on
    /// se contente de décrire ce qui tourne.
    /// </summary>
    public async Task<string> TestAsync(CancellationToken token = default)
    {
        if (!_started)
        {
            await StartAsync(token);
            return Describe();
        }
        if (SettingsChanged())
        {
            _settings = McpSettings.Load();
            return await RefreshAsync(token);
        }
        return Describe();
    }

    private bool SettingsChanged()
    {
        try
        {
            var file = new FileInfo(McpSettings.FilePath);
            return file.Exists && (file.LastWriteTimeUtc != _loadedAt || file.Length != _loadedSize);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Démarre les serveurs et relit leurs outils. Sans effet au deuxième appel.</summary>
    public async Task StartAsync(CancellationToken token = default)
    {
        if (_started)
        {
            return;
        }
        await RefreshAsync(token);
    }

    /// <summary>Redémarre tout : utilisé par le bouton « Tester » des réglages.</summary>
    public async Task<string> RefreshAsync(CancellationToken token = default)
    {
        await _gate.WaitAsync(token);
        try
        {
            CloseSessions();
            _tools.Clear();
            _errors.Clear();
            _bindings.Clear();

            foreach (McpServerSettings server in _settings.Serveurs.Where(item =>
                         item.Active && !string.IsNullOrWhiteSpace(item.Commande)))
            {
                try
                {
                    var session = new Session(server);
                    _sessions.Add(session);
                    await session.InitializeAsync(token);
                    JsonArray tools = await session.ToolsAsync(token);
                    foreach (JsonNode? node in tools)
                    {
                        if (node is not JsonObject tool)
                        {
                            continue;
                        }
                        string remote = tool["name"]?.GetValue<string>() ?? "";
                        if (remote.Length == 0)
                        {
                            continue;
                        }
                        string toolName = UniqueName(server.Nom, remote);
                        string description = tool["description"]?.GetValue<string>() ?? "";
                        string parameters = tool["inputSchema"]?.ToJsonString() ??
                                            "{\"type\":\"object\",\"properties\":{}}";
                        _tools.Add(new McpTool(toolName, server.Nom, remote, description, parameters));
                        _bindings[toolName] = (session, remote);
                    }
                }
                catch (Exception ex)
                {
                    _errors.Add(server.Nom + " : " + ex.Message);
                }
            }

            _started = true;
            RememberFile();
            return Describe();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> CallAsync(string toolName, string argumentsJson, CancellationToken token)
    {
        await StartAsync(token);
        if (!_bindings.TryGetValue(toolName, out (Session Session, string Remote) binding))
        {
            return "Connecteur inconnu : " + toolName + ".";
        }

        JsonNode arguments;
        try
        {
            arguments = JsonNode.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson)
                        ?? new JsonObject();
        }
        catch (JsonException)
        {
            arguments = new JsonObject();
        }
        if (arguments is not JsonObject)
        {
            arguments = new JsonObject();
        }

        try
        {
            return await binding.Session.CallAsync(binding.Remote, arguments, token);
        }
        catch (Exception ex)
        {
            return $"Le connecteur « {toolName} » a échoué : {ex.Message}";
        }
    }

    public string Describe()
    {
        if (!HasServers)
        {
            return "Aucun serveur MCP actif (Réglages → Compétences et connecteurs).";
        }
        var text = new StringBuilder();
        int servers = _settings.Serveurs.Count(server =>
            server.Active && !string.IsNullOrWhiteSpace(server.Commande));
        text.Append($"{servers} serveur(s) MCP, {_tools.Count} outil(s)");
        if (_tools.Count > 0)
        {
            text.Append(" : " + string.Join(" · ",
                _tools.GroupBy(tool => tool.Server)
                    .Select(group => $"{group.Key} ({group.Count()})")));
        }
        foreach (string error in _errors)
        {
            text.AppendLine();
            text.Append("Échec — " + error);
        }
        return text.ToString();
    }

    private void RememberFile()
    {
        try
        {
            var file = new FileInfo(McpSettings.FilePath);
            if (file.Exists)
            {
                _loadedAt = file.LastWriteTimeUtc;
                _loadedSize = file.Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sans le fichier, on ne peut pas détecter de changement : tant pis.
        }
    }

    private string UniqueName(string server, string remote)
    {
        string baseName = "mcp_" + Slug(server) + "_" + Slug(remote);
        if (baseName.Length > 60)
        {
            baseName = baseName[..60];
        }
        string candidate = baseName;
        int index = 2;
        while (_bindings.ContainsKey(candidate))
        {
            candidate = baseName + "_" + index++;
        }
        return candidate;
    }

    private static string Slug(string text)
    {
        var builder = new StringBuilder();
        foreach (char letter in text.ToLowerInvariant())
        {
            builder.Append(letter is >= 'a' and <= 'z' or >= '0' and <= '9' ? letter : '_');
        }
        string slug = builder.ToString();
        while (slug.Contains("__", StringComparison.Ordinal))
        {
            slug = slug.Replace("__", "_", StringComparison.Ordinal);
        }
        slug = slug.Trim('_');
        return slug.Length == 0 ? "outil" : slug;
    }

    private void CloseSessions()
    {
        foreach (Session session in _sessions)
        {
            session.Dispose();
        }
        _sessions.Clear();
    }

    public void Dispose()
    {
        CloseSessions();
        _gate.Dispose();
    }

    /// <summary>Une conversation JSON-RPC avec un serveur, sur son entrée/sortie standard.</summary>
    private sealed class Session : IDisposable
    {
        private readonly Process _process;
        private readonly StreamWriter _input;
        private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> _pending = new();
        private readonly CancellationTokenSource _closed = new();
        private readonly SemaphoreSlim _write = new(1, 1);
        private int _nextId;

        public Session(McpServerSettings server)
        {
            var info = new ProcessStartInfo(server.Commande)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (string argument in server.Arguments)
            {
                info.ArgumentList.Add(argument);
            }
            if (!string.IsNullOrWhiteSpace(server.Repertoire) && Directory.Exists(server.Repertoire))
            {
                info.WorkingDirectory = server.Repertoire;
            }

            _process = Process.Start(info) ??
                       throw new InvalidOperationException("le serveur n'a pas démarré");
            _input = _process.StandardInput;
            _input.AutoFlush = true;
            _ = Task.Run(ReadLoopAsync);
            _ = Task.Run(DrainErrorsAsync);
        }

        public async Task InitializeAsync(CancellationToken token)
        {
            string version = typeof(McpHost).Assembly.GetName().Version?.ToString(3) ?? "1.0";
            await RequestAsync("initialize", new JsonObject
            {
                ["protocolVersion"] = "2024-11-05",
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject
                {
                    ["name"] = "Jarvis",
                    ["version"] = version,
                },
            }, 15000, token);
            await NotifyAsync("notifications/initialized");
        }

        public async Task<JsonArray> ToolsAsync(CancellationToken token)
        {
            JsonNode? result = await RequestAsync("tools/list", new JsonObject(), 15000, token);
            return result?["tools"] as JsonArray ?? [];
        }

        public async Task<string> CallAsync(string name, JsonNode arguments, CancellationToken token)
        {
            JsonNode? result = await RequestAsync("tools/call", new JsonObject
            {
                ["name"] = name,
                ["arguments"] = arguments,
            }, 120000, token);

            var parts = new List<string>();
            if (result?["content"] is JsonArray content)
            {
                foreach (JsonNode? item in content)
                {
                    if (item is JsonObject entry &&
                        entry["type"]?.GetValue<string>() == "text" &&
                        entry["text"] is JsonNode text)
                    {
                        parts.Add(text.GetValue<string>());
                    }
                }
            }
            if (parts.Count == 0 && result?["structuredContent"] is JsonNode structured)
            {
                parts.Add(structured.ToJsonString());
            }
            bool error = result?["isError"]?.GetValue<bool>() ?? false;
            string joined = string.Join("\n", parts.Where(part => part.Length > 0));
            if (joined.Length == 0)
            {
                joined = error ? "L'outil a signalé une erreur sans texte." : "L'outil n'a rien renvoyé.";
            }
            return (error ? "Erreur : " : "") + joined;
        }

        private async Task<JsonNode?> RequestAsync(string method, JsonNode? parameters, int timeoutMs,
            CancellationToken token)
        {
            int id = Interlocked.Increment(ref _nextId);
            var pending = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = pending;

            var payload = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["method"] = method,
            };
            if (parameters is not null)
            {
                payload["params"] = parameters;
            }
            try
            {
                await SendAsync(payload);
            }
            catch
            {
                // Rien ne répondra : sans ce retrait, l'appel attendrait le délai complet.
                _pending.TryRemove(id, out _);
                throw;
            }

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token, _closed.Token);
            Task finished = await Task.WhenAny(pending.Task, Task.Delay(timeoutMs, limit.Token));
            limit.Cancel();
            if (finished != pending.Task)
            {
                _pending.TryRemove(id, out _);
                if (token.IsCancellationRequested)
                {
                    throw new OperationCanceledException(token);
                }
                throw new TimeoutException($"{method} n'a pas répondu en {timeoutMs / 1000} s");
            }
            return await pending.Task;
        }

        private async Task NotifyAsync(string method)
        {
            await SendAsync(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["method"] = method,
            });
        }

        /// <summary>
        /// Une seule écriture à la fois : deux requêtes simultanées (une
        /// conversation et le bouton « Tester ») ne doivent pas entrelacer
        /// leurs lignes JSON sur l'entrée du serveur.
        /// </summary>
        private async Task SendAsync(JsonObject payload)
        {
            string line = payload.ToJsonString();
            await _write.WaitAsync(_closed.Token);
            try
            {
                await _input.WriteLineAsync(line);
            }
            finally
            {
                _write.Release();
            }
        }

        private async Task ReadLoopAsync()
        {
            try
            {
                while (!_closed.IsCancellationRequested)
                {
                    string? line = await _process.StandardOutput.ReadLineAsync(_closed.Token);
                    if (line is null)
                    {
                        break;
                    }
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    JsonNode? message;
                    try
                    {
                        message = JsonNode.Parse(line);
                    }
                    catch (JsonException)
                    {
                        // Certains serveurs écrivent des traces sur la sortie : on les ignore.
                        continue;
                    }
                    if (message is not JsonObject envelope)
                    {
                        continue;
                    }

                    if (envelope["method"] is JsonNode method && envelope["id"] is JsonNode requestId)
                    {
                        // Requête du serveur vers nous : Jarvis ne fournit ni ressources ni prompts.
                        await SendAsync(new JsonObject
                        {
                            ["jsonrpc"] = "2.0",
                            ["id"] = requestId.DeepClone(),
                            ["error"] = new JsonObject
                            {
                                ["code"] = -32601,
                                ["message"] = "méthode non prise en charge par Jarvis",
                            },
                        });
                        continue;
                    }

                    if (envelope["id"] is not JsonNode idNode)
                    {
                        continue;
                    }
                    int id;
                    try
                    {
                        id = idNode.GetValue<int>();
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    if (!_pending.TryRemove(id, out TaskCompletionSource<JsonNode?>? waiting))
                    {
                        continue;
                    }
                    if (envelope["error"] is JsonObject error)
                    {
                        waiting.TrySetException(new InvalidOperationException(
                            error["message"]?.GetValue<string>() ?? "erreur du serveur MCP"));
                    }
                    else
                    {
                        waiting.TrySetResult(envelope["result"]);
                    }
                }
            }
            catch (Exception)
            {
                // Processus fermé ou sortie coupée.
            }
            finally
            {
                FailAll("le serveur MCP s'est arrêté");
            }
        }

        private async Task DrainErrorsAsync()
        {
            try
            {
                while (!_closed.IsCancellationRequested)
                {
                    string? line = await _process.StandardError.ReadLineAsync(_closed.Token);
                    if (line is null)
                    {
                        break;
                    }
                }
            }
            catch (Exception)
            {
                // Rien à faire : les traces du serveur ne servent qu'au diagnostic.
            }
        }

        private void FailAll(string reason)
        {
            List<TaskCompletionSource<JsonNode?>> waiting = _pending.Values.ToList();
            _pending.Clear();
            foreach (TaskCompletionSource<JsonNode?> pending in waiting)
            {
                pending.TrySetException(new InvalidOperationException(reason));
            }
        }

        public void Dispose()
        {
            _closed.Cancel();
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception)
            {
                // Déjà terminé.
            }
            try
            {
                _input.Dispose();
            }
            catch (Exception)
            {
                // Flux déjà fermé.
            }
            _process.Dispose();
            _closed.Dispose();
        }
    }
}
