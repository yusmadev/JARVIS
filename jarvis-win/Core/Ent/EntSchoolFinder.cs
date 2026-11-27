using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Core.Ent;

/// <summary>Un établissement tel que l'annuaire Skolengo le décrit.</summary>
public sealed record EntSchool(
    string Id,
    string Name,
    string City,
    string EmsCode,
    string WellKnown)
{
    public string Label => string.IsNullOrWhiteSpace(City) ? Name : $"{Name} — {City}";
}

/// <summary>
/// Retrouve l'ENT d'un établissement : chaque région a son SSO (Mon Bureau
/// Numérique, Éclat-BFC, etc.), et c'est son adresse OIDC qui décide de la
/// page de connexion. L'annuaire est public, sans compte.
/// </summary>
public sealed class EntSchoolFinder
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>
    /// Les mots de type d'établissement : l'annuaire ne sait pas chercher
    /// « Lycée-Collège Jean-Monnet », il ne trouve rien dès qu'un trait d'union
    /// ou un type s'ajoute au nom. On réessaie donc sans eux.
    /// </summary>
    private static readonly HashSet<string> TypeWords = new(StringComparer.Ordinal)
    {
        "lycee", "college", "ecole", "general", "generale", "technologique",
        "professionnel", "professionnelle", "prive", "privee", "public", "publique",
        "polyvalent", "polyvalente", "agricole", "hotelier", "metiers", "enseignement",
        "de", "du", "des", "la", "le", "les", "l", "d", "et",
    };

    public async Task<IReadOnlyList<EntSchool>> SearchAsync(string text,
        CancellationToken token = default)
    {
        if (text.Trim().Length < 3)
        {
            return [];
        }

        var found = new List<EntSchool>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string query in Queries(text))
        {
            foreach (EntSchool school in await QueryAsync(query, token))
            {
                if (seen.Add(school.Id))
                {
                    found.Add(school);
                }
            }
            if (found.Count > 0)
            {
                break;
            }
        }
        return found;
    }

    /// <summary>La recherche telle que saisie, puis simplifiée jusqu'à trouver.</summary>
    private static IEnumerable<string> Queries(string text)
    {
        string raw = text.Trim();
        yield return raw;

        string spaced = string.Join(' ', raw
            .Replace('-', ' ').Replace('\'', ' ').Replace('’', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (spaced != raw)
        {
            yield return spaced;
        }

        string[] words = spaced.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !TypeWords.Contains(Normalize(word)))
            .ToArray();
        string name = string.Join(' ', words);
        if (words.Length >= 2 && name != spaced && name != raw)
        {
            yield return name;
        }
    }

    private static string Normalize(string word)
    {
        string lowered = word.ToLowerInvariant();
        return lowered
            .Replace('é', 'e').Replace('è', 'e').Replace('ê', 'e')
            .Replace('à', 'a').Replace('â', 'a')
            .Replace('î', 'i').Replace('ï', 'i')
            .Replace('ô', 'o').Replace('û', 'u').Replace('ù', 'u')
            .Replace('ç', 'c');
    }

    private async Task<IReadOnlyList<EntSchool>> QueryAsync(string text, CancellationToken token)
    {
        string url = EntAuth.ApiBase + "/schools?page%5Blimit%5D=20&filter%5Btext%5D="
            + Uri.EscapeDataString(text);
        string body = await Http.GetStringAsync(url, token);
        JsonNode? payload = JsonNode.Parse(body);

        var schools = new List<EntSchool>();
        if (payload?["data"] is not JsonArray rows)
        {
            return schools;
        }

        foreach (JsonNode? row in rows)
        {
            JsonNode? attributes = row?["attributes"];
            string wellKnown = attributes?["emsOIDCWellKnownUrl"]?.GetValue<string>() ?? "";
            string id = row?["id"]?.GetValue<string>() ?? "";
            string name = attributes?["name"]?.GetValue<string>() ?? "";
            if (id.Length == 0 || name.Length == 0 || wellKnown.Length == 0)
            {
                continue;
            }

            schools.Add(new EntSchool(
                id,
                name,
                attributes?["city"]?.GetValue<string>() ?? "",
                attributes?["emsCode"]?.GetValue<string>() ?? "",
                wellKnown));
        }
        return schools;
    }
}
