using System.Windows.Media;

namespace Jarvis.Ui;

/// <summary>
/// Couleurs des matières : le stylo du classeur. Chaque matière a un bord
/// franc et une teinte pâle ; le texte est le bord mélangé à 70 % de noir.
/// </summary>
internal static class SubjectPalette
{
    private static readonly (string Key, Color Border, Color Tint)[] Colors =
    [
        ("math", Color.FromRgb(0x2F, 0x6F, 0xD6), Color.FromRgb(0xDD, 0xE9, 0xFB)),
        ("fran", Color.FromRgb(0xD8, 0x45, 0x6B), Color.FromRgb(0xFB, 0xE0, 0xE7)),
        ("angl", Color.FromRgb(0x13, 0x9A, 0x9A), Color.FromRgb(0xD9, 0xF1, 0xF0)),
        ("hggsp", Color.FromRgb(0xD9, 0x73, 0x1A), Color.FromRgb(0xFC, 0xE6, 0xD2)),
        ("hist", Color.FromRgb(0xD9, 0x73, 0x1A), Color.FromRgb(0xFC, 0xE6, 0xD2)),
        ("ses", Color.FromRgb(0x2E, 0x8B, 0x4F), Color.FromRgb(0xDC, 0xF0, 0xE1)),
        ("espagn", Color.FromRgb(0xB8, 0x96, 0x0B), Color.FromRgb(0xFB, 0xF0, 0xBF)),
        ("ens", Color.FromRgb(0x6E, 0x8F, 0x14), Color.FromRgb(0xE9, 0xF1, 0xCC)),
        ("scien", Color.FromRgb(0x6E, 0x8F, 0x14), Color.FromRgb(0xE9, 0xF1, 0xCC)),
        ("eps", Color.FromRgb(0x5B, 0x70, 0x83), Color.FromRgb(0xE4, 0xE9, 0xEE)),
        ("emc", Color.FromRgb(0x8A, 0x6A, 0x4B), Color.FromRgb(0xEF, 0xE6, 0xDC)),
    ];

    public static (Color Border, Color Tint) Lookup(string? subject)
    {
        string text = (subject ?? string.Empty).ToLowerInvariant();
        foreach (var entry in Colors)
        {
            if (text.Contains(entry.Key, StringComparison.Ordinal))
            {
                return (entry.Border, entry.Tint);
            }
        }
        return (Color.FromRgb(0x8A, 0x6A, 0x4B), Color.FromRgb(0xEF, 0xE6, 0xDC));
    }

    public static Brush Border(string? subject) => Frozen(Lookup(subject).Border);

    public static Brush Tint(string? subject) => Frozen(Lookup(subject).Tint);

    public static Brush Text(string? subject)
    {
        Color border = Lookup(subject).Border;
        return Frozen(Color.FromRgb(
            (byte)(border.R * 0.3),
            (byte)(border.G * 0.3),
            (byte)(border.B * 0.3)));
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
