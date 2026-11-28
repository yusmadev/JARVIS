using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;

namespace Jarvis.Core;

/// <summary>Un rendez-vous d'un agenda externe (ICS).</summary>
public sealed record CalendarEvent(string Title, DateTimeOffset? Start, DateTimeOffset? End,
    string Location, bool AllDay)
{
    public string Label => Start is null
        ? Title
        : AllDay
            ? $"{Start.Value:ddd dd/MM} — {Title}"
            : $"{Start.Value:ddd dd/MM HH:mm} — {Title}";
}

/// <summary>
/// Lecture d'un agenda publié au format iCalendar : l'adresse secrète que
/// Google Agenda, Outlook ou l'ENT donnent pour « intégrer cet agenda ». Pas de
/// compte, pas de jeton, pas d'OAuth — juste une URL qui renvoie du texte.
/// </summary>
public static class CalendarFeed
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    /// <summary>
    /// Charge l'agenda et ne garde que la fenêtre demandée. Une adresse locale
    /// (fichier .ics) marche aussi : c'est ce qui permet de tester hors ligne.
    /// </summary>
    public static async Task<IReadOnlyList<CalendarEvent>> LoadAsync(string url, int days,
        CancellationToken token = default)
    {
        string text;
        if (url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            text = await Http.GetStringAsync(url, token);
        }
        else
        {
            text = await File.ReadAllTextAsync(url, token);
        }

        DateTimeOffset from = DateTimeOffset.Now.AddDays(-1);
        DateTimeOffset to = DateTimeOffset.Now.AddDays(Math.Clamp(days, 1, 120));
        return Parse(text, from, to);
    }

    /// <summary>
    /// Analyse le texte iCalendar. Les lignes repliées (commençant par une
    /// espace) sont recollées avant lecture, sinon un titre long arrive coupé.
    /// </summary>
    public static IReadOnlyList<CalendarEvent> Parse(string text, DateTimeOffset from,
        DateTimeOffset to)
    {
        var events = new List<CalendarEvent>();
        string unfolded = text.Replace("\r\n", "\n").Replace("\r", "\n")
            .Replace("\n ", "").Replace("\n\t", "");
        string[] lines = unfolded.Split('\n');

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        bool inside = false;
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd();
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                inside = true;
                fields.Clear();
                continue;
            }
            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                inside = false;
                CalendarEvent? item = Build(fields, from, to);
                if (item is not null)
                {
                    events.Add(item);
                }
                continue;
            }
            if (!inside)
            {
                continue;
            }
            int colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }
            string name = line[..colon];
            int semicolon = name.IndexOf(';');
            if (semicolon >= 0)
            {
                name = name[..semicolon];
            }
            fields[name.Trim().ToUpperInvariant()] = line[(colon + 1)..];
        }

        events.Sort((left, right) => Nullable.Compare(left.Start, right.Start));
        return events;
    }

    private static CalendarEvent? Build(Dictionary<string, string> fields, DateTimeOffset from,
        DateTimeOffset to)
    {
        string title = Unescape(fields.GetValueOrDefault("SUMMARY", "")).Trim();
        if (title.Length == 0)
        {
            return null;
        }
        bool allDay = false;
        DateTimeOffset? start = ParseDate(fields.GetValueOrDefault("DTSTART", ""), ref allDay);
        DateTimeOffset? end = ParseDate(fields.GetValueOrDefault("DTEND", ""), ref allDay);
        if (start is null)
        {
            return null;
        }
        // Un rendez-vous qui finit avant la fenêtre ne sert à rien ; un événement
        // sans fin (réunion d'une journée) est gardé s'il commence dedans.
        DateTimeOffset last = end ?? start.Value.AddHours(2);
        if (last < from || start.Value > to)
        {
            return null;
        }
        return new CalendarEvent(title, start, end,
            Unescape(fields.GetValueOrDefault("LOCATION", "")).Trim(), allDay);
    }

    /// <summary>20261128T080000Z, 20261128T080000 ou 20261128 (journée entière).</summary>
    private static DateTimeOffset? ParseDate(string value, ref bool allDay)
    {
        string text = value.Trim();
        if (text.Length == 0)
        {
            return null;
        }
        if (text.Length == 8)
        {
            allDay = true;
            return DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal, out DateTime day)
                ? new DateTimeOffset(day)
                : null;
        }
        string pattern = text.EndsWith('Z') ? "yyyyMMdd'T'HHmmss'Z'" : "yyyyMMdd'T'HHmmss";
        DateTimeStyles style = text.EndsWith('Z')
            ? DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
            : DateTimeStyles.AssumeLocal;
        string trimmed = text.EndsWith('Z') ? text : text;
        return DateTimeOffset.TryParseExact(trimmed, pattern, CultureInfo.InvariantCulture, style,
            out DateTimeOffset parsed)
            ? parsed.ToLocalTime()
            : null;
    }

    private static string Unescape(string text) => new StringBuilder(text)
        .Replace("\\,", ",")
        .Replace("\\n", " ")
        .Replace("\\N", " ")
        .Replace("\\;", ";")
        .Replace("\\\\", "\\")
        .ToString();
}
