using System.Text;
using System.Text.RegularExpressions;
using Jarvis.Core.Ent;

namespace Jarvis.Core;

/// <summary>
/// Les faits scolaires réels (ENT + Moodle) que le modèle reçoit quand la
/// question porte sur les devoirs, les cours ou les échéances. Sans ça, il ne
/// pouvait que répondre qu'il n'avait pas accès au bureau numérique.
/// </summary>
public sealed class SchoolContext(EntService ent, MoodleClient moodle)
{
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "devoir", "devoirs", "dm", "dns", "exercice", "exercices", "controle", "controles",
        "interro", "interrogation", "evaluation", "evaluations", "rendre", "rendu", "emploi",
        "agenda", "planning", "cours", "semaine", "demain", "lundi", "mardi", "mercredi",
        "jeudi", "vendredi", "samedi", "dimanche", "moodle", "quiz", "revision", "revisions",
        "reviser", "travail", "lecon", "lecons", "echeance", "echeances", "date", "limite",
    };

    /// <summary>
    /// La question demande-t-elle des données de l'école ?
    /// Les accents sont retirés avant la comparaison : « mon contrôle », court,
    /// ne déclenchait plus l'outil depuis que le « ? » et la longueur ne sont
    /// plus des déclencheurs, parce que « contrôle » ne ressemblait pas à la
    /// liste écrite sans accent.
    /// </summary>
    public static bool Wants(string text)
    {
        string plain = TextFold.Fold(text);
        if (plain.Contains("emploi du temps", StringComparison.Ordinal) ||
            plain.Contains("a faire", StringComparison.Ordinal))
        {
            return true;
        }
        foreach (string word in Regex.Split(plain, "[^a-z0-9]+"))
        {
            if (word.Length > 0 && Keywords.Contains(word))
            {
                return true;
            }
        }
        return false;
    }

    public async Task<string> BuildAsync(string question, CancellationToken token = default)
    {
        if (!ent.Connected)
        {
            throw new EntAuthException(
                "Je ne suis pas connecté à ton ENT, donc je ne peux pas lire tes devoirs. " +
                "Va dans Réglages → Mon ENT → Se connecter.");
        }

        var lines = new List<string>();
        string name = ent.StudentName;
        lines.Add($"Date : {DateTime.Now:dddd d MMMM yyyy}" + (name.Length > 0 ? $" ; élève : {name}" : "") + ".");

        IReadOnlyList<EntDay> week = await ent.WeekAsync(DateTime.Today, token: token);
        lines.Add("Emploi du temps de la semaine :");
        if (week.Count == 0)
        {
            lines.Add("- aucun cours publié.");
        }
        foreach (EntDay day in week)
        {
            var lessons = new List<string>();
            foreach (EntLesson lesson in day.Lessons.Take(12))
            {
                string time = lesson.Start is null ? "" : lesson.Start.Value.ToString("HH:mm") + " ";
                lessons.Add(time + lesson.Subject + (lesson.Canceled ? " (annulé)" : ""));
            }
            lines.Add($"- {day.Date:ddd dd/MM} : " + (lessons.Count == 0 ? "—" : string.Join(" | ", lessons)));
        }

        IReadOnlyList<EntHomework> homework = await ent.HomeworkAsync(21, token: token);
        lines.Add($"Devoirs à rendre ({homework.Count}) :");
        if (homework.Count == 0)
        {
            lines.Add("- aucun devoir à venir.");
        }
        foreach (EntHomework item in homework.Take(20))
        {
            string due = item.Due is null ? "sans date" : item.Due.Value.ToString("ddd dd/MM");
            // Les adresses des consignes ne se lisent pas à voix haute et
            // gonflent le prompt : on garde la consigne elle-même.
            string detail = Regex.Replace(item.Text, @"https?://\S+", "[lien]").Trim();
            if (detail.Length > 220)
            {
                detail = detail[..217] + "…";
            }
            lines.Add($"- {due} — {item.Subject} : {item.Title}" + (detail.Length > 0 ? $" ({detail})" : ""));
        }

        if (moodle.Configured)
        {
            try
            {
                IReadOnlyList<MoodleTask> tasks = await moodle.UpcomingAsync(21, token);
                lines.Add($"Moodle — échéances à venir ({tasks.Count}) :");
                if (tasks.Count == 0)
                {
                    lines.Add("- rien de prévu.");
                }
                foreach (MoodleTask task in tasks.Take(15))
                {
                    string due = task.Due is null ? "sans date" : task.Due.Value.ToString("ddd dd/MM HH:mm");
                    lines.Add($"- {due} — {task.Course} : {task.Name}" +
                              (task.Kind.Length > 0 ? $" [{task.Kind}]" : ""));
                }
            }
            catch (Exception ex)
            {
                lines.Add("Moodle : lecture impossible (" + ex.Message + ").");
            }
        }
        else
        {
            lines.Add("Moodle : aucun accès enregistré (Réglages → Moodle).");
        }

        return string.Join("\n", lines);
    }
}
