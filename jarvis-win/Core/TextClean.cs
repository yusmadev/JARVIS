using System.Text.RegularExpressions;

namespace Jarvis.Core;

/// <summary>
/// Le texte écrit par le modèle, débarrassé de sa syntaxe : pour les aperçus
/// (texte brut lisible) et pour la voix, qui ne doit jamais lire d'astérisque.
/// </summary>
public static class TextClean
{
    /// <summary>Le texte sans syntaxe Markdown, sans toucher au contenu.</summary>
    public static string Plain(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }
        string plain = text;
        plain = Regex.Replace(plain, @"!\[([^\]]*)\]\([^)]*\)", "$1");
        plain = Regex.Replace(plain, @"\[([^\]]*)\]\([^)]*\)", "$1");
        plain = Regex.Replace(plain, @"(\*\*|__)(.+?)\1", "$2");
        plain = Regex.Replace(plain, @"~~(.+?)~~", "$1");
        plain = Regex.Replace(plain, @"`([^`]*)`", "$1");
        plain = Regex.Replace(plain, @"^\s{0,3}#{1,6}\s*", "", RegexOptions.Multiline);
        plain = Regex.Replace(plain, @"^\s{0,3}>\s?", "", RegexOptions.Multiline);
        // Puces, numéros, lettres : le marqueur de liste ne doit jamais être lu
        // (« un », « a », « tiret »). Les lignes de séparation disparaissent.
        plain = Regex.Replace(plain, @"^\s*[-*+•–—-]\s+", "", RegexOptions.Multiline);
        plain = Regex.Replace(plain, @"^\s*(?:\(\d{1,2}\)|\d{1,2}[.)]|[a-zA-Z][.)])\s+", "", RegexOptions.Multiline);
        plain = Regex.Replace(plain, @"^\s*(?:[-*_=]{3,}|\|?[\s:|-]+\|[\s:|-]*)\s*$", "", RegexOptions.Multiline);
        plain = Regex.Replace(plain, @"^\s*>\s?", "", RegexOptions.Multiline);
        plain = plain.Replace('|', ' ').Replace("*", "").Replace("`", "");
        plain = Normalize(plain);
        plain = Regex.Replace(plain, @"[ \t]{2,}", " ");
        plain = Regex.Replace(plain, @"\n{3,}", "\n\n");
        return plain.Trim();
    }

    /// <summary>Les chiffres en exposant redeviennent des chiffres lisibles.</summary>
    private static string Superscripts(string text)
    {
        var value = new System.Text.StringBuilder(text.Length);
        foreach (char character in text)
        {
            value.Append(character switch
            {
                '⁰' => '0', '¹' => '1', '²' => '2', '³' => '3', '⁴' => '4',
                '⁵' => '5', '⁶' => '6', '⁷' => '7', '⁸' => '8', '⁹' => '9',
                _ => character,
            });
        }
        return value.ToString();
    }

    /// <summary>
    /// Les caractères invisibles qui abîmaient l'affichage et la voix : espaces
    /// insécables, espaces fines, largeurs nulles, trait d'union conditionnel,
    /// guillemets typographiques isolés.
    /// </summary>
    public static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }
        string clean = text;
        // Les espaces particulières deviennent une espace ordinaire ; les
        // caractères de largeur nulle disparaissent, sans couper un mot en deux.
        clean = Regex.Replace(clean, "[\u00A0\u2007\u2009\u200A\u202F\u3000]", " ");
        clean = Regex.Replace(clean, "[\u200B\u200C\u200D\uFEFF\u00AD]", "");
        clean = clean.Replace('\u2019', '\'').Replace('\u2018', '\'');
        clean = clean.Replace('\u201C', '"').Replace('\u201D', '"');
        clean = Regex.Replace(clean, @"[\u2013\u2014]", " - ");
        return clean;
    }

    /// <summary>
    /// Le texte tel qu'il doit être lu à voix haute : plus aucune syntaxe, plus
    /// d'emoji, et les adresses deviennent « le lien affiché à l'écran ».
    /// </summary>
    public static string ToSpeech(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return text;
        }
        string spoken = Regex.Replace(text, @"```[\s\S]*?```", " ");
        spoken = Plain(spoken);
        spoken = Regex.Replace(spoken, @"https?://\S+", " le lien affiché à l'écran ");
        spoken = Regex.Replace(spoken, @"<[^>]+>", " ");

        // Numéros de liste : « 1. » ou « 2) » seuls dans un morceau ne doivent
        // pas être lus (« un », « deux ») alors qu'ils restent affichés à l'écrit.
        spoken = Regex.Replace(spoken, @"^\s*\(?\d{1,2}\)?\s*[.)]?\s*$", "", RegexOptions.Multiline);
        spoken = Regex.Replace(spoken, @"^\s*(?:\(\d{1,2}\)|\d{1,2}[.)]|[a-zA-Z][.)])\s+", "", RegexOptions.Multiline);
        // Numéros de liste écrits au fil du texte (« : 1. Tracer ») : la voix
        // les lisait « un », « deux ». On ne garde que la consigne.
        spoken = Regex.Replace(spoken, @"\s\(?\d{1,2}\)\s+(?=[A-ZÀ-Ý])", " ");
        spoken = Regex.Replace(spoken, @"\s\d{1,2}[.)]\s+(?=[A-ZÀ-Ý])", " ");
        spoken = Regex.Replace(spoken, @"\s+-\s+", ", ");
        spoken = Regex.Replace(spoken, @"^\s*(?:[-*_=]{3,})\s*$", "", RegexOptions.Multiline);
        spoken = Regex.Replace(spoken, @"\[(?:\d{1,3})\]", "");

        // Symboles qui se prononçaient mal ou pas du tout.
        spoken = Regex.Replace(spoken, @"\b[nN]\s*°\s*(?=\d)", " numéro ");
        spoken = Regex.Replace(spoken, @"\s*°\s*[cC]\b", " degrés Celsius");
        spoken = Regex.Replace(spoken, @"([0-9])\s*°\s*", "$1 degrés ");
        spoken = Regex.Replace(spoken, @"\s*[×✕]\s*", " fois ");
        spoken = Regex.Replace(spoken, @"\s*÷\s*", " divisé par ");
        spoken = Regex.Replace(spoken, @"\s*≈\s*", " environ ");
        spoken = Regex.Replace(spoken, @"\s*±\s*", " plus ou moins ");
        spoken = Regex.Replace(spoken, @"\s*≤\s*", " inférieur ou égal à ");
        spoken = Regex.Replace(spoken, @"\s*≥\s*", " supérieur ou égal à ");
        spoken = Regex.Replace(spoken, @"\s*[→➔⇒]\s*", " vers ");
        spoken = Regex.Replace(spoken, @"\bmol\s*[·.]\s*L\s*[-⁻]?\s*[1¹](?!\w)", "mole par litre", RegexOptions.IgnoreCase);
        spoken = Regex.Replace(spoken, @"\s*[·•]\s*", " ");
        spoken = Regex.Replace(spoken, @"⁻([⁰¹²³⁴⁵⁶⁷⁸⁹]+)",
            match => " puissance moins " + Superscripts(match.Groups[1].Value));
        spoken = Regex.Replace(spoken, @"⁺([⁰¹²³⁴⁵⁶⁷⁸⁹]+)",
            match => " puissance " + Superscripts(match.Groups[1].Value));
        spoken = Regex.Replace(spoken, @"\s*²", " au carré");
        spoken = Regex.Replace(spoken, @"\s*³", " au cube");
        spoken = Regex.Replace(spoken, @"[⁰¹⁴⁵⁶⁷⁸⁹]", match => Superscripts(match.Value));
        spoken = Regex.Replace(spoken, @"[\u2190-\u21FF\u2600-\u27BF]", " ");
        spoken = Regex.Replace(spoken, @"[\uD800-\uDFFF]", "");
        spoken = Regex.Replace(spoken, @"[_~^\\{}=<>]", " ");
        // Une ligne = une courte pause : sans cela, les puces s'enchaînent en
        // une seule phrase interminable.
        spoken = Regex.Replace(spoken, @"\s*\n+\s*", ". ");
        spoken = Regex.Replace(spoken, @"([.!?;:])\s*\.", "$1");
        spoken = Regex.Replace(spoken, @"\s+", " ");
        return spoken.Trim();
    }
}
