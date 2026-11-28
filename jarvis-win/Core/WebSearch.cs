using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

/// <summary>
/// La recherche sur le web. Brave d'abord : une clé gratuite (2 000 requêtes
/// par mois), des résultats datés et une adresse par extrait. Wikipédia prend
/// le relais sans aucune clé, pour qu'une question d'actualité ou de cours
/// trouve toujours une réponse sourcée.
/// </summary>
public sealed class WebSearch(SecretStore secrets)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static readonly Regex Tags = new("<[^>]+>", RegexOptions.Compiled);

    /// <summary>Le fournisseur effectivement utilisé pour la dernière recherche.</summary>
    public string LastSource { get; private set; } = "";

    public async Task<string> SearchAsync(string query, int count, CancellationToken token = default)
    {
        query = (query ?? "").Trim();
        if (query.Length == 0)
        {
            return "Précise les mots à chercher sur le web.";
        }
        count = Math.Clamp(count <= 0 ? 5 : count, 1, 8);

        string key = secrets.Get("brave");
        var problems = new List<string>();
        if (!string.IsNullOrWhiteSpace(key))
        {
            try
            {
                string result = await BraveAsync(query, count, key.Trim(), token);
                LastSource = "Brave";
                return result;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException
                                           or TaskCanceledException)
            {
                if (token.IsCancellationRequested)
                {
                    throw;
                }
                problems.Add("Brave : " + ex.Message);
            }
        }

        try
        {
            string result = await WikipediaAsync(query, token);
            LastSource = "Wikipédia";
            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException
                                       or TaskCanceledException)
        {
            if (token.IsCancellationRequested)
            {
                throw;
            }
            problems.Add("Wikipédia : " + ex.Message);
        }

        LastSource = "";
        return "Recherche web impossible." +
               (problems.Count == 0 ? " Aucune clé Brave n'est enregistrée (Réglages → Clés d'API)." :
                   "\n" + string.Join("\n", problems));
    }

    /// <summary>Brave Search API : résultats web, titre, adresse et résumé.</summary>
    private static async Task<string> BraveAsync(string query, int count, string key, CancellationToken token)
    {
        string url = "https://api.search.brave.com/res/v1/web/search?q=" + Uri.EscapeDataString(query) +
                     "&count=" + count + "&search_lang=fr&country=FR&safesearch=moderate";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Accept", "application/json");
        request.Headers.Add("X-Subscription-Token", key);
        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string body = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"HTTP {(int)response.StatusCode} {Short(body)}");
        }

        using JsonDocument document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("web", out JsonElement web) ||
            !web.TryGetProperty("results", out JsonElement results) ||
            results.ValueKind != JsonValueKind.Array ||
            results.GetArrayLength() == 0)
        {
            return "Le web n'a rien donné pour « " + query + " ».";
        }

        var text = new StringBuilder();
        text.AppendLine($"Résultats Brave pour « {query} » :");
        int index = 1;
        foreach (JsonElement item in results.EnumerateArray())
        {
            string title = Clean(Item(item, "title"));
            string link = Item(item, "url");
            string summary = Clean(Item(item, "description"));
            if (title.Length == 0 && link.Length == 0)
            {
                continue;
            }
            text.AppendLine($"{index}. {title}");
            if (link.Length > 0)
            {
                text.AppendLine("   " + link);
            }
            if (summary.Length > 0)
            {
                text.AppendLine("   " + summary);
            }
            index++;
        }
        text.AppendLine("(extraits du web : cite l'adresse quand tu t'en sers)");
        return text.ToString();
    }

    /// <summary>Wikipédia en français : le secours qui ne demande aucune clé.</summary>
    private static async Task<string> WikipediaAsync(string query, CancellationToken token)
    {
        string url = "https://fr.wikipedia.org/w/api.php?action=query&format=json&utf8=1" +
                     "&generator=search&gsrlimit=3&gsrsearch=" + Uri.EscapeDataString(query) +
                     "&prop=extracts&exintro=1&explaintext=1&exsentences=4";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("User-Agent", "Jarvis/2.23 (assistant scolaire)");
        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string body = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"HTTP {(int)response.StatusCode} {Short(body)}");
        }

        using JsonDocument document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("query", out JsonElement queryNode) ||
            !queryNode.TryGetProperty("pages", out JsonElement pages) ||
            pages.ValueKind != JsonValueKind.Object)
        {
            return "Aucune page trouvée pour « " + query + " ».";
        }

        var text = new StringBuilder();
        text.AppendLine($"Résultats Wikipédia pour « {query} » :");
        foreach (JsonProperty page in pages.EnumerateObject())
        {
            string title = Item(page.Value, "title");
            string extract = Clean(Item(page.Value, "extract"));
            if (title.Length == 0)
            {
                continue;
            }
            text.AppendLine("- " + title);
            if (extract.Length > 0)
            {
                text.AppendLine("  " + (extract.Length > 500 ? extract[..497] + "…" : extract));
            }
            text.AppendLine("  https://fr.wikipedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_')));
        }
        text.AppendLine("(extraits de Wikipédia : cite la page quand tu t'en sers)");
        return text.ToString();
    }

    private static string Item(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    /// <summary>Les résumés Brave contiennent du HTML : on ne garde que le texte.</summary>
    private static string Clean(string text) =>
        Tags.Replace(text, "")
            .Replace("&amp;", "&")
            .Replace("&quot;", "\"")
            .Replace("&#x27;", "'")
            .Replace("&#39;", "'")
            .Replace("&lt;", "<")
            .Replace("&gt;", ">")
            .Replace("&nbsp;", " ")
            .Replace('\n', ' ')
            .Trim();

    private static string Short(string body)
    {
        body = body.Replace('\n', ' ').Replace('\r', ' ').Trim();
        return body.Length <= 160 ? body : body[..157] + "…";
    }
}
