using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

/// <summary>
/// Le texte d'un PDF, sans bibliothèque externe : on décompresse les flux
/// (FlateDecode), puis on lit les chaînes des opérateurs de texte (Tj, TJ, ', ")
/// et les sauts de ligne (Td, TD, T*, ET). Un PDF scanné n'a pas de texte :
/// l'erreur renvoie vers la photo, que l'OCR lit.
/// </summary>
public static class PdfText
{
    /// <summary>Une chaîne littérale entre parenthèses, une chaîne hexadécimale, ou un opérateur de texte.</summary>
    private static readonly Regex Tokens = new(
        @"\((?:\\.|[^\\()])*\)|<[0-9A-Fa-f\s]+>|T[jJ]|T[dD]|T\*|ET|BT|'|""",
        RegexOptions.Compiled);

    private static readonly Regex Spaces = new(@"[ \t]{2,}", RegexOptions.Compiled);

    private static readonly Regex EmptyLines = new(@"\n{3,}", RegexOptions.Compiled);

    public static string Extract(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        string latin = Encoding.Latin1.GetString(bytes);
        var pages = new List<string>();
        int index = 0;
        while (true)
        {
            index = latin.IndexOf("stream", index, StringComparison.Ordinal);
            if (index < 0)
            {
                break;
            }
            int start = index + "stream".Length;
            if (start < latin.Length && latin[start] == '\r')
            {
                start++;
            }
            if (start < latin.Length && latin[start] == '\n')
            {
                start++;
            }
            int end = latin.IndexOf("endstream", start, StringComparison.Ordinal);
            if (end < 0 || end <= start)
            {
                break;
            }
            index = end + "endstream".Length;
            int rawEnd = end;
            while (rawEnd > start && bytes[rawEnd - 1] is (byte)'\n' or (byte)'\r' or (byte)' ')
            {
                rawEnd--;
            }
            string content = Decompress(bytes[start..rawEnd]);
            if (!LooksLikeContent(content))
            {
                continue;
            }
            // Une page sans texte garde sa place : le numéro cité reste celui du PDF.
            pages.Add(Clean(ContentText(content)));
        }

        while (pages.Count > 0 && pages[^1].Length == 0)
        {
            pages.RemoveAt(pages.Count - 1);
        }
        string result = string.Join('\f', pages);
        if (result.Trim('\f', ' ', '\n', '\r').Length == 0)
        {
            throw new InvalidOperationException(
                "Ce PDF ne contient pas de texte lisible : c'est probablement un scan. "
                + "Dépose une photo de la page, l'OCR la lira.");
        }
        return result;
    }

    /// <summary>Un flux de contenu, pas une image : il porte des opérateurs de texte ou de dessin.</summary>
    private static bool LooksLikeContent(string content) =>
        content.Contains("BT", StringComparison.Ordinal) ||
        content.Contains("Tf", StringComparison.Ordinal) ||
        content.Contains(" Do", StringComparison.Ordinal) ||
        content.Contains("TJ", StringComparison.Ordinal) ||
        content.Contains("Tj", StringComparison.Ordinal);

    /// <summary>Le flux est presque toujours compressé en zlib ; sinon on tente le texte brut.</summary>
    private static string Decompress(byte[] raw)
    {
        try
        {
            using var input = new MemoryStream(raw);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            return Encoding.Latin1.GetString(output.ToArray());
        }
        catch (InvalidDataException)
        {
            // Pas du zlib : un flux non compressé, ou une image.
        }
        string plain = Encoding.Latin1.GetString(raw);
        return plain.Contains("BT", StringComparison.Ordinal) ? plain : "";
    }

    private static string ContentText(string content)
    {
        var builder = new StringBuilder();
        var pending = new List<string>();
        foreach (Match match in Tokens.Matches(content))
        {
            string token = match.Value;
            if (token[0] == '(')
            {
                pending.Add(Literal(token[1..^1]));
            }
            else if (token[0] == '<')
            {
                pending.Add(Hex(token[1..^1]));
            }
            else if (token is "Tj" or "TJ" or "'" or "\"")
            {
                if (pending.Count > 0)
                {
                    builder.Append(string.Concat(pending));
                    pending.Clear();
                }
                builder.Append(' ');
            }
            else if (token is "Td" or "TD" or "T*" or "ET")
            {
                if (pending.Count > 0)
                {
                    builder.Append(string.Concat(pending));
                    pending.Clear();
                }
                builder.Append('\n');
            }
        }
        if (pending.Count > 0)
        {
            builder.Append(string.Concat(pending));
        }
        return builder.ToString();
    }

    /// <summary>Une chaîne littérale PDF : échappements et codes octaux.</summary>
    private static string Literal(string value)
    {
        var text = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char current = value[i];
            if (current != '\\' || i + 1 >= value.Length)
            {
                text.Append(current);
                continue;
            }
            char next = value[++i];
            switch (next)
            {
                case 'n':
                    text.Append('\n');
                    break;
                case 'r':
                    text.Append('\r');
                    break;
                case 't':
                    text.Append('\t');
                    break;
                case 'b':
                    text.Append('\b');
                    break;
                case 'f':
                    text.Append('\f');
                    break;
                case '(':
                case ')':
                case '\\':
                    text.Append(next);
                    break;
                case '\r':
                    if (i + 1 < value.Length && value[i + 1] == '\n')
                    {
                        i++;
                    }
                    break;
                case '\n':
                    break;
                default:
                    if (next is >= '0' and <= '7')
                    {
                        int code = next - '0';
                        int digits = 1;
                        while (digits < 3 && i + 1 < value.Length && value[i + 1] is >= '0' and <= '7')
                        {
                            code = code * 8 + (value[++i] - '0');
                            digits++;
                        }
                        text.Append((char)code);
                    }
                    else
                    {
                        text.Append(next);
                    }
                    break;
            }
        }
        return text.ToString();
    }

    /// <summary>Une chaîne hexadécimale : UTF-16BE si elle commence par FEFF, sinon un octet par caractère.</summary>
    private static string Hex(string value)
    {
        string digits = value.Replace(" ", "").Replace("\n", "").Replace("\r", "").Replace("\t", "");
        if (digits.Length % 2 == 1)
        {
            digits += "0";
        }
        var bytes = new byte[digits.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
        {
            if (!byte.TryParse(digits.AsSpan(i * 2, 2), System.Globalization.NumberStyles.HexNumber, null,
                    out bytes[i]))
            {
                return "";
            }
        }
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }
        return Encoding.Latin1.GetString(bytes);
    }

    private static string Clean(string text)
    {
        var text2 = new StringBuilder(text.Length);
        foreach (char letter in text)
        {
            text2.Append(char.IsControl(letter) && letter != '\n' && letter != '\t' ? ' ' : letter);
        }
        string plain = Spaces.Replace(text2.ToString().Replace("\r\n", "\n").Replace('\r', '\n'), " ");
        return EmptyLines.Replace(plain, "\n\n").Trim();
    }
}
