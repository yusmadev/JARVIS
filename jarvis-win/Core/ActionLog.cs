using System.IO;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>
/// Le journal des actions réelles, dans <c>%APPDATA%\Jarvis\actions.jsonl</c> :
/// une ligne JSON par outil appelé, avec ses arguments (tronqués), son résultat
/// et l'heure. <see cref="Log"/> ne garde que les pannes ; sans ce fichier, un
/// « il a coché un devoir tout seul » ne laissait aucune trace du pourquoi.
/// Aucun secret n'y entre : seulement ce que le modèle a demandé et ce que
/// l'outil a répondu.
/// </summary>
public static class ActionLog
{
    private const long MaxBytes = 512 * 1024;
    private const int KeepLines = 200;

    private static readonly object Gate = new();

    public static string Path => System.IO.Path.Combine(AppConfig.Folder, "actions.jsonl");

    public static void Record(string tool, string arguments, string result, bool failed)
    {
        try
        {
            string line = JsonSerializer.Serialize(new
            {
                at = DateTimeOffset.Now,
                tool,
                arguments = Shorten(arguments, 300),
                result = Shorten(result, 400),
                failed,
            });
            lock (Gate)
            {
                Directory.CreateDirectory(AppConfig.Folder);
                Rotate();
                File.AppendAllText(Path, line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Un journal ne doit jamais faire échouer une action.
        }
    }

    private static string Shorten(string text, int max)
    {
        string flat = text.Replace('\n', ' ').Replace('\r', ' ').Trim();
        return flat.Length <= max ? flat : flat[..max] + "…";
    }

    /// <summary>Garde le fichier petit : au-delà, on ne conserve que la fin.</summary>
    private static void Rotate()
    {
        var file = new FileInfo(Path);
        if (!file.Exists || file.Length < MaxBytes)
        {
            return;
        }
        string[] lines = File.ReadAllLines(Path);
        File.WriteAllLines(Path, lines.TakeLast(KeepLines), Encoding.UTF8);
    }
}
