using System.Text;

namespace Jarvis.Core;

/// <summary>Ce que vaut la réponse donnée à une fiche.</summary>
public enum QuizVerdict
{
    Correct,
    Partial,
    Wrong,
    Skipped,
}

/// <summary>La correction d'une réponse, telle qu'elle est dite et affichée.</summary>
public sealed record QuizFeedback(QuizVerdict Verdict, bool Known, string Message, string Expected);

/// <summary>
/// Le quiz oral : Jarvis tire les fiches du jour, pose la question, écoute la
/// réponse, la corrige et reprogramme la fiche. La comparaison est locale (elle
/// ne dépend d'aucun service) : on vérifie que les mots importants de la
/// réponse attendue sont présents, sans exiger la phrase exacte.
/// </summary>
public sealed class OralQuiz
{
    private static readonly string[] StopWords =
    [
        "le", "la", "les", "de", "des", "du", "un", "une", "l", "d", "qu", "que", "qui",
        "est", "sont", "etre", "ete", "a", "au", "aux", "et", "en", "dans", "pour", "sur",
        "avec", "ce", "cette", "ces", "il", "elle", "on", "nous", "vous", "ils", "elles",
        "se", "sa", "son", "ses", "leur", "leurs", "plus", "moins", "tres", "par", "pas",
        "ne", "n", "y", "s", "c", "comme", "mais", "ou", "donc", "car", "si", "tout",
        "tous", "toute", "toutes", "meme", "aussi", "alors", "ainsi", "fait", "faire",
    ];

    private static readonly string[] GiveUps =
    [
        "je ne sais pas", "sais pas", "aucune idee", "pas d idee", "je ne sais plus",
        "aucun souvenir", "je passe", "next",
    ];

    private readonly RevisionStore _store;

    public OralQuiz(RevisionStore store, string subject = "", int max = 10)
    {
        _store = store;
        string filter = Fold(subject ?? "");
        Cards = store.Due()
            .Where(card => filter.Length == 0 || Fold(card.Subject).Contains(filter, StringComparison.Ordinal))
            .Take(Math.Clamp(max, 1, 50))
            .ToList();
    }

    public IReadOnlyList<RevisionCard> Cards { get; }

    public int Index { get; private set; }

    public int Correct { get; private set; }

    public int Partial { get; private set; }

    public int Wrong { get; private set; }

    public bool HasCards => Cards.Count > 0;

    public bool Finished => Index >= Cards.Count;

    public RevisionCard? Current => Finished ? null : Cards[Index];

    /// <summary>La question à dire, avec sa place dans la série.</summary>
    public string Prompt => Current is null
        ? "Le quiz est terminé."
        : $"Question {Index + 1} sur {Cards.Count} : {Current.Question}";

    /// <summary>Corrige la réponse, reprogramme la fiche et passe à la suivante.</summary>
    public QuizFeedback Answer(string spoken)
    {
        RevisionCard card = Current ?? throw new InvalidOperationException("Le quiz est terminé.");
        string expected = card.Answer;
        QuizVerdict verdict = Judge(expected, spoken);
        bool known = verdict == QuizVerdict.Correct;
        _store.Grade(card, known);

        switch (verdict)
        {
            case QuizVerdict.Correct:
                Correct++;
                break;
            case QuizVerdict.Partial:
                Partial++;
                break;
            default:
                Wrong++;
                break;
        }

        Index++;
        return new QuizFeedback(verdict, known, Phrase(verdict, expected), expected);
    }

    /// <summary>« Je ne sais pas » : la fiche revient demain, comme une erreur.</summary>
    public QuizFeedback Skip()
    {
        return Answer("");
    }

    public string Summary()
    {
        if (!HasCards)
        {
            return "Aucune fiche à réviser aujourd'hui.";
        }
        var text = new StringBuilder(
            $"Quiz terminé : {Correct} bonne{(Correct > 1 ? "s" : "")} réponse{(Correct > 1 ? "s" : "")}");
        if (Partial > 0)
        {
            text.Append($", {Partial} presque juste{(Partial > 1 ? "s" : "")}");
        }
        if (Wrong > 0)
        {
            text.Append($", {Wrong} à revoir");
        }
        text.Append($" sur {Cards.Count} fiche{(Cards.Count > 1 ? "s" : "")}.");
        if (Wrong + Partial > 0)
        {
            text.Append(" Les fiches manquées reviennent demain.");
        }
        return text.ToString();
    }

    /// <summary>
    /// La correction locale : les termes porteurs de la réponse attendue
    /// (chiffres compris) doivent se retrouver dans ce que l'élève a dit.
    /// 70 % des termes suffisent pour « juste », 40 % pour « presque ».
    /// </summary>
    public static QuizVerdict Judge(string expected, string spoken)
    {
        string given = Fold(spoken);
        if (given.Length == 0 || GiveUps.Any(giveUp => given.Contains(giveUp, StringComparison.Ordinal)))
        {
            return QuizVerdict.Skipped;
        }

        List<string> terms = Terms(expected);
        if (terms.Count == 0)
        {
            // Réponse vide côté fiche : on ne peut pas corriger, on ne pénalise pas.
            return QuizVerdict.Partial;
        }

        int matched = terms.Count(term => Contains(given, term));
        double score = (double)matched / terms.Count;
        if (score >= 0.7)
        {
            return QuizVerdict.Correct;
        }
        return score >= 0.4 ? QuizVerdict.Partial : QuizVerdict.Wrong;
    }

    /// <summary>Les termes qui comptent : mots pleins et nombres.</summary>
    public static List<string> Terms(string text)
    {
        var terms = new List<string>();
        foreach (string word in Fold(text).Split(
                     [' ', '-', '_', '\'', '’', '.', ',', ':', ';', '!', '?', '(', ')', '/', '\n', '\t'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            bool number = word.All(char.IsDigit);
            if ((!number && word.Length < 3) || (!number && StopWords.Contains(word)))
            {
                continue;
            }
            if (!terms.Contains(word))
            {
                terms.Add(word);
            }
        }
        return terms;
    }

    /// <summary>
    /// Un terme est reconnu tel quel, ou par sa racine pour les mots longs :
    /// « chloroplastes » trouve « chloroplaste », « dérivables » « dérivable ».
    /// </summary>
    private static bool Contains(string haystack, string term)
    {
        if (haystack.Contains(term, StringComparison.Ordinal))
        {
            return true;
        }
        return term.Length >= 6 && haystack.Contains(term[..5], StringComparison.Ordinal);
    }

    private static string Phrase(QuizVerdict verdict, string expected) => verdict switch
    {
        QuizVerdict.Correct => "C'est ça.",
        QuizVerdict.Partial => $"Presque. La réponse complète : « {expected} ».",
        QuizVerdict.Wrong => $"Ce n'est pas ça. La réponse était : « {expected} ».",
        _ => $"Pas de réponse. La réponse était : « {expected} ».",
    };

    /// <summary>Comparaison sans casse ni accents, ponctuation réduite à des espaces.</summary>
    private static string Fold(string text)
    {
        string folded = (text ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var clean = new StringBuilder(folded.Length);
        foreach (char letter in folded)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(letter) ==
                System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                continue;
            }
            clean.Append(char.IsLetterOrDigit(letter) ? letter : ' ');
        }
        return string.Join(' ', clean.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
