using System;
using System.Windows;
using System.Windows.Media;
using Jarvis.Core;
using Microsoft.Win32;

namespace Jarvis.Ui;

/// <summary>
/// Le thème suit Windows par défaut, ou le choix de l'élève (« Clair »,
/// « Sombre »). Les couleurs vivent dans Theme.Light.xaml et Theme.Dark.xaml ;
/// on remplace le dictionnaire de jetons, et les écrans qui les lisent en
/// DynamicResource suivent sans redémarrer.
/// </summary>
internal static class ThemePalette
{
    private const string LightSource = "Ui/Theme.Light.xaml";
    private const string DarkSource = "Ui/Theme.Dark.xaml";

    private static bool _watching;

    /// <summary>Vrai quand le thème sombre est posé.</summary>
    public static bool IsDark { get; private set; }

    /// <summary>Prévient les écrans construits en code qu'il faut se redessiner.</summary>
    public static event Action? Changed;

    /// <summary>« system », « light » ou « dark » : ce que l'élève a choisi.</summary>
    public static string Mode { get; private set; } = "system";

    /// <summary>Nom lisible du thème, pour les réglages.</summary>
    public static string Label => Mode switch
    {
        "dark" => "Toujours sombre",
        "light" => "Toujours clair",
        _ => "Comme Windows",
    };

    public static void Apply(AppConfig config)
    {
        Mode = config.Ui.ThemeMode is "light" or "dark" ? config.Ui.ThemeMode : "system";
        Apply(DarkNow(), notify: false);
        WatchWindows();
    }

    /// <summary>
    /// Le thème à poser maintenant : le choix explicite, ou Windows en mode
    /// automatique. Le réglage système reste relu à chaque bascule.
    /// </summary>
    private static bool DarkNow() => Mode switch
    {
        "dark" => true,
        "light" => false,
        _ => ReadWindowsDark(),
    };

    /// <summary>Pose un thème précis ; les rendus de contrôle s'en servent.</summary>
    public static void Apply(bool dark, bool notify = true)
    {
        if (Application.Current is not Application app)
        {
            return;
        }

        ResourceDictionary tokens = new()
        {
            Source = new Uri(dark ? DarkSource : LightSource, UriKind.Relative),
        };

        // On remplace le dictionnaire de jetons là où il est réellement
        // fusionné : WPF ajoute le sien quand ThemeMode est posé, donc l'index
        // 0 n'est pas forcément celui des couleurs.
        var merged = app.Resources.MergedDictionaries;
        int index = -1;
        for (int i = 0; i < merged.Count; i++)
        {
            string source = merged[i].Source?.OriginalString ?? "";
            if (source.EndsWith("Theme.Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                source.EndsWith("Theme.Dark.xaml", StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }
        if (index >= 0)
        {
            merged[index] = tokens;
        }
        else
        {
            merged.Insert(0, tokens);
        }

        IsDark = dark;
        // La boule garde son bleu d'origine (OrbView.Accent, #1F4FA8) : elle ne
        // suit pas l'accent du thème, sinon elle devenait plus claire en clair
        // (#3D5AF1) et lavande en sombre (#8DA2FF). Le brief dit « garde le
        // corps actuel » : c'est ce bleu-là, dans les deux thèmes.
        if (notify)
        {
            // Un fondu court : les couleurs ne « sautent » plus d'un coup.
            if (Application.Current?.MainWindow is FrameworkElement window)
            {
                Motion.Fade(window, 0.25);
            }
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Le choix de Windows : Applications en mode sombre. JARVIS_THEME force
    /// clair ou sombre, pour les captures de contrôle.
    /// </summary>
    private static bool ReadWindowsDark()
    {
        string forced = (Environment.GetEnvironmentVariable("JARVIS_THEME") ?? "").Trim().ToLowerInvariant();
        if (forced is "dark" or "sombre")
        {
            return true;
        }
        if (forced is "light" or "clair")
        {
            return false;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 0;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            // Registre illisible : le thème clair reste lisible partout.
        }
        return false;
    }

    /// <summary>
    /// Windows prévient quand on change de thème : le basculer à chaud évite
    /// de demander un redémarrage pour une couleur.
    /// </summary>
    private static void WatchWindows()
    {
        if (_watching)
        {
            return;
        }
        _watching = true;
        SystemEvents.UserPreferenceChanged += (_, args) =>
        {
            if (args.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color))
            {
                return;
            }
            Application? app = Application.Current;
            if (app is null)
            {
                return;
            }
            // Un thème imposé ne bouge pas quand Windows change.
            if (Mode != "system")
            {
                return;
            }
            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                bool dark = ReadWindowsDark();
                if (dark != IsDark)
                {
                    Apply(dark);
                }
            }));
        };
    }
}
