using System.Diagnostics;
using Microsoft.Win32;

namespace Jarvis.Core;

/// <summary>
/// Démarrage automatique avec Windows : une valeur dans la ruche utilisateur,
/// sans tâche planifiée ni droit administrateur.
/// </summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string ValueName = "Jarvis";

    public static string ExecutablePath =>
        Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";

    public static bool Enabled
    {
        get
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(ValueName) is string stored &&
                       stored.Trim('"').Equals(ExecutablePath, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                return false;
            }
        }
    }

    public static bool Set(bool enabled)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey)!;
            if (enabled)
            {
                key.SetValue(ValueName, '"' + ExecutablePath + '"');
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return Enabled == enabled;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }
}
