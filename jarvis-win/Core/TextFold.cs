using System.Text;

namespace Jarvis.Core;

/// <summary>
/// Minuscules sans accents : « mathématiques », « MATHEMATIQUES » et
/// « mathematiques » se rejoignent.
/// Une seule implémentation pour tout le programme : Brain et ComputerTools en
/// avaient chacun une copie, et la seconde ne connaissait ni « á » ni « ã » —
/// deux réponses différentes à la même question selon le chemin de code.
/// </summary>
public static class TextFold
{
    public static string Fold(string text)
    {
        string lower = text.ToLowerInvariant();
        var plain = new StringBuilder(lower.Length);
        foreach (char letter in lower)
        {
            plain.Append(letter switch
            {
                'à' or 'â' or 'ä' or 'á' or 'ã' => 'a',
                'ç' => 'c',
                'é' or 'è' or 'ê' or 'ë' => 'e',
                'î' or 'ï' or 'í' => 'i',
                'ô' or 'ö' or 'ó' or 'õ' => 'o',
                'ù' or 'û' or 'ü' or 'ú' => 'u',
                'ÿ' => 'y',
                'œ' => 'o',
                _ => letter,
            });
        }
        return plain.ToString();
    }
}
