using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Jarvis.Ui;

/// <summary>
/// Rend le Markdown simple que le modèle écrit : titres, gras, italique, code,
/// listes, tableaux, citations. Construit des éléments WPF réels, donc le fil
/// montre de la mise en forme et non des astérisques.
/// </summary>
public static class Markdown
{
    /// <summary>
    /// L'échelle du texte des réponses, posée au démarrage depuis les
    /// réglages. Multiplier les tailles plutôt que les changer une à une garde
    /// les rapports entre titre, paragraphe et légende.
    /// </summary>
    public static double Scale { get; set; } = 1;

    private static T? Find<T>(string key) where T : class => Application.Current?.TryFindResource(key) as T;

    private static Brush Ink => Find<Brush>("Ink") ?? Brushes.Black;
    private static Brush Muted => Find<Brush>("Muted") ?? Brushes.Gray;
    private static Brush Line => Find<Brush>("Line") ?? Brushes.LightGray;
    private static Brush Surface => Find<Brush>("Surface") ?? Brushes.WhiteSmoke;
    private static Brush Marge => Find<Brush>("Marge") ?? Brushes.IndianRed;
    // Les réponses de Jarvis sont en Inter ; seuls les titres passent en Outfit.
    private static FontFamily Display => Find<FontFamily>("Display") ?? new FontFamily("Segoe UI Variable");
    private static FontFamily Interface => Find<FontFamily>("Ui") ?? new FontFamily("Segoe UI");

    // ---------- Rendu ----------

    public static UIElement Render(string text)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        if (string.IsNullOrWhiteSpace(text))
        {
            return panel;
        }

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var paragraph = new List<string>();

        void Flush()
        {
            if (paragraph.Count == 0)
            {
                return;
            }
            string joined = string.Join(" ", paragraph);
            paragraph.Clear();
            panel.Children.Add(Paragraph(joined));
        }

        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];
            string trimmed = line.Trim();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                Flush();
                var code = new StringBuilder();
                index++;
                while (index < lines.Length &&
                       !lines[index].TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    code.AppendLine(lines[index]);
                    index++;
                }
                panel.Children.Add(CodeBlock(code.ToString().TrimEnd()));
                continue;
            }

            if (trimmed.Length == 0)
            {
                Flush();
                continue;
            }

            if (IsRule(trimmed))
            {
                Flush();
                panel.Children.Add(Rule());
                continue;
            }

            if (IsTable(lines, index, out int columns))
            {
                Flush();
                index = AddTable(panel, lines, index, columns);
                continue;
            }

            int level = HeadingLevel(trimmed);
            if (level > 0)
            {
                Flush();
                panel.Children.Add(Heading(trimmed[level..].Trim(), level));
                continue;
            }

            if (trimmed.StartsWith('>'))
            {
                Flush();
                panel.Children.Add(Quote(trimmed[1..].Trim()));
                continue;
            }

            if (TryListItem(trimmed, out string marker, out string content))
            {
                Flush();
                panel.Children.Add(ListItem(marker, content));
                continue;
            }

            paragraph.Add(line.Trim());
        }

        Flush();
        return panel;
    }

    private static TextBlock BaseBlock(double size)
    {
        return new TextBlock
        {
            FontFamily = Display,
            FontSize = Math.Round(size * Scale, 1),
            LineHeight = Math.Round(size * Scale * 1.62, 1),
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Ink,
        };
    }

    private static TextBlock Paragraph(string text)
    {
        TextBlock block = BaseBlock(16);
        block.Margin = new Thickness(0, 0, 0, 9);
        AddInlines(block, text);
        return block;
    }

    private static TextBlock Heading(string text, int level)
    {
        TextBlock block = BaseBlock(level == 1 ? 20 : level == 2 ? 18 : 16.5);
        block.FontWeight = FontWeights.SemiBold;
        block.Margin = new Thickness(0, 7, 0, 6);
        AddInlines(block, text);
        return block;
    }

    private static Grid ListItem(string marker, string content)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var bullet = new TextBlock
        {
            Text = marker,
            FontFamily = Display,
            FontSize = Math.Round(15.5 * Scale, 1),
            Foreground = Muted,
            MinWidth = 18,
            Margin = new Thickness(4, 0, 6, 0),
        };
        TextBlock text = BaseBlock(16);
        AddInlines(text, content);

        Grid.SetColumn(bullet, 0);
        Grid.SetColumn(text, 1);
        grid.Children.Add(bullet);
        grid.Children.Add(text);
        return grid;
    }

    private static Border Quote(string text)
    {
        TextBlock block = BaseBlock(15.5);
        block.FontStyle = FontStyles.Italic;
        block.Foreground = Muted;
        AddInlines(block, text);
        return new Border
        {
            BorderBrush = Marge,
            BorderThickness = new Thickness(3, 0, 0, 0),
            Padding = new Thickness(11, 0, 0, 0),
            Margin = new Thickness(0, 2, 0, 10),
            Child = block,
        };
    }

    private static Border CodeBlock(string code)
    {
        var block = new TextBlock
        {
            Text = code,
            FontFamily = new FontFamily("Consolas"),
            FontSize = Math.Round(13 * Scale, 1),
            LineHeight = Math.Round(19 * Scale, 1),
            Foreground = Ink,
            TextWrapping = TextWrapping.Wrap,
        };
        return new Border
        {
            Background = Surface,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 2, 0, 10),
            Child = block,
        };
    }

    private static Border Rule() => new()
    {
        Height = 1,
        Background = Line,
        Margin = new Thickness(0, 6, 0, 10),
    };

    private static bool IsRule(string trimmed) =>
        trimmed.Length >= 3 && (trimmed.All(c => c == '-') || trimmed.All(c => c == '*') ||
                                trimmed.All(c => c == '_'));

    private static int HeadingLevel(string trimmed)
    {
        int level = 0;
        while (level < trimmed.Length && trimmed[level] == '#')
        {
            level++;
        }
        return level is > 0 and <= 6 && level < trimmed.Length && trimmed[level] == ' ' ? level : 0;
    }

    private static bool TryListItem(string line, out string marker, out string content)
    {
        marker = "";
        content = "";
        if (line.Length > 2 && line[0] is '-' or '*' or '+' or '•' && char.IsWhiteSpace(line[1]))
        {
            marker = "•";
            content = line[2..].Trim();
            return true;
        }
        int dot = line.IndexOfAny(['.', ')']);
        if (dot is > 0 and <= 3 && line[..dot].All(char.IsDigit) &&
            dot + 1 < line.Length && char.IsWhiteSpace(line[dot + 1]))
        {
            marker = line[..(dot + 1)];
            content = line[(dot + 1)..].Trim();
            return true;
        }
        return false;
    }

    // ---------- Tableaux ----------

    private static bool IsTable(string[] lines, int index, out int columns)
    {
        columns = 0;
        if (!lines[index].Contains('|') || index + 1 >= lines.Length)
        {
            return false;
        }
        string next = lines[index + 1].Trim();
        if (next.Length < 3 || !next.Contains('|') || !next.Contains('-'))
        {
            return false;
        }
        if (!next.All(c => c is '|' or '-' or ':' or ' ' or '\t'))
        {
            return false;
        }
        columns = Math.Max(1, SplitRow(lines[index]).Length);
        return true;
    }

    private static string[] SplitRow(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }
        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }
        return trimmed.Split('|').Select(cell => cell.Trim()).ToArray();
    }

    private static int AddTable(StackPanel panel, string[] lines, int start, int columns)
    {
        var rows = new List<string[]>();
        int index = start;
        while (index < lines.Length && lines[index].Contains('|'))
        {
            string trimmed = lines[index].Trim();
            index++;
            if (trimmed.All(c => c is '|' or '-' or ':' or ' ' or '\t'))
            {
                continue;
            }
            rows.Add(SplitRow(trimmed));
        }

        // Colonnes au contenu : un tableau de deux valeurs reste compact au lieu
        // de s'étirer sur toute la largeur du fil.
        var grid = new Grid
        {
            Margin = new Thickness(0, 2, 0, 10),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        for (int column = 0; column < columns; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }
        for (int row = 0; row < rows.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int row = 0; row < rows.Count; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                string value = column < rows[row].Length ? rows[row][column] : "";
                var text = new TextBlock
                {
                    FontFamily = Interface,
                    FontSize = Math.Round(13.5 * Scale, 1),
                    LineHeight = Math.Round(19 * Scale, 1),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Ink,
                };
                if (row == 0)
                {
                    text.FontWeight = FontWeights.SemiBold;
                }
                AddInlines(text, value);

                var cell = new Border
                {
                    BorderBrush = Line,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(7, 5, 7, 5),
                    Child = text,
                };
                if (row == 0)
                {
                    cell.Background = Surface;
                }
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }

        panel.Children.Add(grid);
        return index - 1;
    }

    // ---------- Mise en forme dans une ligne ----------

    private static void AddInlines(TextBlock block, string text)
    {
        int index = 0;
        var plain = new StringBuilder();

        void FlushPlain()
        {
            if (plain.Length == 0)
            {
                return;
            }
            block.Inlines.Add(new Run(plain.ToString()));
            plain.Clear();
        }

        while (index < text.Length)
        {
            char current = text[index];

            if (current == '[' && TryLink(text, index, out string label, out string url, out int afterLink))
            {
                FlushPlain();
                if (Uri.TryCreate(url, UriKind.Absolute, out Uri? target) &&
                    (target.Scheme == Uri.UriSchemeHttp || target.Scheme == Uri.UriSchemeHttps))
                {
                    var link = new Hyperlink(new Run(label)) { NavigateUri = target };
                    link.RequestNavigate += (_, args) =>
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo(args.Uri.AbsoluteUri) { UseShellExecute = true });
                        }
                        catch (Exception)
                        {
                            // Lien impossible à ouvrir : rien à faire de plus.
                        }
                        args.Handled = true;
                    };
                    block.Inlines.Add(link);
                }
                else
                {
                    block.Inlines.Add(new Run(label));
                }
                index = afterLink;
                continue;
            }

            if (current == '`' && TryDelimited(text, index, "`", out string code, out int afterCode))
            {
                FlushPlain();
                block.Inlines.Add(new Run(code)
                {
                    FontFamily = new FontFamily("Consolas"),
                    Background = Surface,
                });
                index = afterCode;
                continue;
            }

            if (current is '*' or '_' or '~' && index + 1 < text.Length && text[index + 1] == current)
            {
                string marker = new(text[index], 2);
                if (TryDelimited(text, index, marker, out string inner, out int afterBold))
                {
                    FlushPlain();
                    var run = new Run(inner) { FontWeight = FontWeights.SemiBold };
                    if (current == '~')
                    {
                        run.TextDecorations = TextDecorations.Strikethrough;
                        run.FontWeight = FontWeights.Normal;
                    }
                    block.Inlines.Add(run);
                    index = afterBold;
                    continue;
                }
            }

            if (current is '*' or '_' &&
                (current == '*' || index == 0 || !char.IsLetterOrDigit(text[index - 1])) &&
                TryDelimited(text, index, current.ToString(), out string italic, out int afterItalic))
            {
                FlushPlain();
                block.Inlines.Add(new Run(italic) { FontStyle = FontStyles.Italic });
                index = afterItalic;
                continue;
            }

            plain.Append(current);
            index++;
        }

        FlushPlain();
    }

    private static bool TryDelimited(string text, int start, string marker, out string inner, out int after)
    {
        inner = "";
        after = start;
        int content = start + marker.Length;
        int close = text.IndexOf(marker, content, StringComparison.Ordinal);
        if (close <= content)
        {
            return false;
        }
        inner = text[content..close];
        after = close + marker.Length;
        return true;
    }

    private static bool TryLink(string text, int start, out string label, out string url, out int after)
    {
        label = "";
        url = "";
        after = start;
        int close = text.IndexOf(']', start + 1);
        if (close < 0 || close + 1 >= text.Length || text[close + 1] != '(')
        {
            return false;
        }
        int end = text.IndexOf(')', close + 2);
        if (end < 0)
        {
            return false;
        }
        label = text[(start + 1)..close];
        url = text[(close + 2)..end].Trim();
        after = end + 1;
        return label.Length > 0 && url.Length > 0;
    }

}
