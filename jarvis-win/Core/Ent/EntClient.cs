using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Core.Ent;

public sealed record EntLesson(
    string Id,
    string Subject,
    string Title,
    DateTimeOffset? Start,
    DateTimeOffset? End,
    string Room,
    bool Canceled,
    string Teachers,
    bool HasContent);

public sealed record EntDay(DateOnly Date, List<EntLesson> Lessons);

public sealed record EntHomework(
    string Id,
    string Subject,
    string Title,
    DateTimeOffset? Due,
    bool Done,
    string Text);

/// <summary>
/// Une ligne d'ENT lue sans schéma garanti : notes et absences changent de
/// forme selon l'établissement, on garde donc ce qui se lit et on laisse le
/// reste vide plutôt que de faire échouer toute la lecture.
/// </summary>
public sealed record EntRecord(string Subject, string Title, string When, string Detail);

/// <summary>Lecture de l'agenda et du cahier de textes de l'ENT.</summary>
public sealed class EntClient(EntAuth auth, AppConfig config, HttpClient? http = null)
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(40) };
    private readonly HttpClient _http = http ?? SharedHttp;

    public async Task<EntProfile> UserInfoAsync(CancellationToken token = default)
    {
        string sub = auth.Sub;
        if (string.IsNullOrWhiteSpace(sub))
        {
            throw new EntAuthException("Identité ENT indisponible : reconnecte-toi.");
        }
        Dictionary<string, object?> data = await GetAsync($"/users-info/{sub}",
            [("include", "school,students,students.school")], token)
            ?? throw new EntAuthException("L'ENT n'a pas renvoyé d'identité.");

        var students = data.List("students");
        Dictionary<string, object?> student = students.Count > 0 ? students[0] : [];
        Dictionary<string, object?> school = data.Map("prioritySchool");
        if (school.Count == 0)
        {
            school = data.Map("school");
        }
        return new EntProfile
        {
            Sub = sub,
            FirstName = FirstNonEmpty(data.Str("firstName"), student.Str("firstName")),
            LastName = FirstNonEmpty(data.Str("lastName"), student.Str("lastName")),
            ClassName = student.Str("className"),
            SchoolName = FirstNonEmpty(school.Str("name"), config.Ent.SchoolName),
            SchoolId = school.Str("id"),
            StudentId = FirstNonEmpty(student.Str("id"), sub),
        };
    }

    public async Task<List<EntDay>> AgendaAsync(DateOnly start, DateOnly end, CancellationToken token = default)
    {
        string student = StudentId();
        object? payload = await GetRawAsync("/agendas",
        [
            ("include", "lessons,lessons.subject,lessons.teachers,homeworkAssignments,homeworkAssignments.subject"),
            ("filter[student.id]", student),
            ("filter[date][GE]", start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("filter[date][LE]", end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("page[limit]", "100"),
            ("page[offset]", "0"),
        ], token);

        return MapAgenda(payload);
    }

    /// <summary>Transforme une réponse /agendas en jours lisibles.</summary>
    public static List<EntDay> MapAgenda(object? payload)
    {
        var days = new List<EntDay>();
        foreach (Dictionary<string, object?> day in AsMaps(payload))
        {
            string rawDate = day.Str("date");
            if (!DateOnly.TryParse(rawDate, CultureInfo.InvariantCulture, out DateOnly date) &&
                !DateOnly.TryParseExact(rawDate, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out date))
            {
                continue;
            }

            var lessons = new List<EntLesson>();
            foreach (Dictionary<string, object?> lesson in day.List("lessons"))
            {
                lessons.Add(new EntLesson(
                    lesson.Str("id"),
                    lesson.Map("subject").Str("label"),
                    JsonApi.Plain(lesson.Str("title")),
                    ParseDate(lesson.Str("startDateTime")),
                    ParseDate(lesson.Str("endDateTime")),
                    lesson.Str("location"),
                    lesson.Str("canceled").Equals("true", StringComparison.OrdinalIgnoreCase) ||
                        lesson.Str("canceled") == "True",
                    string.Join(", ", lesson.List("teachers").Select(PersonName)
                        .Where(name => name.Length > 0)),
                    lesson.Str("anyContent").Equals("true", StringComparison.OrdinalIgnoreCase) ||
                        lesson.Str("anyContent") == "True"));
            }
            lessons.Sort((left, right) => Nullable.Compare(left.Start, right.Start));
            days.Add(new EntDay(date, lessons));
        }
        days.Sort((left, right) => left.Date.CompareTo(right.Date));
        return days;
    }

    public async Task<List<EntHomework>> HomeworkAsync(int days, CancellationToken token = default)
    {
        string student = StudentId();
        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        object? payload = await GetRawAsync("/homework-assignments",
        [
            ("include", "subject,teacher,teacher.person"),
            ("filter[student.id]", student),
            ("filter[dueDate][GE]", today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("filter[dueDate][LE]", today.AddDays(Math.Max(1, days)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("page[limit]", "100"),
            ("page[offset]", "0"),
            ("fields[homework]", "title,done,dueDateTime,html"),
            ("fields[subject]", "label,color"),
        ], token);

        return MapHomework(payload);
    }

    /// <summary>
    /// Coche (ou décoche) un devoir dans Mon Bureau Numérique. Skolengo expose
    /// l'attribut « done » en écriture sur /homework-assignments/{id} : c'est
    /// exactement ce que fait l'application mobile quand l'élève coche la case.
    /// </summary>
    public async Task SetHomeworkDoneAsync(string id, bool done, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new EntAuthException("Ce devoir n'a pas d'identifiant ENT.");
        }

        string body = JsonSerializer.Serialize(new
        {
            data = new
            {
                type = "homework",
                id,
                attributes = new { done },
            },
        });

        for (int attempt = 0; attempt < 2; attempt++)
        {
            Dictionary<string, string> headers = await auth.ApiHeadersAsync(token);
            using var request = new HttpRequestMessage(HttpMethod.Patch,
                BuildUrl($"/homework-assignments/{Uri.EscapeDataString(id)}",
                [
                    ("filter[student.id]", StudentId()),
                    ("include", "subject"),
                ]));
            foreach ((string name, string value) in headers)
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }
            request.Content = new StringContent(body, Encoding.UTF8, "application/vnd.api+json");

            using HttpResponseMessage response = await _http.SendAsync(request, token);
            string text = await response.Content.ReadAsStringAsync(token);

            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                await auth.RefreshAsync(token);
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                throw new EntAuthException(
                    $"Mon Bureau Numérique a refusé la mise à jour ({(int)response.StatusCode}) : {Excerpt(text)}");
            }
            return;
        }
        throw new EntAuthException("Session ENT expirée : reconnecte-toi.");
    }

    /// <summary>Transforme une réponse /homework-assignments en devoirs lisibles.</summary>
    public static List<EntHomework> MapHomework(object? payload)
    {
        var items = new List<EntHomework>();
        foreach (Dictionary<string, object?> item in AsMaps(payload))
        {
            bool done = item.Str("done") is "true" or "True";
            if (done)
            {
                continue;
            }
            string title = JsonApi.Plain(item.Str("title"));
            items.Add(new EntHomework(
                item.Str("id"),
                item.Map("subject").Str("label"),
                title.Length == 0 ? "(sans titre)" : title,
                ParseDate(item.Str("dueDateTime")),
                false,
                Trim(JsonApi.Plain(item.Str("html")), 600)));
        }
        items.Sort((left, right) => Nullable.Compare(left.Due, right.Due));
        return items;
    }

    /// <summary>Notes publiées par l'ENT (évaluations), de la plus récente à la plus ancienne.</summary>
    public async Task<List<EntRecord>> EvaluationsAsync(CancellationToken token = default)
    {
        object? payload = await GetRawAsync("/evaluations",
        [
            ("filter[student.id]", StudentId()),
            ("include", "subject"),
            ("page[limit]", "50"),
        ], token);
        var items = new List<EntRecord>();
        foreach (Dictionary<string, object?> item in AsMaps(payload))
        {
            string subject = item.Map("subject").Str("label");
            string title = FirstNonEmpty(JsonApi.Plain(item.Str("title")),
                JsonApi.Plain(item.Str("name")), JsonApi.Plain(item.Str("label")));
            string when = FirstNonEmpty(item.Str("date"), item.Str("startDateTime"),
                item.Str("dueDateTime"));
            string detail = FirstNonEmpty(item.Str("mark"), item.Str("score"),
                item.Str("value"), item.Str("comment"));
            if (title.Length == 0 && detail.Length == 0)
            {
                continue;
            }
            items.Add(new EntRecord(subject, title.Length == 0 ? "Évaluation" : title, when,
                detail.Length == 0 ? "" : "note " + detail));
        }
        return items;
    }

    /// <summary>Absences et retards signalés par l'ENT.</summary>
    public async Task<List<EntRecord>> AbsencesAsync(CancellationToken token = default)
    {
        object? payload = await GetRawAsync("/absences",
        [
            ("filter[student.id]", StudentId()),
            ("page[limit]", "50"),
        ], token);
        var items = new List<EntRecord>();
        foreach (Dictionary<string, object?> item in AsMaps(payload))
        {
            string when = FirstNonEmpty(item.Str("startDate"), item.Str("date"),
                item.Str("startDateTime"));
            string end = FirstNonEmpty(item.Str("endDate"), item.Str("endDateTime"));
            string subject = item.Map("subject").Str("label");
            string kind = FirstNonEmpty(item.Str("type"), item.Str("label"),
                item.Str("kind"));
            bool justified = item.Str("justified") is "true" or "True";
            items.Add(new EntRecord(subject, kind.Length == 0 ? "Absence" : kind, when,
                (end.Length > 0 ? "jusqu'au " + end + " " : "") +
                (justified ? "justifiée" : "non justifiée")));
        }
        return items;
    }

    private string StudentId()
    {
        string student = config.Ent.StudentId;
        if (string.IsNullOrWhiteSpace(student))
        {
            throw new EntAuthException("Identité ENT incomplète : reconnecte-toi.");
        }
        return student;
    }

    private async Task<Dictionary<string, object?>> GetAsync(string path,
        List<(string Key, string Value)> query, CancellationToken token)
    {
        object? raw = await GetRawAsync(path, query, token);
        return AsMaps(raw).FirstOrDefault() ?? new Dictionary<string, object?>();
    }

    private async Task<object?> GetRawAsync(string path, List<(string Key, string Value)> query,
        CancellationToken token)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            Dictionary<string, string> headers = await auth.ApiHeadersAsync(token);
            using var request = new HttpRequestMessage(HttpMethod.Get, BuildUrl(path, query));
            foreach ((string name, string value) in headers)
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }
            using HttpResponseMessage response = await _http.SendAsync(request, token);
            string body = await response.Content.ReadAsStringAsync(token);

            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                await auth.RefreshAsync(token);
                continue;
            }
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new EntAuthException(
                    $"L'ENT refuse cette donnée pour ton compte (403) : {Excerpt(body)}");
            }
            if (!response.IsSuccessStatusCode)
            {
                throw new EntAuthException(
                    $"L'ENT a répondu {(int)response.StatusCode} : {Excerpt(body)}");
            }
            JsonNode? payload = JsonNode.Parse(body);
            return JsonApi.Deserialize(payload);
        }
        throw new EntAuthException("Session ENT expirée : reconnecte-toi.");
    }

    /// <summary>
    /// Début du corps de réponse, pour que l'erreur dise ce que l'ENT a répondu.
    /// Les jetons et le balisage sont retirés : ce texte finit dans un fichier.
    /// </summary>
    private static string Excerpt(string body)
    {
        string text = System.Text.RegularExpressions.Regex.Replace(
            body, "<[^>]{0,200}>", " ");
        text = System.Text.RegularExpressions.Regex.Replace(text, "eyJ[A-Za-z0-9_\\-\\.]{20,}", "[jeton]");
        text = System.Text.RegularExpressions.Regex.Replace(text, "\\s+", " ").Trim();
        if (text.Length == 0)
        {
            return "réponse vide";
        }
        return text.Length <= 140 ? text : text[..137] + "…";
    }

    private static string BuildUrl(string path, List<(string Key, string Value)> query)
    {
        string url = EntAuth.ApiBase + path;
        if (query.Count == 0)
        {
            return url;
        }
        return url + "?" + string.Join("&", query.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
    }

    private static IEnumerable<Dictionary<string, object?>> AsMaps(object? value) =>
        value switch
        {
            List<Dictionary<string, object?>?> list => list.OfType<Dictionary<string, object?>>(),
            Dictionary<string, object?> single => [single],
            _ => [],
        };

    private static string PersonName(Dictionary<string, object?> person)
    {
        Dictionary<string, object?> inner = person.Map("person");
        if (inner.Count > 0)
        {
            person = inner;
        }
        string name = $"{person.Str("firstName")} {person.Str("lastName")}".Trim();
        return name.Length > 0 ? name : person.Str("name");
    }

    private static DateTimeOffset? ParseDate(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset parsed)
            ? parsed.ToLocalTime()
            : null;

    private static string FirstNonEmpty(params string[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "";

    private static string Trim(string text, int max) => text.Length <= max ? text : text[..max] + "…";
}
