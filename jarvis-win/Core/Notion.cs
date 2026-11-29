using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

/// <summary>Une page ou une base Notion trouvée par la recherche.</summary>
public sealed record NotionPage(string Title, string Url);

/// <summary>
/// Notion par OAuth : l'élève autorise Jarvis depuis son navigateur, puis
/// partage les pages de cours avec l'intégration. Jarvis les retrouve par leur
/// titre, en lecture seule. Un ancien jeton d'intégration reste accepté.
/// </summary>
public sealed class Notion(SecretStore secrets)
{
    public const string TokenSecret = "notion";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    public bool Configured => OAuth.IsConnected(secrets, OAuthApps.Notion.Key) ||
        secrets.Get(TokenSecret).Length > 0;

    /// <summary>Ouvre le navigateur et garde les jetons reçus.</summary>
    public static Task<OAuthTokens> ConnectAsync(SecretStore secrets,
        CancellationToken token = default) =>
        OAuth.SignInAsync(OAuthApps.Notion, secrets, token);

    public async Task<IReadOnlyList<NotionPage>> SearchAsync(string query,
        CancellationToken token = default)
    {
        string key = secrets.Get(TokenSecret);
        if (OAuth.IsConnected(secrets, OAuthApps.Notion.Key))
        {
            key = await OAuth.AccessTokenAsync(OAuthApps.Notion, secrets, token);
        }
        if (key.Length == 0)
        {
            throw new InvalidOperationException(
                "Notion n'est pas connecté (Réglages → École → Se connecter avec Notion).");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.notion.com/v1/search");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Headers.TryAddWithoutValidation("Notion-Version", "2022-06-28");
        request.Content = new StringContent(
            new JsonObject { ["query"] = query ?? "", ["page_size"] = 10 }.ToJsonString(),
            Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string text = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Notion a répondu {(int)response.StatusCode}. Vérifie que l'intégration est partagée avec la page.");
        }
        if (JsonNode.Parse(text) is not JsonObject payload || payload["results"] is not JsonArray results)
        {
            return [];
        }

        var pages = new List<NotionPage>();
        foreach (JsonNode? item in results)
        {
            string title = Title(item);
            if (title.Length == 0)
            {
                continue;
            }
            pages.Add(new NotionPage(title, item?["url"]?.GetValue<string>() ?? ""));
        }
        return pages;
    }

    /// <summary>
    /// Notion range le titre dans une propriété dont le nom dépend de la base
    /// (« Name », « Titre », « Nom ») : on prend la première propriété de type
    /// title plutôt que de deviner son nom.
    /// </summary>
    private static string Title(JsonNode? item)
    {
        if (item?["properties"] is not JsonObject properties)
        {
            return "";
        }
        foreach ((string _, JsonNode? property) in properties)
        {
            if (property?["type"]?.GetValue<string>() != "title" ||
                property["title"] is not JsonArray parts)
            {
                continue;
            }
            var text = new StringBuilder();
            foreach (JsonNode? part in parts)
            {
                text.Append(part?["plain_text"]?.GetValue<string>() ?? "");
            }
            string value = text.ToString().Trim();
            if (value.Length > 0)
            {
                return value;
            }
        }
        return "";
    }
}
