using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

/// <summary>Une tâche Todoist, telle que l'API la renvoie.</summary>
public sealed record TodoistTask(string Id, string Content, string Due, string Project);

/// <summary>
/// Todoist par jeton personnel : l'élève crée le jeton dans ses réglages
/// Todoist, Jarvis le garde chiffré et ne fait que lire et ajouter des tâches.
/// </summary>
public sealed class Todoist(SecretStore secrets)
{
    public const string TokenSecret = "todoist";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    public bool Configured => secrets.Get(TokenSecret).Length > 0;

    public async Task<IReadOnlyList<TodoistTask>> TasksAsync(CancellationToken token = default)
    {
        JsonNode payload = await CallAsync(HttpMethod.Get, "/tasks", null, token);
        var tasks = new List<TodoistTask>();
        if (payload is not JsonArray list)
        {
            return tasks;
        }
        foreach (JsonNode? item in list)
        {
            string id = item?["id"]?.ToString() ?? "";
            string content = item?["content"]?.GetValue<string>() ?? "";
            if (id.Length == 0 || content.Length == 0)
            {
                continue;
            }
            string due = item?["due"]?["string"]?.GetValue<string>()
                ?? item?["due"]?["date"]?.GetValue<string>() ?? "";
            string project = item?["project_id"]?.ToString() ?? "";
            tasks.Add(new TodoistTask(id, content, due, project));
        }
        return tasks;
    }

    public async Task<string> AddAsync(string content, string due, CancellationToken token = default)
    {
        var body = new JsonObject { ["content"] = content };
        if (due.Trim().Length > 0)
        {
            body["due_string"] = due.Trim();
        }
        JsonNode payload = await CallAsync(HttpMethod.Post, "/tasks", body, token);
        return payload["content"]?.GetValue<string>() ?? content;
    }

    private async Task<JsonNode> CallAsync(HttpMethod method, string path, JsonNode? body,
        CancellationToken token)
    {
        string key = secrets.Get(TokenSecret);
        if (key.Length == 0)
        {
            throw new InvalidOperationException("Aucun jeton Todoist (Réglages → École).");
        }
        using var request = new HttpRequestMessage(method, "https://api.todoist.com/rest/v2" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8,
                "application/json");
        }
        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string text = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Todoist a répondu {(int)response.StatusCode}. Vérifie le jeton dans les réglages.");
        }
        return JsonNode.Parse(text) ?? new JsonObject();
    }
}
