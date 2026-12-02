using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

/// <summary>
/// Le texte qui peut sortir de la machine : chemins, courriels, nom de session
/// et clés y sont remplacés. Un rapport de panne se colle dans un message
/// public ; il ne doit pas y emporter l'identité de l'élève ni un jeton.
/// </summary>
public static partial class Diagnostics
{
    /// <summary>Caviarde un texte ; le profil et le nom sont donnés (testable).</summary>
    public static string Redact(string text, string profile, string userName)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }
        string clean = text;
        if (!string.IsNullOrWhiteSpace(profile))
        {
            clean = clean.Replace(profile.TrimEnd(Path.DirectorySeparatorChar, '/'),
                "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }
        if (userName.Length >= 3)
        {
            clean = clean.Replace(userName, "<utilisateur>", StringComparison.OrdinalIgnoreCase);
        }
        clean = Bearer().Replace(clean, "Bearer <clé>");
        clean = Email().Replace(clean, "<courriel>");
        return Secret().Replace(clean, "<clé>");
    }

    /// <summary>Caviarde avec le profil et le nom de la session en cours.</summary>
    public static string Redact(string text) => Redact(text,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.UserName);

    /// <summary>Écrit le rapport et renvoie son chemin.</summary>
    public static string Save(string report, string folder)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"diagnostic-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        File.WriteAllText(path, report, new UTF8Encoding(false));
        return path;
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    /// <summary>Clés à préfixe connu et jetons JWT.</summary>
    [GeneratedRegex(@"(?:sk-|pk_|ghp_|gho_|ghs_|xoxb-|xoxp-|AIza)[A-Za-z0-9_\-]{12,}" +
                    @"|eyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{5,}")]
    private static partial Regex Secret();

    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9_\-\.]{10,}", RegexOptions.IgnoreCase)]
    private static partial Regex Bearer();
}
