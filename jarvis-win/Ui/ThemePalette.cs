using System.Windows;
using System.Windows.Media;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Les palettes et leur application. Les couleurs vivent dans Theme.xaml, mais
/// les styles les ont déjà liées au chargement : remplacer le dictionnaire ne
/// changerait rien. On recolore donc les pinceaux eux-mêmes, une seule fois, au
/// démarrage — d'où le redémarrage demandé dans les réglages.
/// </summary>
internal static class ThemePalette
{
    /// <summary>Les choix proposés, dans l'ordre des réglages.</summary>
    public static readonly (string Key, string Label)[] Choices =
    [
        ("craie", "Craie (bleu)"),
        ("foret", "Forêt (vert)"),
        ("sepia", "Sépia"),
        ("nuit", "Nuit"),
    ];

    public static void Apply(AppConfig config)
    {
        Dictionary<string, string> palette = Table.TryGetValue(config.Ui.Theme, out var found)
            ? found
            : Table["craie"];
        if (Application.Current is Application app)
        {
            // Les pinceaux de Theme.xaml sont gelés par le lecteur XAML : les
            // teinter sur place est impossible. On pose donc les nouvelles
            // couleurs dans les ressources de l'application, au-dessus du
            // dictionnaire ; les styles les lisent en DynamicResource, donc ils
            // suivent sans être rechargés.
            foreach ((string name, string hex) in palette)
            {
                app.Resources[name] = new SolidColorBrush(Parse(hex));
            }
        }
        if (palette.TryGetValue("Chalk", out string? accent))
        {
            OrbView.Accent = Parse(accent);
        }
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static readonly Dictionary<string, Dictionary<string, string>> Table = new()
    {
        ["craie"] = new()
        {
            ["Bg"] = "#FFFFFF",
            ["Surface"] = "#F3F6F8",
            ["SurfaceAlt"] = "#FFF8DC",
            ["Line"] = "#DCE3EA",
            ["Ink"] = "#1A2233",
            ["Muted"] = "#5E6B7C",
            ["Faint"] = "#6B7684",
            ["Chalk"] = "#1F4FA8",
            ["Accent"] = "#1F4FA8",
            ["Marge"] = "#C8352B",
            ["Ready"] = "#23813F",
            ["Busy"] = "#E8A93A",
            ["Disabled"] = "#C3CBD5",
            ["Highlight"] = "#FFF3B0",
            ["NotebookInk"] = "#C5D6EE",
            ["NotebookMargin"] = "#D9756B",
            ["UserBubbleFill"] = "#121F4FA8",
            ["UserBubbleBorder"] = "#301F4FA8",
            ["HoverFill"] = "#E9EEF3",
            ["ChalkHover"] = "#1A458F",
            ["ChalkPress"] = "#163C7D",
            ["HoverBorder"] = "#C6D1DC",
            ["PressFill"] = "#DDE5EC",
            ["OnAccent"] = "#FFFFFF",
        },
        ["foret"] = new()
        {
            ["Bg"] = "#FFFFFF",
            ["Surface"] = "#F1F7F3",
            ["SurfaceAlt"] = "#FBF3D6",
            ["Line"] = "#D6E5DC",
            ["Ink"] = "#15251C",
            ["Muted"] = "#4E6357",
            ["Faint"] = "#5F7266",
            ["Chalk"] = "#1B6B4A",
            ["Accent"] = "#1B6B4A",
            ["Marge"] = "#B23A2C",
            ["Ready"] = "#23813F",
            ["Busy"] = "#C98A2E",
            ["Disabled"] = "#C4D3C9",
            ["Highlight"] = "#E9F6C9",
            ["NotebookInk"] = "#CBE1D4",
            ["NotebookMargin"] = "#D0867A",
            ["UserBubbleFill"] = "#141B6B4A",
            ["UserBubbleBorder"] = "#331B6B4A",
            ["HoverFill"] = "#E7F0EB",
            ["ChalkHover"] = "#155539",
            ["ChalkPress"] = "#11452F",
            ["HoverBorder"] = "#C2D8CB",
            ["PressFill"] = "#DCE9E1",
            ["OnAccent"] = "#FFFFFF",
        },
        ["sepia"] = new()
        {
            ["Bg"] = "#FFFDF7",
            ["Surface"] = "#F6F0E2",
            ["SurfaceAlt"] = "#F8ECCB",
            ["Line"] = "#E2D8C3",
            ["Ink"] = "#2B2318",
            ["Muted"] = "#6B5B45",
            ["Faint"] = "#77674F",
            ["Chalk"] = "#8A5A22",
            ["Accent"] = "#8A5A22",
            ["Marge"] = "#A33A2A",
            ["Ready"] = "#4F7B3A",
            ["Busy"] = "#C98A2E",
            ["Disabled"] = "#D8CBB4",
            ["Highlight"] = "#FCEFA8",
            ["NotebookInk"] = "#E2D3B6",
            ["NotebookMargin"] = "#C98C7C",
            ["UserBubbleFill"] = "#148A5A22",
            ["UserBubbleBorder"] = "#338A5A22",
            ["HoverFill"] = "#F0E8D6",
            ["ChalkHover"] = "#71471A",
            ["ChalkPress"] = "#5C3A15",
            ["HoverBorder"] = "#D8C8AB",
            ["PressFill"] = "#EDE3D0",
            ["OnAccent"] = "#FFFFFF",
        },
        ["nuit"] = new()
        {
            ["Bg"] = "#12161D",
            ["Surface"] = "#1A2029",
            ["SurfaceAlt"] = "#2A2418",
            ["Line"] = "#2E3742",
            ["Ink"] = "#E9EEF5",
            ["Muted"] = "#A9B5C5",
            ["Faint"] = "#93A0B1",
            ["Chalk"] = "#7FB2FF",
            ["Accent"] = "#7FB2FF",
            ["Marge"] = "#FF6B5E",
            ["Ready"] = "#4FC26B",
            ["Busy"] = "#F0B44C",
            ["Disabled"] = "#3C4653",
            ["Highlight"] = "#3A3520",
            ["NotebookInk"] = "#2B3542",
            ["NotebookMargin"] = "#7A3A34",
            ["UserBubbleFill"] = "#247FB2FF",
            ["UserBubbleBorder"] = "#557FB2FF",
            ["HoverFill"] = "#232B36",
            ["ChalkHover"] = "#A3C9FF",
            ["ChalkPress"] = "#C2DBFF",
            ["HoverBorder"] = "#3F4A57",
            ["PressFill"] = "#2A3441",
            ["OnAccent"] = "#0E1520",
        },
    };
}
