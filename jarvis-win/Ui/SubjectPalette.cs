using System;
using System.Windows;
using System.Windows.Media;

namespace Jarvis.Ui;

/// <summary>
/// Couleurs des matières. Les valeurs vivent dans les dictionnaires de thème
/// (SubjMaths…) : une matière garde la même couleur sur le cahier de textes,
/// l'emploi du temps et les fiches, en clair comme en sombre.
/// </summary>
internal static class SubjectPalette
{
    private static readonly (string Key, string Token)[] Colors =
    [
        ("math", "Maths"),
        ("fran", "French"),
        ("angl", "English"),
        ("espagn", "Spanish"),
        ("hisp", "Spanish"),
        ("hist", "History"),
        ("hggsp", "History"),
        ("geo", "History"),
        ("svt", "Biology"),
        ("scien", "Biology"),
        ("ens", "Biology"),
        ("eps", "Sport"),
        ("musi", "Music"),
        ("emc", "History"),
        ("philo", "French"),
        ("ses", "Biology"),
    ];

    /// <summary>Le jeton de thème d'une matière (« Maths », « History »…).</summary>
    public static string TokenOf(string? subject)
    {
        string text = (subject ?? string.Empty).ToLowerInvariant();
        foreach ((string key, string token) in Colors)
        {
            if (text.Contains(key, StringComparison.Ordinal))
            {
                return token;
            }
        }
        return "Music";
    }

    public static Brush Tint(string? subject) => Resource("Subj" + TokenOf(subject));

    public static Brush Border(string? subject) => Resource("Subj" + TokenOf(subject) + "Ink");

    /// <summary>Le texte d'une pastille : l'encre foncée de sa matière.</summary>
    public static Brush Text(string? subject) => Resource("Subj" + TokenOf(subject) + "Ink");

    private static Brush Resource(string key) =>
        Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
}
