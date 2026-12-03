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
            int learned = await RememberProfileAsync(question, token);
            entry.AppendLine($"## {DateTime.Now:dddd dd MMMM yyyy — HH:mm}");
            entry.AppendLine();
            entry.AppendLine("**Moi :** " + Trim(question, 600));
            entry.AppendLine();
            entry.AppendLine("**Jarvis :** " + Trim(answer, 1200));
            entry.AppendLine();
            entry.AppendLine(learned == 0
                ? "**Profil :** rien de nouveau à noter."
                : $"**Profil :** {learned} fait{(learned > 1 ? "s" : "")} ajouté{(learned > 1 ? "s" : "")} à [[Mémoire/Profil|Profil]].");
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

    /// <summary>Les sections du profil, dans l'ordre où l'élève les relit.</summary>
    private static readonly string[] SectionNames =
        ["Identité", "Préférences", "Habitudes", "Points à retenir"];

    /// <summary>« je suis en 2nde », « ma classe est la 1re » : la classe de l'élève.</summary>
    private static readonly Regex ClassLine = new(
        @"\b(je suis en|je suis au|je suis a|ma classe est|je passe en)\s+" +
        @"(2nde|seconde|1re|premiere|terminale|3e|4e|5e|6e|cap|bac)\b",
        RegexOptions.CultureInvariant);

    /// <summary>« j'ai 15 ans » : l'âge, gardé dans l'identité.</summary>
    private static readonly Regex AgeLine = new(@"\bj'ai\s+\d{1,2}\s*ans?\b",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// Note les faits durables de l'élève dans Mémoire/Profil.md. Chaque ligne
    /// vient d'une phrase qu'il a lui-même écrite : rien n'est deviné. Le
    /// journal garde l'échange entier, le profil garde ce qui sert plus tard.
    /// </summary>
    private async Task<int> RememberProfileAsync(string question, CancellationToken token)
    {
        List<(string Section, string Fact)> found = Facts(question);
        if (found.Count == 0)
        {
            return 0;
        }
        try
        {
            string path = ProfilePath();
            Dictionary<string, List<string>> sections = ReadProfile(path);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (List<string> lines in sections.Values)
            {
                foreach (string line in lines)
                {
                    seen.Add(KeyOf(line));
                }
            }
            string stamp = DateTime.Now.ToString("dd/MM/yyyy");
            int saved = 0;
            foreach ((string section, string fact) in found)
            {
                if (!seen.Add(KeyOf(fact)))
                {
                    continue;
                }
                sections[section].Add($"- **{stamp}** — {fact} {TagOf(section)}");
                saved++;
            }
            if (saved == 0)
            {
                return 0;
            }
            // Un profil ne doit pas devenir un roman : chaque section garde ses
            // faits les plus récents, et le fichier reste court à relire.
            foreach (string section in SectionNames)
            {
                List<string> lines = sections[section];
                if (lines.Count > 40)
                {
                    lines.RemoveRange(0, lines.Count - 40);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, ProfileText(sections), token);
            return saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Le journal suffit : un disque plein ne coupe jamais la réponse.
            return 0;
        }
    }

    /// <summary>La note de profil à nous : jamais par-dessus celle de l'élève.</summary>
    private string ProfilePath()
    {
        string ours = Path.Combine(Root, "Mémoire", "Profil.md");
        if (!File.Exists(ours))
        {
            return ours;
        }
        string head;
        try
        {
            using var reader = new StreamReader(ours);
            char[] buffer = new char[600];
            int read = reader.Read(buffer, 0, buffer.Length);
            head = new string(buffer, 0, read);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Path.Combine(Root, "Mémoire", "Profil (Jarvis).md");
        }
        // Une note écrite par l'élève n'est jamais réécrite : la nôtre vit à côté.
        return head.Contains("source: Jarvis", StringComparison.Ordinal)
            ? ours
            : Path.Combine(Root, "Mémoire", "Profil (Jarvis).md");
    }

    /// <summary>Les faits déjà notés, section par section (un fichier absent est vide).</summary>
    private static Dictionary<string, List<string>> ReadProfile(string path)
    {
        var sections = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string name in SectionNames)
        {
            sections[name] = new List<string>();
        }
        try
        {
            if (!File.Exists(path))
            {
                return sections;
            }
            string current = "";
            foreach (string line in File.ReadLines(path))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("## ", StringComparison.Ordinal))
                {
                    string title = trimmed[3..].Trim();
                    current = sections.ContainsKey(title) ? title : "";
                    continue;
                }
                if (current.Length > 0 && trimmed.StartsWith("- ", StringComparison.Ordinal))
                {
                    sections[current].Add(trimmed);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Un profil illisible repart de ce qu'on vient de comprendre.
        }
        return sections;
    }

    /// <summary>Le profil entier, avec son en-tête que Obsidian lit.</summary>
    private static string ProfileText(Dictionary<string, List<string>> sections)
    {
        var text = new StringBuilder();
        text.AppendLine("---");
        text.AppendLine("titre: Profil de l'élève");
        text.AppendLine("mis à jour: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
        text.AppendLine("source: Jarvis");
        text.AppendLine("tags: [profil, eleve, memoire]");
        text.AppendLine("---");
        text.AppendLine();
        text.AppendLine("# Profil de l'élève");
        text.AppendLine();
        text.AppendLine("Faits notés automatiquement à partir de ce que l'élève me raconte : rien n'est");
        text.AppendLine("deviné. Journal complet : [[Mémoire/Journal|Journal]]. Ce fichier se modifie dans");
        text.AppendLine("Obsidian, et Jarvis ne réécrit jamais une note que l'élève a écrite lui-même.");
        foreach (string name in SectionNames)
        {
            text.AppendLine();
            text.AppendLine("## " + name);
            text.AppendLine();
            List<string> lines = sections[name];
            if (lines.Count == 0)
            {
                text.AppendLine("_Rien de noté pour l'instant._");
                continue;
            }
            foreach (string line in lines)
            {
                text.AppendLine(line);
            }
        }
        return text.ToString();
    }

    /// <summary>Le tag Obsidian d'une section, pour retrouver les faits dans le graphe.</summary>
    private static string TagOf(string section) => section switch
    {
        "Identité" => "#identite",
        "Préférences" => "#preferences",
        "Habitudes" => "#habitudes",
        _ => "#objectifs",
    };

    /// <summary>La clé d'un fait : sans la date, les puces ni le tag, pour comparer.</summary>
    private static string KeyOf(string line)
    {
        string plain = Regex.Replace(line, @"^- \*\*\d{2}/\d{2}/\d{4}\*\* — ", "");
        plain = Regex.Replace(plain, @"\s#[a-z]+\s*$", "");
        return Fold(plain);
    }

    /// <summary>Les faits durables d'un message : des phrases entières, jamais inventées.</summary>
    private static List<(string Section, string Fact)> Facts(string question)
    {
        var found = new List<(string Section, string Fact)>();
        foreach (string raw in Regex.Split(question, @"(?<=[.!?;])\s+|\r?\n+"))
        {
            string sentence = raw.Trim().Trim('-', '–', '*', '"', '«', '»');
            // Une question n'est pas un fait, et une phrase vide ne dit rien.
            if (sentence.Length < 6 || sentence.Contains('?') || sentence.Length > 240)
            {
                continue;
            }
            string section = SectionFor(Fold(sentence));
            if (section.Length == 0)
            {
                continue;
            }
            found.Add((section, sentence.Length <= 180 ? sentence : sentence[..179] + "…"));
        }
        return found;
    }

    /// <summary>La section d'une phrase, d'après ce que l'élève y raconte.</summary>
    private static string SectionFor(string plain)
    {
        if (plain.Contains("je m'appelle") || plain.Contains("moi c'est") ||
            plain.Contains("mon prenom") || plain.Contains("j'habite") ||
            plain.Contains("je vis a") || plain.Contains("mon lycee") ||
            plain.Contains("mon college") || plain.Contains("ma classe") ||
            plain.Contains("je suis ne") || ClassLine.IsMatch(plain) || AgeLine.IsMatch(plain))
        {
            return "Identité";
        }
        if (plain.Contains("j'aime") || plain.Contains("je prefere") ||
            plain.Contains("j'adore") || plain.Contains("je deteste") ||
            plain.Contains("matiere preferee") || plain.Contains("ma passion") ||
            plain.Contains("je suis fort") || plain.Contains("je suis doue"))
        {
            return "Préférences";
        }
        if (plain.Contains("je galere") || plain.Contains("j'ai du mal") ||
            plain.Contains("j'ai un controle") || plain.Contains("j'ai un devoir") ||
            plain.Contains("controle de") || plain.Contains("objectif") ||
            plain.Contains("je veux") || plain.Contains("j'aimerais") ||
            plain.Contains("je dois") || plain.Contains("mon prof") ||
            plain.Contains("ma prof") || plain.Contains("je stresse") ||
            plain.Contains("je suis nul") || plain.Contains("je comprends pas") ||
            plain.Contains("je comprends rien") || plain.Contains("j'arrive pas") ||
            plain.Contains("besoin d'aide") || plain.Contains("j'ai peur"))
        {
            return "Points à retenir";
        }
        if (plain.Contains("je travaille") || plain.Contains("je revise") ||
            plain.Contains("je me couche") || plain.Contains("je me leve") ||
            plain.Contains("le soir") || plain.Contains("le matin") ||
            plain.Contains("le week-end") || plain.Contains("tous les jours") ||
            plain.Contains("chaque jour") || plain.Contains("je dors") ||
            plain.Contains("je fais du") || plain.Contains("je joue") ||
            plain.Contains("je lis") || plain.Contains("je regarde") ||
            plain.Contains("je mange") || plain.Contains("je prends le") ||
            plain.Contains("j'ai sport") || plain.Contains("j'ai entrainement"))
        {
            return "Habitudes";
        }
        return "";
    }
}
