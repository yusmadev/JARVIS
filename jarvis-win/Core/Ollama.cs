using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>
/// Le modèle local : le seul fournisseur sans clé, sans compte et sans quota.
/// Jarvis vérifie qu'Ollama tourne vraiment avant de l'annoncer « prêt » —
/// l'ancien libellé affichait « Modèle local · prêt » même Ollama éteint.
/// </summary>
public static class Ollama
{
    public const string Root = "http://127.0.0.1:11434";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    private static volatile bool _running;
    private static int _probed;

    /// <summary>Vrai si la dernière vérification a trouvé Ollama en écoute.</summary>
    public static bool Running => _running;

    /// <summary>Vérifie une fois, sans bloquer l'appelant.</summary>
    public static void Kick()
    {
        if (Interlocked.Exchange(ref _probed, 1) == 0)
        {
            _ = ProbeAsync();
        }
    }

    /// <summary>Ollama répond-il sur le port local ? Deux secondes, pas plus.</summary>
    public static async Task<bool> ProbeAsync(CancellationToken token = default)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(2));
            using HttpResponseMessage response = await Http.GetAsync(Root + "/api/tags", limit.Token);
            _running = response.IsSuccessStatusCode;
        }
        catch (Exception)
        {
            // Éteint, en cours de démarrage, ou port occupé par autre chose.
            _running = false;
        }
        return _running;
    }

    /// <summary>Le modèle demandé est-il déjà téléchargé ?</summary>
    public static async Task<bool> HasModelAsync(string model, CancellationToken token = default)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(3));
            string body = await Http.GetStringAsync(Root + "/api/tags", limit.Token);
            using JsonDocument document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("models", out JsonElement models) ||
                models.ValueKind != JsonValueKind.Array)
            {
                return false;
            }
            foreach (JsonElement entry in models.EnumerateArray())
            {
                if (entry.TryGetProperty("name", out JsonElement name) &&
                    NamesMatch(name.GetString(), model))
                {
                    return true;
                }
            }
        }
        catch (Exception)
        {
            // Pas de réponse : rien n'est installé de vérifiable.
        }
        return false;
    }

    /// <summary>« qwen2.5 » et « qwen2.5:latest » désignent le même modèle.</summary>
    public static bool NamesMatch(string? tag, string wanted)
    {
        if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(wanted))
        {
            return false;
        }
        return Trim(tag) == Trim(wanted);
    }

    /// <summary>
    /// Demande à Ollama de télécharger le modèle. L'API rend un flux JSON par
    /// ligne avec l'avancement : on le relaie tel quel à l'écran.
    /// </summary>
    public static async Task PullAsync(string model, IProgress<string>? progress,
        CancellationToken token = default)
    {
        string payload = JsonSerializer.Serialize(new { model, stream = true });
        using var request = new HttpRequestMessage(HttpMethod.Post, Root + "/api/pull")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        using HttpResponseMessage response =
            await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        await using Stream stream = await response.Content.ReadAsStreamAsync(token);
        using var reader = new StreamReader(stream);
        while (await reader.ReadLineAsync(token) is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }
            try
            {
                using JsonDocument step = JsonDocument.Parse(line);
                if (!step.RootElement.TryGetProperty("status", out JsonElement status))
                {
                    continue;
                }
                string text = status.GetString() ?? "";
                if (step.RootElement.TryGetProperty("total", out JsonElement total) &&
                    step.RootElement.TryGetProperty("completed", out JsonElement done) &&
                    total.GetInt64() > 0)
                {
                    progress?.Report($"{text} {done.GetInt64() * 100 / total.GetInt64()} %");
                }
                else if (text.Length > 0)
                {
                    progress?.Report(text);
                }
            }
            catch (JsonException)
            {
                // Ligne d'erreur non JSON : le flux continue.
            }
        }
        _running = true;
    }

    private static string Trim(string name)
    {
        string clean = name.Trim().ToLowerInvariant();
        return clean.EndsWith(":latest", StringComparison.Ordinal) ? clean[..^7] : clean;
    }
}
