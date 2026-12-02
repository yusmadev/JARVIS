using System.Windows;
using System.Windows.Media;

namespace Jarvis.Ui;

/// <summary>
/// Les couleurs du tableau, lues dans le thème actif : la fenêtre et la toile
/// suivaient le thème clair même en mode sombre. Les valeurs de repli servent
/// aux tests, qui n'ont pas d'Application.
/// </summary>
internal static class BoardTheme
{
    public static Color Paper => Look("Surface", 0xFB, 0xFC, 0xFE);

    public static Color Page => Look("Bg", 0xFF, 0xFF, 0xFF);

    public static Color Ink => Look("Ink", 0x1B, 0x23, 0x33);

    public static Color Muted => Look("Muted", 0x6B, 0x72, 0x80);

    public static Color Line => Look("Line", 0xE2, 0xE6, 0xEE);

    public static Color Accent => Look("Accent", 0x2A, 0x6B, 0xFF);

    public static Brush Brush(string key, byte red, byte green, byte blue)
    {
        Color color = Look(key, red, green, blue);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color Look(string key, byte red, byte green, byte blue)
    {
        if (Application.Current?.TryFindResource(key) is SolidColorBrush found)
        {
            return found.Color;
        }
        return Color.FromRgb(red, green, blue);
    }
}
