using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Les compétences et les connecteurs, dans une seule liste fouillable : une
/// tuile colorée, le nom, ce que ça fait, et l'état sur la droite. Les
/// compétences viennent du dossier Markdown, les connecteurs de mcp.json.
/// </summary>
internal sealed class PluginsSection(SettingsPage page, SettingsContext context)
{
    private enum Filter
    {
        All,
        Connectors,
        Skills,
    }

    private Filter _filter = Filter.All;
    private bool _wired;

    public void Bind()
    {
        Build();

        if (_wired)
        {
            return;
        }
        _wired = true;
        page.PluginsSearch.TextChanged += (_, _) => Build();
    }

    /// <summary>« all », « connectors » ou « skills », depuis les segments.</summary>
    public void Show(string filter)
    {
        _filter = filter switch
        {
            "connectors" => Filter.Connectors,
            "skills" => Filter.Skills,
            _ => Filter.All,
        };
        Build();
    }

    private void Build()
    {
        page.PluginsHost.Children.Clear();

        var skills = new Skills();
        var mcp = McpSettings.Load();
        string query = (page.PluginsSearch.Text ?? "").Trim();

        int connectors = mcp.Serveurs.Count;
        int skillsCount = skills.All.Count;
        page.PluginsCount.Text = connectors + skillsCount == 0
            ? "Aucun connecteur ni compétence pour l'instant."
            : $"{connectors} connecteur{(connectors > 1 ? "s" : "")} · "
              + $"{skillsCount} compétence{(skillsCount > 1 ? "s" : "")}";

        int shown = 0;
        if (_filter != Filter.Skills)
        {
            foreach (McpServerSettings server in mcp.Serveurs)
            {
                if (!Matches(query, server.Nom, server.Commande))
                {
                    continue;
                }
                page.PluginsHost.Children.Add(Row(
                    server.Nom,
                    string.IsNullOrWhiteSpace(server.Commande)
                        ? "Connecteur MCP"
                        : "Connecteur · " + Path.GetFileNameWithoutExtension(server.Commande),
                    server.Active ? "Actif" : "Coupé",
                    server.Active,
                    tile: 0x5B, icon: "M"));
                shown++;
            }
        }

        if (_filter != Filter.Connectors)
        {
            foreach (Skill skill in skills.All)
            {
                if (!Matches(query, skill.Name, skill.Description))
                {
                    continue;
                }
                page.PluginsHost.Children.Add(Row(
                    skill.Name,
                    string.IsNullOrWhiteSpace(skill.Description) ? "Compétence" : skill.Description,
                    "Compétence",
                    true,
                    tile: 0x2A, icon: "C"));
                shown++;
            }
        }

        if (shown == 0)
        {
            var empty = new TextBlock
            {
                Text = query.Length == 0
                    ? "Rien ici pour l'instant : ajoute une compétence ou déclare un serveur MCP."
                    : $"Aucun résultat pour « {query} ».",
                FontSize = 12.5,
                Margin = new Thickness(8, 12, 8, 12),
                TextWrapping = TextWrapping.Wrap,
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            page.PluginsHost.Children.Add(empty);
        }

        // Le geste des autres listes : la ligne monte de 2 px au survol.
        var rows = new List<FrameworkElement>();
        foreach (object child in page.PluginsHost.Children)
        {
            if (child is FrameworkElement element && element is not TextBlock)
            {
                rows.Add(element);
            }
        }
        Motion.CardsIn(rows);
    }

    private static bool Matches(string query, string name, string detail) =>
        query.Length == 0
        || (name ?? "").Contains(query, StringComparison.OrdinalIgnoreCase)
        || (detail ?? "").Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Une ligne de la liste. Le rond coloré porte l'initiale : pas d'images à
    /// charger, et la même tuile marche pour une compétence comme pour un
    /// serveur MCP.
    /// </summary>
    private FrameworkElement Row(string name, string detail, string state, bool on, byte tile, string icon)
    {
        var grid = new Grid { Margin = new Thickness(6, 0, 6, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badge = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(11),
            VerticalAlignment = VerticalAlignment.Center,
            Background = TileBrush(tile),
            Child = new TextBlock
            {
                Text = icon,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brushes.White,
            },
        };
        grid.Children.Add(badge);

        var text = new StackPanel
        {
            Margin = new Thickness(12, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var title = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(name) ? "Sans nom" : name,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        var caption = new TextBlock
        {
            Text = detail,
            FontSize = 12,
            Margin = new Thickness(0, 1, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        caption.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        text.Children.Add(title);
        text.Children.Add(caption);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var chip = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = state, FontSize = 11.5, FontWeight = FontWeights.SemiBold },
        };
        chip.SetResourceReference(Border.BackgroundProperty, on ? "AccentSoft" : "Line");
        var chipText = (TextBlock)chip.Child;
        chipText.SetResourceReference(TextBlock.ForegroundProperty, on ? "Accent" : "Muted");
        Grid.SetColumn(chip, 2);
        grid.Children.Add(chip);

        var row = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 1, 0, 1),
            Child = grid,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = detail,
        };
        row.MouseEnter += (_, _) => row.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
        row.MouseLeave += (_, _) => row.ClearValue(Border.BackgroundProperty);
        Motion.Hover(row);
        return row;
    }

    private static Brush TileBrush(byte hue)
    {
        // Deux teintes de la palette, assez proches pour ne pas crier.
        return new SolidColorBrush(hue == 0x5B
            ? Color.FromRgb(0x2A, 0x6B, 0xFF)
            : Color.FromRgb(0x3E, 0x9A, 0x7A));
    }
}
