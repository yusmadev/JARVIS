using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Jarvis.Core.Ent;

/// <summary>
/// L'API Skolengo répond en JSON:API : des ressources, des relations par
/// identifiant, et une liste `included`. On reconstruit des dictionnaires
/// imbriqués pour que le reste du code lise simplement `lesson["subject"]`.
/// </summary>
public static partial class JsonApi
{
    public static object? Deserialize(JsonNode? payload)
    {
        if (payload is not JsonObject root)
        {
            return null;
        }

        var included = new Dictionary<(string Type, string Id), JsonObject>();
        if (root["included"] is JsonArray includedArray)
        {
            foreach (JsonNode? node in includedArray)
            {
                if (node is JsonObject item)
                {
                    included[(Text(item["type"]), Text(item["id"]))] = item;
                }
            }
        }

        var memo = new Dictionary<(string Type, string Id), Dictionary<string, object?>>();

        Dictionary<string, object?>? Build(JsonObject? resource)
        {
            if (resource is null)
            {
                return null;
            }
            var key = (Text(resource["type"]), Text(resource["id"]));
            if (memo.TryGetValue(key, out var existing))
            {
                return existing;
            }

            var output = new Dictionary<string, object?>
            {
                ["id"] = Text(resource["id"]),
                ["type"] = Text(resource["type"]),
            };
            memo[key] = output;

            if (resource["attributes"] is JsonObject attributes)
            {
                foreach ((string name, JsonNode? value) in attributes)
                {
                    output[name] = Convert(value);
                }
            }

            if (resource["relationships"] is JsonObject relationships)
            {
                foreach ((string name, JsonNode? relation) in relationships)
                {
                    if (relation is not JsonObject relationObject || relationObject["data"] is not JsonNode data)
                    {
                        output[name] = null;
                        continue;
                    }
                    if (data is JsonArray list)
                    {
                        var items = new List<Dictionary<string, object?>?>();
                        foreach (JsonNode? entry in list)
                        {
                            if (entry is JsonObject entryObject)
                            {
                                var id = (Text(entryObject["type"]), Text(entryObject["id"]));
                                items.Add(Build(included.TryGetValue(id, out var full) ? full : entryObject));
                            }
                        }
                        output[name] = items;
                    }
                    else if (data is JsonObject single)
                    {
                        var id = (Text(single["type"]), Text(single["id"]));
                        output[name] = Build(included.TryGetValue(id, out var full) ? full : single);
                    }
                    else
                    {
                        output[name] = null;
                    }
                }
            }
            return output;
        }

        return root["data"] switch
        {
            JsonArray data => data.OfType<JsonObject>().Select(Build).ToList(),
            JsonObject data => Build(data),
            _ => null,
        };
    }

    private static object? Convert(JsonNode? value) => value switch
    {
        null => null,
        JsonValue scalar => scalar.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.String => scalar.GetValue<string>(),
            System.Text.Json.JsonValueKind.Number => scalar.ToJsonString(),
            System.Text.Json.JsonValueKind.True => true,
            System.Text.Json.JsonValueKind.False => false,
            _ => scalar.ToJsonString(),
        },
        _ => value.ToJsonString(),
    };

    private static string Text(JsonNode? value) =>
        value is JsonValue scalar && scalar.GetValueKind() == System.Text.Json.JsonValueKind.String
            ? scalar.GetValue<string>()
            : value?.ToJsonString() ?? "";

    public static string Str(this Dictionary<string, object?> map, string key) =>
        map.TryGetValue(key, out object? value) ? value switch
        {
            string text => text,
            bool flag => flag.ToString(),
            null => "",
            _ => value.ToString() ?? "",
        } : "";

    public static Dictionary<string, object?> Map(this Dictionary<string, object?> map, string key) =>
        map.TryGetValue(key, out object? value) && value is Dictionary<string, object?> child
            ? child
            : new Dictionary<string, object?>();

    public static List<Dictionary<string, object?>> List(this Dictionary<string, object?> map, string key) =>
        map.TryGetValue(key, out object? value) && value is List<Dictionary<string, object?>?> list
            ? list.OfType<Dictionary<string, object?>>().ToList()
            : [];

    /// <summary>Texte visible d'un fragment HTML.</summary>
    public static string Plain(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return "";
        }
        string text = Regex.Replace(html, "<[^>]+>", " ");
        text = System.Net.WebUtility.HtmlDecode(text);
        return Regex.Replace(text, "\\s+", " ").Trim();
    }
}
