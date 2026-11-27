using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jarvis.Core.Ent;

namespace Jarvis.Core;

/// <summary>
/// Les outils que Jarvis peut appeler lui-même : emploi du temps, devoirs,
/// Moodle, notes. Le modèle voit leur description et décide quand s'en servir,
/// au lieu de recevoir des données devinées à partir de mots-clés.
/// </summary>
public sealed class ToolBox(EntService ent, MoodleClient moodle, Brain brain, AppConfig config,
    Skills? skills = null, McpHost? mcp = null)
{
    private static readonly HashSet<string> ComputerNames = new(StringComparer.Ordinal)
    {
        "lancer_application", "fermer_application", "ouvrir_fichier", "chercher_fichiers",
        "lire_fichier", "ecrire_fichier", "presse_papiers", "fenetres", "capture_ecran",
        "cliquer_texte", "cliquer", "taper_texte", "appuyer_touches", "executer_commande",
        "alimenter",
    };

    /// <summary>La liste d'outils envoyée au modèle, sans le contrôle si l'élève l'a coupé.</summary>
    public static string SchemaFor(bool computer)
    {
        if (computer)
        {
            return Schema;
        }
        JsonNode? root = JsonNode.Parse(Schema);
        if (root is JsonArray tools)
        {
            for (int index = tools.Count - 1; index >= 0; index--)
            {
                if (tools[index]?["function"]?["name"]?.GetValue<string>() is string name &&
                    ComputerNames.Contains(name))
                {
                    tools.RemoveAt(index);
                }
            }
        }
        return root?.ToJsonString() ?? Schema;
    }

    /// <summary>Les outils envoyés au modèle : les nôtres, plus ceux des connecteurs MCP branchés.</summary>
    public string ToolsSchema(bool computer)
    {
        // Un connecteur MCP agit sur l'ordinateur comme les autres outils :
        // contrôle coupé, il disparaît du schéma avec eux.
        if (!computer || mcp is null || mcp.Tools.Count == 0)
        {
            return SchemaFor(computer);
        }
        JsonArray all = JsonNode.Parse(SchemaFor(computer)) as JsonArray ?? [];
        foreach (McpHost.McpTool tool in mcp.Tools)
        {
            JsonNode? parameters = null;
            try
            {
                parameters = JsonNode.Parse(tool.ParametersJson);
            }
            catch (JsonException)
            {
                // Schéma illisible : on demande un objet vide plutôt que de perdre l'outil.
            }
            all.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.ToolName,
                    ["description"] = $"[{tool.Server}] {tool.Description}",
                    ["parameters"] = parameters ?? new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject(),
                        ["required"] = new JsonArray(),
                    },
                },
            });
        }
        return all.ToJsonString();
    }

    /// <summary>Description JSON des outils, au format attendu par les API compatibles OpenAI.</summary>
    /// <summary>
    /// Description JSON des outils, au format attendu par les API compatibles
    /// OpenAI. Elle vit dans <c>Core/tools.schema.json</c> : modifiable sans
    /// toucher au C#, et validable comme n'importe quel JSON.
    /// </summary>
    public static string Schema { get; } = LoadSchema();

    private static string LoadSchema()
    {
        using Stream? stream = typeof(ToolBox).Assembly
            .GetManifestResourceStream("Jarvis.Core.tools.schema.json");
        if (stream is null)
        {
            // Jamais en pratique : la ressource est embarquée à la compilation.
            return "[]";
        }
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Exécute un outil et renvoie un texte court, lisible par le modèle.</summary>
    public async Task<string> RunAsync(string name, string argumentsJson, CancellationToken token = default)
    {
        if (!config.Control.Enabled &&
            (ComputerNames.Contains(name) || name.StartsWith("mcp_", StringComparison.Ordinal)))
        {
            return "Le contrôle de l'ordinateur est désactivé dans les Réglages (section Ordinateur) : " +
                   "les connecteurs MCP sont coupés eux aussi.";
        }
        try
        {
            using JsonDocument? args = string.IsNullOrWhiteSpace(argumentsJson)
                ? null
                : JsonDocument.Parse(argumentsJson);
            JsonElement root = args?.RootElement ?? default;

            return name switch
            {
                "emploi_du_temps" => await ScheduleAsync(Text(root, "date"), token),
                "devoirs_ent" => await HomeworkAsync(Number(root, "jours", 21), token),
                "devoir_fait" => await MarkHomeworkAsync(Text(root, "devoir"), Bool(root, "fait", true), token),
                "moodle_echeances" => await MoodleTasksAsync(Number(root, "jours", 30), token),
                "moodle_cours" => await MoodleCoursesAsync(token),
                "notes_personnelles" => Notes(root),
                "competences" => SkillsText(),
                "lire_competence" => ReadSkill(Text(root, "nom")),
                "lancer_application" => ComputerTools.Launch(Text(root, "nom")),
                "fermer_application" => ComputerTools.Close(Text(root, "nom")),
                "ouvrir_fichier" => ComputerTools.Open(Text(root, "chemin")),
                "chercher_fichiers" => ComputerTools.Search(Text(root, "motif"), Text(root, "dossier")),
                "lire_fichier" => ComputerTools.Read(Text(root, "chemin")),
                "ecrire_fichier" => ComputerTools.Write(Text(root, "chemin"), Text(root, "contenu")),
                "presse_papiers" => ComputerTools.Clipboard(Text(root, "action"), Text(root, "texte")),
                "fenetres" => ComputerTools.ListWindows(),
                "capture_ecran" => await ComputerTools.CaptureAsync(),
                "cliquer_texte" => ComputerTools.Click(Text(root, "texte")),
                "cliquer" => ComputerTools.ClickAt(Number(root, "x", -1), Number(root, "y", -1),
                    Text(root, "bouton")),
                "taper_texte" => ComputerTools.Type(Text(root, "texte")),
                "appuyer_touches" => ComputerTools.Keys(Text(root, "touches")),
                "executer_commande" => await ComputerTools.CommandAsync(Text(root, "commande"), token),
                "alimenter" => ComputerTools.Power(Text(root, "action")),
                "tableau" => BoardReader.ShowBoard(root),
                _ when name.StartsWith("mcp_", StringComparison.Ordinal) => mcp is null
                    ? "Aucun connecteur MCP n'est branché (Réglages → Compétences et connecteurs)."
                    : await mcp.CallAsync(name, argumentsJson, token),
                _ => "Outil inconnu : " + name + ".",
            };
        }
        catch (EntAuthException ex)
        {
            // Un refus d'écriture ou une panne doit remonter tel quel : dire
            // « reconnecte-toi » alors que la session est valide tromperait l'élève.
            return ex.Message.Contains("Connecte-toi", StringComparison.OrdinalIgnoreCase) ||
                   ex.Message.Contains("connecté", StringComparison.OrdinalIgnoreCase)
                ? "L'ENT n'est pas connecté. Demande à l'élève de se connecter dans Réglages → Mon ENT."
                : ex.Message;
        }
        catch (Exception ex)
        {
            return "Erreur de l'outil " + name + " : " + ex.Message;
        }
    }

    private async Task<string> ScheduleAsync(string date, CancellationToken token)
    {
        DateTime day = DateTime.TryParse(date, out DateTime parsed) ? parsed.Date : DateTime.Today;
        IReadOnlyList<EntDay> week = await ent.WeekAsync(day, token: token);
        var text = new StringBuilder();
        text.AppendLine($"Emploi du temps de la semaine du {day:dd/MM/yyyy} :");
        foreach (EntDay item in week)
        {
            text.Append("- " + item.Date.ToString("dddd dd/MM") + " : ");
            var lessons = item.Lessons.Select(lesson =>
                (lesson.Start is null ? "" : lesson.Start.Value.ToString("HH:mm") + " ") +
                lesson.Subject +
                (lesson.Room.Length > 0 ? " (" + lesson.Room + ")" : "") +
                (lesson.Canceled ? " [annulé]" : "")).ToArray();
            text.AppendLine(lessons.Length == 0 ? "aucun cours" : string.Join(" | ", lessons));
        }
        return Limit(text.ToString());
    }

    private async Task<string> HomeworkAsync(int days, CancellationToken token)
    {
        IReadOnlyList<EntHomework> work = await ent.HomeworkAsync(Math.Clamp(days, 1, 60), token: token);
        var text = new StringBuilder();
        text.AppendLine($"Devoirs de l'ENT ({work.Count}) :");
        foreach (EntHomework item in work)
        {
            string due = item.Due is null ? "sans date" : item.Due.Value.ToString("ddd dd/MM");
            string detail = System.Text.RegularExpressions.Regex
                .Replace(item.Text, @"https?://\S+", "").Trim();
            text.AppendLine($"- {due} — {item.Subject} : {item.Title}" +
                            (detail.Length > 0 ? " (" + detail[..Math.Min(detail.Length, 200)] + ")" : ""));
        }
        return Limit(text.ToString());
    }

    /// <summary>
    /// « J'ai fait le devoir de maths » : on retrouve le devoir par identifiant,
    /// titre ou matière, puis on coche la case dans Mon Bureau Numérique.
    /// </summary>
    private async Task<string> MarkHomeworkAsync(string query, bool done, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return "Précise le devoir : son titre ou sa matière.";
        }

        IReadOnlyList<EntHomework> items = await ent.HomeworkAsync(60, force: true, token: token);
        if (items.Count == 0)
        {
            return "Le cahier de textes de l'ENT est vide : il n'y a aucun devoir à cocher.";
        }

        EntHomework? match = MatchHomework(items, query);

        if (match is null)
        {
            string list = string.Join(" · ", items.Take(6)
                .Select(item => $"{item.Subject} — {item.Title}"));
            return $"Je ne trouve pas « {query} » dans le cahier de textes. Devoirs en cours : {list}.";
        }

        await ent.SetHomeworkDoneAsync(match.Id, done, token);
        return $"C'est noté dans Mon Bureau Numérique : « {match.Title} » ({match.Subject}) est " +
               (done ? "marqué fait." : "remis à faire.");
    }

    /// <summary>
    /// Retrouve le devoir dont parle l'élève. « maths » doit trouver
    /// « Mathématiques », « histoire geo » « Histoire-Géographie » : on compare
    /// des racines de mots (4 lettres) plutôt que des chaînes entières.
    /// Priorité au titre exact, puis à la matière, puis au meilleur recouvrement.
    /// </summary>
    public static EntHomework? MatchHomework(IReadOnlyList<EntHomework> items, string query)
    {
        if (items.Count == 0 || string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        string needle = Fold(query);
        EntHomework? exact = items.FirstOrDefault(item => item.Id == query)
            ?? items.FirstOrDefault(item => Fold(item.Title) == needle)
            ?? items.FirstOrDefault(item => Fold(item.Subject).Equals(needle, StringComparison.Ordinal))
            // « pc » ne doit pas s'arrêter sur « Apporter les PC » : une
            // recherche par sous-chaîne n'est fiable qu'à partir de 4 lettres.
            ?? (needle.Length >= 4
                ? items.FirstOrDefault(item =>
                    Fold(item.Title).Contains(needle, StringComparison.Ordinal))
                : null);
        if (exact is not null)
        {
            return exact;
        }

        HashSet<string> wanted = Stems(query);
        if (wanted.Count == 0)
        {
            return null;
        }

        return items
            .Select(item => (Item: item, Score: ScoreHomework(item, wanted)))
            .Where(candidate => candidate.Score > 0)
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.Item.Due ?? DateTimeOffset.MaxValue)
            .Select(candidate => candidate.Item)
            .FirstOrDefault();
    }

    private static int ScoreHomework(EntHomework item, HashSet<string> wanted)
    {
        HashSet<string> subject = Stems(item.Subject);
        HashSet<string> title = Stems(item.Title);
        int score = 0;

        // « svt » doit trouver « Sciences Vie & Terre », « pc » « Physique-Chimie » :
        // les sigles sont les initiales des mots de la matière.
        string initials = Initials(item.Subject);
        if (initials.Length >= 2 && wanted.Contains(initials))
        {
            score += 6;
        }

        foreach (string stem in wanted)
        {
            // La matière pèse plus lourd que le titre : « maths » désigne la
            // matière même si le titre parle d'exercices.
            if (subject.Contains(stem))
            {
                score += 4;
            }
            else if (title.Contains(stem))
            {
                score += 2;
            }
        }
        return score;
    }

    /// <summary>Sigle d'une matière : « Sciences Vie & Terre » → « svt ».</summary>
    private static string Initials(string text)
    {
        var letters = new StringBuilder();
        foreach (string word in Fold(text).Split(
                     [' ', '-', '_', '&', '\'', '’', '.', ',', '/', '(', ')'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (word is "de" or "du" or "des" or "la" or "le" or "les" or "et" or "a")
            {
                continue;
            }
            if (char.IsLetterOrDigit(word[0]))
            {
                letters.Append(word[0]);
            }
        }
        return letters.ToString();
    }

    /// <summary>Racines des mots utiles : « mathématiques » et « maths » → « math ».</summary>
    private static HashSet<string> Stems(string text)
    {
        string[] stop =
        [
            "le", "la", "les", "de", "des", "du", "un", "une", "mon", "ma", "mes",
            "pour", "sur", "en", "et", "au", "aux", "dans", "avec", "ce", "cette",
            "fait", "faire", "devoir", "devoirs", "exercice", "exercices", "cours",
            "lecon", "rendre", "rendu", "est", "ai", "j", "il", "elle", "a", "as",
        ];
        var stems = new HashSet<string>(StringComparer.Ordinal);
        foreach (string word in Fold(text).Split(
                     [' ', '-', '_', '\'', '’', '.', ',', ':', ';', '!', '?', '(', ')', '/'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Length < 2 || stop.Contains(word))
            {
                continue;
            }
            stems.Add(word.Length <= 4 ? word : word[..4]);
        }
        return stems;
    }

    /// <summary>Comparaison sans casse ni accents : « theorie » trouve « Théorie ».</summary>
    private static string Fold(string text)
    {
        string plain = (text ?? "").Trim().ToLowerInvariant();
        string folded = plain.Normalize(System.Text.NormalizationForm.FormD);
        var clean = new StringBuilder(folded.Length);
        foreach (char letter in folded)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(letter) !=
                System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                clean.Append(letter);
            }
        }
        return clean.ToString();
    }

    private async Task<string> MoodleTasksAsync(int days, CancellationToken token)
    {
        if (!moodle.Configured)
        {
            return "Aucun accès Moodle enregistré (Réglages → Moodle).";
        }
        IReadOnlyList<MoodleTask> tasks = await moodle.UpcomingAsync(Math.Clamp(days, 1, 60), token);
        var text = new StringBuilder();
        text.AppendLine($"Échéances Moodle ({tasks.Count}) :");
        foreach (MoodleTask task in tasks)
        {
            string due = task.Due is null ? "sans date" : task.Due.Value.ToString("ddd dd/MM HH:mm");
            text.AppendLine($"- {due} — {task.Course} : {task.Name}" +
                            (task.Kind.Length > 0 ? " [" + task.Kind + "]" : ""));
        }
        return Limit(text.ToString());
    }

    private async Task<string> MoodleCoursesAsync(CancellationToken token)
    {
        if (!moodle.Configured)
        {
            return "Aucun accès Moodle enregistré (Réglages → Moodle).";
        }
        IReadOnlyList<MoodleCourse> courses = await moodle.CoursesAsync(token);
        return Limit(courses.Count == 0
            ? "Aucun cours Moodle visible."
            : "Cours Moodle : " + string.Join(" · ", courses.Select(course => course.Name)));
    }

    private string SkillsText() => skills?.Describe() ??
        "Aucune compétence installée : le dossier skills de Jarvis est vide.";

    private string ReadSkill(string name) => skills is null
        ? "Les compétences ne sont pas chargées."
        : skills.Read(name);

    private string Notes(JsonElement args)
    {
        string query = Text(args, "recherche");
        if (query.Length == 0)
        {
            return "Précise les mots à chercher dans les notes.";
        }
        string found = brain.Recall(query);
        return found.Length == 0 ? "Rien trouvé dans les notes pour « " + query + " »." : Limit(found);
    }

    internal static string Text(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String
            ? (value.GetString() ?? "").Trim()
            : "";

    internal static double Double(JsonElement root, string name, double fallback) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number)
            ? number
            : fallback;

    internal static bool Bool(JsonElement root, string name, bool fallback) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value)
            ? value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => fallback,
            }
            : fallback;

    internal static int Number(JsonElement root, string name, int fallback) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
            ? number
            : fallback;

    internal static string Limit(string text) => text.Length <= 3500 ? text : text[..3499] + "…";
}
