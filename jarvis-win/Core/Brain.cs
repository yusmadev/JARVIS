using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Jarvis.Core.Ent;

namespace Jarvis.Core;

/// <summary>
/// Le « second cerveau » : un dossier de notes Markdown lisible dans Obsidian,
/// rempli avec les vraies données de l'ENT et de Moodle, plus un journal des
/// échanges. Le chat s'en sert pour ne rien oublier d'une session à l'autre.
/// </summary>
public sealed class Brain(EntService ent, MoodleClient moodle)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Le coffre de notes. Par défaut Documents\Jarvis, visible par l'élève ;
    /// un coffre déjà créé dans les données de l'application y reste, pour ne
    /// pas perdre les notes d'une version précédente (et les tests, qui vivent
    /// dans un dossier temporaire, n'écrivent jamais dans Documents).
    /// </summary>
    public string Root { get; } = NotesFolder();

    private static string NotesFolder()
    {
        string legacy = Path.Combine(AppConfig.Folder, "vault");
        if (Directory.Exists(legacy) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("JARVIS_DATA_DIR")))
        {
            return legacy;
        }
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return string.IsNullOrWhiteSpace(documents)
            ? legacy
            : Path.Combine(documents, "Jarvis");
    }

    public DateTime? LastSync { get; private set; }

    public string LastError { get; private set; } = "";

    public bool Ready => Directory.Exists(Root);

    /// <summary>Écrit (ou réécrit) les notes de l'ENT, de Moodle et le mode d'emploi.</summary>
    public async Task<bool> SyncAsync(CancellationToken token = default)
    {
        if (!ent.Connected)
        {
            LastError = "ENT non connecté : rien à synchroniser.";
            return false;
        }

        await _gate.WaitAsync(token);
        try
        {
            Directory.CreateDirectory(Root);
            string stamp = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
            LastError = "";

            await WriteReadmeAsync(token);

            var schedule = new StringBuilder();
            schedule.AppendLine(Header("Emploi du temps", stamp));
            schedule.AppendLine("# Emploi du temps de la semaine");
            schedule.AppendLine();
            IReadOnlyList<EntDay> week = await ent.WeekAsync(DateTime.Today, token: token);
            if (week.Count == 0)
            {
                schedule.AppendLine("Aucun cours publié pour cette semaine.");
            }
            foreach (EntDay day in week)
            {
                schedule.AppendLine($"## {day.Date:dddd dd MMMM}");
                schedule.AppendLine();
                if (day.Lessons.Count == 0)
                {
                    schedule.AppendLine("- —");
                }
                foreach (EntLesson lesson in day.Lessons)
                {
                    string time = lesson.Start is null
                        ? ""
                        : lesson.Start.Value.ToString("HH:mm") + (lesson.End is null ? "" : "–" + lesson.End.Value.ToString("HH:mm")) + " ";
                    schedule.AppendLine($"- {time}{lesson.Subject}{(lesson.Canceled ? " (annulé)" : "")}{(lesson.Room.Length > 0 ? " · " + lesson.Room : "")}");
                }
                schedule.AppendLine();
            }
            await WriteAsync("ENT/Emploi du temps.md", schedule.ToString(), token);

            var homework = new StringBuilder();
            homework.AppendLine(Header("Devoirs ENT", stamp));
            homework.AppendLine("# Devoirs donnés par l'ENT");
            homework.AppendLine();
            IReadOnlyList<EntHomework> work = await ent.HomeworkAsync(45, token: token);
            if (work.Count == 0)
            {
                homework.AppendLine("Aucun devoir dans les trois prochaines semaines.");
            }
            foreach (EntHomework item in work)
            {
                string due = item.Due is null ? "sans date" : item.Due.Value.ToString("dddd dd/MM");
                string detail = Regex.Replace(item.Text, @"https?://\S+", "").Trim();
                homework.AppendLine($"## {due} — {item.Subject}");
                homework.AppendLine();
                homework.AppendLine($"- **{item.Title}**");
                if (detail.Length > 0)
                {
                    homework.AppendLine($"- {detail[..Math.Min(detail.Length, 600)]}");
                }
                homework.AppendLine();
            }
            await WriteAsync("ENT/Devoirs.md", homework.ToString(), token);

            if (moodle.Configured)
            {
                var courses = new StringBuilder();
                courses.AppendLine(Header("Cours Moodle", stamp));
                courses.AppendLine("# Cours Moodle");
                courses.AppendLine();
                IReadOnlyList<MoodleCourse> list = await moodle.CoursesAsync(token);
                if (list.Count == 0)
                {
                    courses.AppendLine("Aucun cours visible avec ce jeton.");
                }
                foreach (MoodleCourse course in list)
                {
                    courses.AppendLine($"- **{course.Name}**" + (course.ShortName.Length > 0 ? $" ({course.ShortName})" : ""));
                }
                await WriteAsync("Moodle/Cours.md", courses.ToString(), token);

                var tasks = new StringBuilder();
                tasks.AppendLine(Header("Échéances Moodle", stamp));
                tasks.AppendLine("# Échéances Moodle");
                tasks.AppendLine();
                IReadOnlyList<MoodleTask> upcoming = await moodle.UpcomingAsync(30, token);
                if (upcoming.Count == 0)
                {
                    tasks.AppendLine("Rien à rendre dans les prochaines semaines.");
                }
                foreach (MoodleTask task in upcoming)
                {
                    string due = task.Due is null ? "sans date" : task.Due.Value.ToString("dddd dd/MM HH:mm");
                    tasks.AppendLine($"- **{due}** — {task.Course} : {task.Name}" +
                                     (task.Kind.Length > 0 ? $" [{task.Kind}]" : ""));
                }
                await WriteAsync("Moodle/Échéances.md", tasks.ToString(), token);
            }

            LastSync = DateTime.Now;
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Note la question et la réponse du jour : mémoire longue du chat.</summary>
    public async Task RememberAsync(string question, string answer, CancellationToken token = default)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(Root, "Mémoire"));
            string path = Path.Combine(Root, "Mémoire", "Journal.md");
            var entry = new StringBuilder();
            entry.AppendLine($"## {DateTime.Now:dddd dd MMMM yyyy — HH:mm}");
            entry.AppendLine();
            entry.AppendLine("**Moi :** " + Trim(question, 600));
            entry.AppendLine();
            entry.AppendLine("**Jarvis :** " + Trim(answer, 1200));
            entry.AppendLine();
            await File.AppendAllTextAsync(path, entry.ToString(), token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Le journal ne doit jamais empêcher une réponse.
        }
    }

    /// <summary>
    /// Efface le journal des échanges. Sans précision (<paramref name="about"/>
    /// nul), tout le journal disparaît ; avec une phrase, seuls les échanges qui
    /// en parlent sont retirés ; si la phrase ne dit rien d'exploitable (« oublie
    /// ça »), c'est le dernier échange qui part. Les notes de l'ENT et de Moodle
    /// restent : elles sont réécrites à la prochaine synchronisation.
    /// </summary>
    public async Task<int> ForgetAsync(string? about = null, CancellationToken token = default)
    {
        try
        {
            string path = Path.Combine(Root, "Mémoire", "Journal.md");
            if (!File.Exists(path))
            {
                return 0;
            }
            string content = await File.ReadAllTextAsync(path, token);
            string kept = FilterJournal(content, about);
            if (kept == content)
            {
                return 0;
            }
            await File.WriteAllTextAsync(path, kept, token);
            return CountEntries(content) - CountEntries(kept);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Le journal sans les échanges à oublier. Séparé du disque pour être
    /// vérifiable : une suppression de mémoire ne doit jamais emporter autre
    /// chose que ce que l'élève a demandé.
    /// </summary>
    internal static string FilterJournal(string content, string? about)
    {
        if (about is null)
        {
            return "";
        }
        // Les mots de la demande elle-même ne désignent pas un souvenir.
        string[] stop =
        [
            "oublie", "oublier", "efface", "effacer", "supprime", "supprimer",
            "le", "la", "les", "de", "du", "des", "ce", "cette", "ca", "tout",
            "memoire", "journal", "conversation", "conversations", "echange",
            "echanges", "souvenir", "souvenirs",
        ];
        string[] words = Regex.Split(TextFold.Fold(about), "[^a-z0-9]+")
            .Where(word => word.Length >= 3 && !stop.Contains(word))
            .Distinct()
            .ToArray();
        List<string> blocks = Blocks(content);
        if (words.Length == 0)
        {
            if (blocks.Count == 0)
            {
                return content;
            }
            blocks.RemoveAt(blocks.Count - 1);
            return string.Concat(blocks);
        }
        return string.Concat(blocks.Where(block =>
        {
            string plain = TextFold.Fold(block);
            return !words.Any(word => plain.Contains(word, StringComparison.Ordinal));
        }));
    }

    /// <summary>Le journal découpé en échanges : chacun commence par « ## ».</summary>
    private static List<string> Blocks(string content) =>
        Regex.Split(content, @"(?m)(?=^## )").Where(block => block.Length > 0).ToList();

    private static int CountEntries(string content) =>
        Regex.Matches(content, @"(?m)^## ").Count;

    /// <summary>Les passages des notes qui parlent de la question posée.</summary>
    public string Recall(string question)
    {
        try
        {
            if (!Directory.Exists(Root))
            {
                return "";
            }
            string[] words = Regex.Split(Fold(question), "[^a-z0-9]+")
                .Where(word => word.Length >= 4)
                .Distinct()
                .Take(8)
                .ToArray();
            if (words.Length == 0)
            {
                return "";
            }

            var hits = new List<(int Score, string Line)>();
            foreach (string file in Directory.EnumerateFiles(Root, "*.md", SearchOption.AllDirectories))
            {
                if (new FileInfo(file).Length > 400_000)
                {
                    continue;
                }
                string name = Path.GetFileNameWithoutExtension(file);
                if (name == "Lisez-moi")
                {
                    continue;
                }
                foreach (string line in File.ReadLines(file))
                {
                    string trimmed = line.Trim();
                    if (trimmed.Length < 12 || trimmed.StartsWith("---", StringComparison.Ordinal) ||
                        trimmed.StartsWith('#') || trimmed.StartsWith("titre:", StringComparison.Ordinal) ||
                        trimmed.StartsWith("mis à jour:", StringComparison.Ordinal) ||
                        trimmed.StartsWith("source:", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    string plain = Fold(trimmed);
                    int score = words.Count(word => plain.Contains(word, StringComparison.Ordinal));
                    if (score > 0)
                    {
                        hits.Add((score, $"[{name}] {trimmed}"));
                    }
                }
            }

            var reply = new StringBuilder();
            foreach ((int _, string line) in hits
                         .OrderByDescending(hit => hit.Score)
                         .ThenBy(hit => hit.Line.Length))
            {
                if (reply.Length + line.Length > 1800)
                {
                    break;
                }
                if (reply.ToString().Contains(line, StringComparison.Ordinal))
                {
                    continue;
                }
                reply.AppendLine("- " + line);
            }
            return reply.ToString().TrimEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    private async Task WriteReadmeAsync(CancellationToken token)
    {
        string path = Path.Combine(Root, "Lisez-moi.md");
        if (File.Exists(path))
        {
            return;
        }
        string text = """
            # Le cerveau de Jarvis

            Ce dossier est un coffre Obsidian : ouvre-le comme coffre (Open folder as vault)
            pour naviguer dans tes cours, tes devoirs et l'historique de tes échanges.

            - `ENT/` : emploi du temps et devoirs tels que l'ENT les publie.
            - `Moodle/` : cours et échéances Moodle.
            - `Mémoire/Journal.md` : chaque question et chaque réponse, datées.

            Jarvis le met à jour régulièrement et s'en sert pour répondre : tout ce qui
            est écrit ici reste sur cet ordinateur.
            """;
        await File.WriteAllTextAsync(path, text, token);
    }

    private static string Header(string title, string stamp) =>
        $"""
        ---
        titre: {title}
        mis à jour: {stamp}
        source: Jarvis
        ---

        """;

    private async Task WriteAsync(string relative, string content, CancellationToken token)
    {
        string path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content, token);
    }

    /// <summary>Minuscules sans accents, par l'implémentation commune du programme.</summary>
    private static string Fold(string text) => TextFold.Fold(text);

    private static string Trim(string text, int limit) =>
        text.Length <= limit ? text : text[..(limit - 1)] + "…";
}
