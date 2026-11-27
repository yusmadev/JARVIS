using System.Net.Http;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

public sealed class MoodleException(string message) : Exception(message);

/// <summary>Un cours Moodle où l'élève est inscrit.</summary>
public sealed record MoodleCourse(string Name, string ShortName);

/// <summary>Une échéance Moodle (devoir, quiz, atelier…) telle que le calendrier la donne.</summary>
public sealed record MoodleTask(string Name, string Course, DateTimeOffset? Due, string Kind, string Url)
{
    public string Label => Due is null ? Name : $"{Due.Value:ddd dd/MM} — {Name}";
}

/// <summary>
/// Lecture d'un Moodle d'établissement par son web service officiel. Le jeton
/// est stocké chiffré, jamais dans la configuration ni dans un journal.
/// </summary>
public sealed class MoodleClient(AppConfig config, SecretStore secrets)
{
    public const string TokenSecret = "moodle";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public bool Configured => BaseUrl().Length > 0 && Token().Length > 0;

    /// <summary>
    /// L'adresse du site, même si l'élève colle la page où il se trouvait
    /// (« /my », « /course/view.php… ») : on garde le domaine et le dossier
    /// d'installation, pas la page.
    /// </summary>
    public string BaseUrl()
    {
        string url = config.Moodle.Url.Trim();
        if (url.Length == 0)
        {
            return "";
        }
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url;
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return "";
        }

        string path = uri.AbsolutePath;
        foreach (string marker in new[]
        {
            "/my", "/course", "/login", "/mod/", "/user/", "/calendar",
            "/webservice", "/lib/", "/theme/", "/index.php", "/local/",
        })
        {
            int index = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index >= 0)
            {
                path = path[..index];
                break;
            }
        }
        return (uri.GetLeftPart(UriPartial.Authority) + path.TrimEnd('/')).TrimEnd('/');
    }

    private string Token() => secrets.Get(TokenSecret);

    /// <summary>Nom du site Moodle : sert de test de connexion dans les réglages.</summary>
    public async Task<string> SiteNameAsync(CancellationToken token = default)
    {
        JsonNode payload = await CallAsync("core_webservice_get_site_info", [], token);
        return payload["sitename"]?.GetValue<string>() ?? "Moodle";
    }

    /// <summary>
    /// Les échéances des prochains jours, plus celles en retard récentes. Le
    /// calendrier ne suffit pas toujours (devoirs sans événement) : on complète
    /// avec les devoirs du cours.
    /// </summary>
    public async Task<IReadOnlyList<MoodleTask>> UpcomingAsync(int days, CancellationToken token = default)
    {
        var tasks = new List<MoodleTask>();
        try
        {
            tasks.AddRange(await ActionEventsAsync(days, token));
        }
        catch (MoodleException)
        {
            // Le calendrier peut être vide ou désactivé : les devoirs prennent le relais.
        }
        if (tasks.Count == 0)
        {
            tasks.AddRange(await AssignmentsAsync(token));
        }
        tasks.Sort((left, right) => Nullable.Compare(left.Due, right.Due));
        return tasks;
    }

    /// <summary>Les cours où l'élève est inscrit : la matière de chaque échéance.</summary>
    public async Task<IReadOnlyList<MoodleCourse>> CoursesAsync(CancellationToken token = default)
    {
        var list = new List<MoodleCourse>();
        JsonNode info = await CallAsync("core_webservice_get_site_info", [], token);
        if (!long.TryParse(info["userid"]?.ToString(), out long userId))
        {
            return list;
        }
        JsonNode courses = await CallAsync("core_enrol_get_users_courses",
            [("userid", userId.ToString())], token);
        if (courses is not JsonArray enrolled)
        {
            return list;
        }
        foreach (JsonNode? course in enrolled)
        {
            string name = course?["fullname"]?.GetValue<string>()
                ?? course?["shortname"]?.GetValue<string>() ?? "";
            if (name.Length > 0)
            {
                list.Add(new MoodleCourse(name, course?["shortname"]?.GetValue<string>() ?? ""));
            }
        }
        return list;
    }

    private async Task<List<MoodleTask>> ActionEventsAsync(int days, CancellationToken token)
    {
        long from = DateTimeOffset.UtcNow.AddDays(-14).ToUnixTimeSeconds();
        long to = DateTimeOffset.UtcNow.AddDays(Math.Max(1, days)).ToUnixTimeSeconds();
        JsonNode payload = await CallAsync("core_calendar_get_action_events_by_timesort",
        [
            ("timesortfrom", from.ToString()),
            ("timesortto", to.ToString()),
            ("limitnum", "50"),
        ], token);

        var tasks = new List<MoodleTask>();
        if (payload["events"] is not JsonArray events)
        {
            return tasks;
        }

        foreach (JsonNode? item in events)
        {
            string name = item?["name"]?.GetValue<string>() ?? "";
            if (name.Length == 0)
            {
                continue;
            }
            long stamp = item?["timestart"] is JsonNode start && long.TryParse(start.ToString(), out long parsed)
                ? parsed
                : 0;
            string course = item?["course"]?["shortname"]?.GetValue<string>()
                ?? item?["course"]?["fullname"]?.GetValue<string>() ?? "";
            string module = item?["modulename"]?.GetValue<string>() ?? "";
            string action = item?["action"]?["name"]?.GetValue<string>() ?? "";
            string url = item?["url"]?.GetValue<string>() ?? "";
            tasks.Add(new MoodleTask(
                name,
                course,
                stamp > 0 ? DateTimeOffset.FromUnixTimeSeconds(stamp).ToLocalTime() : null,
                action.Length > 0 ? action : module,
                url));
        }
        return tasks;
    }

    /// <summary>Les devoirs Moodle eux-mêmes, quand le calendrier n'annonce rien.</summary>
    private async Task<List<MoodleTask>> AssignmentsAsync(CancellationToken token)
    {
        var tasks = new List<MoodleTask>();
        JsonNode info = await CallAsync("core_webservice_get_site_info", [], token);
        if (!long.TryParse(info["userid"]?.ToString(), out long userId))
        {
            return tasks;
        }

        JsonNode courses = await CallAsync("core_enrol_get_users_courses",
            [("userid", userId.ToString())], token);
        if (courses is not JsonArray enrolled)
        {
            return tasks;
        }

        var arguments = new List<(string Key, string Value)>();
        int index = 0;
        foreach (JsonNode? course in enrolled)
        {
            string id = course?["id"]?.ToString() ?? "";
            if (id.Length > 0 && index < 40)
            {
                arguments.Add(($"courseids[{index}]", id));
                index++;
            }
        }
        if (arguments.Count == 0)
        {
            return tasks;
        }

        JsonNode payload = await CallAsync("mod_assign_get_assignments", arguments.ToArray(), token);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long until = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
        if (payload["courses"] is not JsonArray withAssignments)
        {
            return tasks;
        }

        foreach (JsonNode? course in withAssignments)
        {
            string courseName = course?["shortname"]?.GetValue<string>()
                ?? course?["fullname"]?.GetValue<string>() ?? "";
            if (course?["assignments"] is not JsonArray assignments)
            {
                continue;
            }
            foreach (JsonNode? item in assignments)
            {
                string name = item?["name"]?.GetValue<string>() ?? "";
                if (name.Length == 0 ||
                    !long.TryParse(item?["duedate"]?.ToString(), out long due) || due <= 0)
                {
                    continue;
                }
                if (due < now - 14L * 86400 || due > until)
                {
                    continue;
                }
                tasks.Add(new MoodleTask(
                    name,
                    courseName,
                    DateTimeOffset.FromUnixTimeSeconds(due).ToLocalTime(),
                    "devoir",
                    ""));
            }
        }
        return tasks;
    }

    private async Task<JsonNode> CallAsync(string function, (string Key, string Value)[] args,
        CancellationToken token)
    {
        string baseUrl = BaseUrl();
        if (baseUrl.Length == 0)
        {
            throw new MoodleException("Adresse Moodle vide (Réglages → Moodle).");
        }
        string key = Token();
        if (key.Length == 0)
        {
            throw new MoodleException("Jeton Moodle vide (Réglages → Moodle).");
        }

        var query = new List<string>
        {
            "wstoken=" + Uri.EscapeDataString(key),
            "wsfunction=" + Uri.EscapeDataString(function),
            "moodlewsrestformat=json",
        };
        query.AddRange(args.Select(arg =>
            $"{Uri.EscapeDataString(arg.Key)}={Uri.EscapeDataString(arg.Value)}"));
        string url = baseUrl + "/webservice/rest/server.php?" + string.Join("&", query);

        string body = await Http.GetStringAsync(url, token);
        JsonNode? payload;
        try
        {
            payload = JsonNode.Parse(body);
        }
        catch (System.Text.Json.JsonException)
        {
            throw new MoodleException("réponse Moodle illisible (adresse incorrecte ?).");
        }
        if (payload is null)
        {
            throw new MoodleException("réponse Moodle vide.");
        }
        if (payload is JsonObject error && error["exception"] is not null)
        {
            string message = error["message"]?.GetValue<string>()
                ?? error["exception"]?.GetValue<string>() ?? "erreur inconnue";
            string code = error["errorcode"]?.GetValue<string>() ?? "";
            throw new MoodleException(code.Length > 0 ? $"{message} ({code})" : message);
        }
        return payload;
    }
}
