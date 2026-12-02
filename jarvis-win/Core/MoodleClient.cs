using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

public sealed class MoodleException(string message) : Exception(message);

/// <summary>Un cours Moodle où l'élève est inscrit.</summary>
public sealed record MoodleCourse(long Id, string Name, string ShortName);

/// <summary>Une note Moodle, telle que le carnet de notes la donne.</summary>
public sealed record MoodleGrade(string Course, string Item, string Grade, double? Percent);

/// <summary>Un élément d'un cours Moodle : une section et ce qu'elle contient.</summary>
public sealed record MoodleContent(string Section, string Name, string Kind, string Url);

/// <summary>Un devoir Moodle et son état de rendu.</summary>
public sealed record MoodleSubmission(string Course, string Name, DateTimeOffset? Due, string State);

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

    /// <summary>Le schéma d'URL par lequel Moodle rend le jeton après le SSO.</summary>
    public const string SsoScheme = "jarvismoodle";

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

    /// <summary>
    /// L'adresse à ouvrir pour la connexion du lycée (ÉduConnect, CAS, SSO) :
    /// c'est le chemin officiel de l'application mobile Moodle. Le site demande
    /// lui-même la connexion, puis rend un jeton à Jarvis. Le « passeport » est
    /// un identifiant de tentative, sans secret.
    /// </summary>
    public string SsoLaunchUrl()
    {
        string baseUrl = BaseUrl();
        if (baseUrl.Length == 0)
        {
            throw new MoodleException("Adresse du Moodle manquante.");
        }
        string passport = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        return baseUrl + "/admin/tool/mobile/launch.php?service=moodle_mobile_app" +
               "&passport=" + passport + "&urlscheme=" + SsoScheme;
    }

    /// <summary>Cette adresse est-elle le retour de la connexion Moodle ?</summary>
    public static bool IsSsoCallback(string url) =>
        url.StartsWith(SsoScheme + "://", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Le jeton que Moodle glisse dans l'adresse de retour : « jarvismoodle://
    /// token= » suivi de, en base64, « signature:::jeton:::jeton privé ».
    /// </summary>
    public static string ParseSsoToken(string callbackUrl)
    {
        if (!IsSsoCallback(callbackUrl))
        {
            throw new MoodleException("Adresse de retour Moodle inattendue : recommence la connexion.");
        }
        string rest = callbackUrl[(SsoScheme.Length + 3)..];
        int mark = rest.IndexOf("token=", StringComparison.OrdinalIgnoreCase);
        if (mark < 0)
        {
            throw new MoodleException("Le retour de Moodle ne contient pas de jeton : recommence la connexion.");
        }
        string payload = rest[(mark + 6)..];
        int end = payload.IndexOf('&');
        if (end >= 0)
        {
            payload = payload[..end];
        }
        // Le navigateur peut avoir encodé le base64 (« = », « + », « / ») :
        // on le décode quatre à quatre, sans jamais lire « + » comme un espace.
        payload = Uri.UnescapeDataString(payload.Trim());
        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(Pad(payload)));
        }
        catch (FormatException)
        {
            throw new MoodleException("Le retour de Moodle est illisible : recommence la connexion.");
        }
        string[] parts = decoded.Split(":::");
        string key = (parts.Length >= 2 ? parts[1] : parts[0]).Trim();
        if (key.Length < 8)
        {
            throw new MoodleException("Moodle n'a pas renvoyé de jeton utilisable : recommence la connexion.");
        }
        return key;
    }

    private static string Pad(string base64)
    {
        string text = base64.Replace('-', '+').Replace('_', '/');
        int remainder = text.Length % 4;
        return remainder == 0 ? text : text + new string('=', 4 - remainder);
    }

    /// <summary>
    /// Garde le jeton reçu par la fenêtre de connexion, après vérification qu'il
    /// est accepté par le site : un jeton refusé ne doit pas laisser l'élève
    /// devant un « connecté » qui ne lit rien. Renvoie le nom du site.
    /// </summary>
    public async Task<string> CompleteSsoAsync(string callbackUrl, CancellationToken token = default)
    {
        string key = ParseSsoToken(callbackUrl);
        secrets.Set(TokenSecret, key);
        try
        {
            return await SiteNameAsync(token);
        }
        catch
        {
            secrets.Set(TokenSecret, "");
            throw;
        }
    }

    /// <summary>
    /// Les refus de Moodle arrivent dans la langue du site, mais le code, lui,
    /// ne change pas : on regarde le code d'abord.
    /// </summary>
    internal static string ExplainLogin(string error, string code, int status)
    {
        string lower = error.ToLowerInvariant();
        string lowerCode = code.ToLowerInvariant();
        if (lowerCode.Contains("invalidlogin") || lower.Contains("invalid login"))
        {
            return "Identifiant ou mot de passe refusé. Si ton lycée passe par ÉduConnect " +
                   "(Mon Bureau Numérique, CAS…), utilise « Se connecter avec ÉduConnect » : " +
                   "un compte SSO n'a pas de mot de passe Moodle.";
        }
        if (lowerCode.Contains("servicenotavailable") || lowerCode.Contains("enablews") ||
            lowerCode.Contains("webservice") || lower.Contains("web service") ||
            lower.Contains("not enabled"))
        {
            return "Ce Moodle n'ouvre pas le service « application mobile » : demande-le à ton établissement.";
        }
        if (lowerCode.Contains("usernotfound") || lower.Contains("user not found"))
        {
            return "Ce compte n'existe pas sur ce Moodle : vérifie l'adresse du site.";
        }
        if (error.Length > 0)
        {
            return error;
        }
        return status >= 400
            ? "Moodle a répondu " + status + ": vérifie l'adresse du site."
            : "Moodle n'a pas renvoyé de jeton : vérifie l'adresse du site.";
    }

    /// <summary>
    /// Échange les identifiants habituels contre un jeton de service mobile :
    /// l'élève tape le mot de passe de son établissement comme sur le site, au
    /// lieu d'aller fabriquer une clé dans les préférences Moodle. Le mot de
    /// passe n'est jamais enregistré, seul le jeton l'est.
    /// </summary>
    public async Task<string> LoginAsync(string username, string password,
        CancellationToken token = default)
    {
        string baseUrl = BaseUrl();
        if (baseUrl.Length == 0)
        {
            throw new MoodleException("Adresse du Moodle manquante.");
        }
        if (username.Trim().Length == 0 || password.Length == 0)
        {
            throw new MoodleException("Renseigne ton identifiant et ton mot de passe Moodle.");
        }
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = username.Trim(),
            ["password"] = password,
            ["service"] = "moodle_mobile_app",
        });
        using HttpResponseMessage response =
            await Http.PostAsync(baseUrl + "/login/token.php", content, token);
        string text = await response.Content.ReadAsStringAsync(token);
        string key = "";
        string error = "";
        string code = "";
        try
        {
            JsonNode? payload = JsonNode.Parse(text);
            key = payload?["token"]?.GetValue<string>() ?? "";
            error = payload?["error"]?.GetValue<string>() ?? "";
            code = payload?["errorcode"]?.GetValue<string>() ?? "";
        }
        catch (System.Text.Json.JsonException)
        {
            // Page HTML (portail captif, adresse erronée) : le message ci-dessous suffit.
        }
        if (key.Length == 0)
        {
            throw new MoodleException(ExplainLogin(error, code, (int)response.StatusCode));
        }
        secrets.Set(TokenSecret, key);
        return key;
    }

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
                long.TryParse(course?["id"]?.ToString(), out long id);
                list.Add(new MoodleCourse(id, name, course?["shortname"]?.GetValue<string>() ?? ""));
            }
        }
        return list;
    }

    /// <summary>
    /// Les notes du carnet Moodle, matière par matière. Une note illisible
    /// (barème sans pourcentage) reste une note, simplement sans pourcentage.
    /// </summary>
    public async Task<IReadOnlyList<MoodleGrade>> GradesAsync(CancellationToken token = default)
    {
        var grades = new List<MoodleGrade>();
        JsonNode info = await CallAsync("core_webservice_get_site_info", [], token);
        if (!long.TryParse(info["userid"]?.ToString(), out long userId))
        {
            return grades;
        }

        JsonNode courses = await CallAsync("core_enrol_get_users_courses",
            [("userid", userId.ToString())], token);
        if (courses is not JsonArray enrolled)
        {
            return grades;
        }

        foreach (JsonNode? course in enrolled)
        {
            if (!long.TryParse(course?["id"]?.ToString(), out long courseId) || courseId <= 0)
            {
                continue;
            }
            string courseName = CleanName(course?["fullname"]?.GetValue<string>()
                ?? course?["shortname"]?.GetValue<string>() ?? "");
            JsonNode payload;
            try
            {
                // Moodle exige le cours ET l'utilisateur : sans courseid, le
                // service répond « invalidparameter » et le carnet restait vide.
                payload = await CallAsync("gradereport_user_get_grade_items",
                    [("userid", userId.ToString()), ("courseid", courseId.ToString())], token);
            }
            catch (MoodleException)
            {
                // Un cours dont le carnet est masqué ne doit pas vider les autres.
                continue;
            }
            if (payload["usergrades"] is not JsonArray report)
            {
                continue;
            }
            foreach (JsonNode? entry in report)
            {
                if (entry?["gradeitems"] is not JsonArray items)
                {
                    continue;
                }
                foreach (JsonNode? item in items)
                {
                    bool total = item?["itemtype"]?.GetValue<string>() == "course";
                    string name = CleanName(item?["itemname"]?.GetValue<string>() ?? "");
                    if (name.Length == 0 && !total)
                    {
                        continue;
                    }
                    string grade = (item?["gradeformatted"]?.GetValue<string>() ?? "").Trim();
                    if (grade.Length == 0 || grade == "-")
                    {
                        continue;
                    }
                    // Moodle en français écrit « 100,00 % » : sans virgule
                    // convertie, InvariantCulture lisait 10 000 %.
                    string rawPercent = (item?["percentageformatted"]?.ToString() ?? "")
                        .Replace("%", "").Replace('\u00A0', ' ').Trim().Replace(',', '.');
                    double? percent = double.TryParse(rawPercent, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double value)
                        ? value
                        : null;
                    grades.Add(new MoodleGrade(courseName, total ? "moyenne du cours" : name,
                        grade, percent));
                }
            }
        }
        return grades;
    }

    /// <summary>
    /// Un libellé Moodle arrive encodé deux fois : entités HTML et pourcentages
    /// d'URL (« R%C3%B4le%2... »). Sans ce nettoyage, le modèle lit du bruit.
    /// </summary>
    private static string CleanName(string raw)
    {
        if (raw.Length == 0)
        {
            return "";
        }
        string text = System.Net.WebUtility.HtmlDecode(raw);
        try
        {
            text = Uri.UnescapeDataString(text);
        }
        catch (UriFormatException)
        {
            // Un pourcentage isolé n'est pas une séquence : on garde le texte tel quel.
        }
        text = System.Text.RegularExpressions.Regex.Replace(text, "\\s+", " ").Trim();
        return text.Length <= 90 ? text : text[..87] + "…";
    }

    /// <summary>Le cours dont le nom contient la recherche (insensible aux accents).</summary>
    public async Task<MoodleCourse?> FindCourseAsync(string query, CancellationToken token = default)
    {
        IReadOnlyList<MoodleCourse> courses = await CoursesAsync(token);
        string needle = TextFold.Fold((query ?? "").Trim());
        if (needle.Length == 0)
        {
            return courses.Count == 1 ? courses[0] : null;
        }
        return courses.FirstOrDefault(course =>
                   TextFold.Fold(course.Name).Contains(needle, StringComparison.Ordinal) ||
                   TextFold.Fold(course.ShortName).Contains(needle, StringComparison.Ordinal))
               ?? (needle.Length >= 4
                   ? courses.FirstOrDefault(course =>
                       TextFold.Fold(course.Name).Contains(needle[..4], StringComparison.Ordinal))
                   : null);
    }

    /// <summary>Le plan d'un cours : sections, ressources, devoirs, quiz.</summary>
    public async Task<IReadOnlyList<MoodleContent>> ContentsAsync(long courseId,
        CancellationToken token = default)
    {
        var contents = new List<MoodleContent>();
        JsonNode payload = await CallAsync("core_course_get_contents",
            [("courseid", courseId.ToString())], token);
        if (payload is not JsonArray sections)
        {
            return contents;
        }

        foreach (JsonNode? section in sections)
        {
            string sectionName = section?["name"]?.GetValue<string>() ?? "";
            if (section?["modules"] is not JsonArray modules)
            {
                continue;
            }
            foreach (JsonNode? module in modules)
            {
                string kind = module?["modname"]?.GetValue<string>() ?? "";
                // Un « label » est un bloc de texte du cours, pas une ressource :
                // il noyait la liste (une cinquantaine par section).
                if (kind == "label")
                {
                    continue;
                }
                string name = CleanName(module?["name"]?.GetValue<string>() ?? "");
                if (name.Length == 0)
                {
                    continue;
                }
                contents.Add(new MoodleContent(CleanName(sectionName), name, kind,
                    module?["url"]?.GetValue<string>() ?? ""));
            }
        }
        return contents;
    }

    /// <summary>
    /// Les devoirs récents et leur état de rendu. Moodle ne donne l'état que
    /// devoir par devoir : on s'arrête à vingt appels pour ne pas faire une
    /// rafale de requêtes sur le serveur de l'établissement.
    /// </summary>
    public async Task<IReadOnlyList<MoodleSubmission>> SubmissionsAsync(int days,
        CancellationToken token = default)
    {
        var list = new List<MoodleSubmission>();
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
            return list;
        }

        JsonNode payload = await CallAsync("mod_assign_get_assignments", arguments.ToArray(), token);
        if (payload["courses"] is not JsonArray withAssignments)
        {
            return list;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long from = now - Math.Clamp(days, 1, 60) * 86400L;
        var due = new List<(string Course, string Id, string Name, long Due)>();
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
                string id = item?["id"]?.ToString() ?? "";
                string name = item?["name"]?.GetValue<string>() ?? "";
                long dueAt = long.TryParse(item?["duedate"]?.ToString(), out long parsed) ? parsed : 0;
                if (id.Length == 0 || name.Length == 0 || dueAt <= 0 || dueAt < from ||
                    dueAt > now + 30L * 86400)
                {
                    continue;
                }
                due.Add((courseName, id, name, dueAt));
            }
        }
        due.Sort((left, right) => left.Due.CompareTo(right.Due));

        int calls = 0;
        foreach ((string course, string id, string name, long dueAt) in due)
        {
            if (calls++ >= 20)
            {
                break;
            }
            string state = "non rendu";
            try
            {
                JsonNode status = await CallAsync("mod_assign_get_submission_status",
                    [("assignid", id)], token);
                if (status["lastattempt"]?["submission"]?["status"]?.GetValue<string>() is string value &&
                    value.Length > 0)
                {
                    state = value == "submitted" ? "rendu" : "état " + value;
                }
            }
            catch (MoodleException)
            {
                state = "état inconnu";
            }
            list.Add(new MoodleSubmission(course, name,
                DateTimeOffset.FromUnixTimeSeconds(dueAt).ToLocalTime(), state));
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

        using HttpResponseMessage response = await Http.GetAsync(url, token);
        string body = await response.Content.ReadAsStringAsync(token);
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
            if (code.Contains("invalidtoken", StringComparison.OrdinalIgnoreCase))
            {
                throw new MoodleException(
                    "Le jeton Moodle n'est plus valide : reconnecte-toi (Réglages → Moodle).");
            }
            throw new MoodleException(code.Length > 0 ? $"{message} ({code})" : message);
        }
        if (!response.IsSuccessStatusCode)
        {
            throw new MoodleException("Moodle a répondu " + (int)response.StatusCode +
                " : le service web est peut-être fermé sur ce site.");
        }
        return payload;
    }
}
