using System.IO;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>Un tour conservé sur le disque.</summary>
public sealed class StoredTurn
{
    public string Role { get; set; } = "user";
    public string Text { get; set; } = "";
    public DateTime At { get; set; }
}

/// <summary>
/// La discussion survit à la fermeture : elle est écrite dans
/// <c>%APPDATA%\Jarvis\discussion.json</c> à chaque tour.
/// Sans elle, l'élève retrouvait un fil vide à chaque démarrage et devait tout
/// redemander — alors que le modèle, lui, relisait ses notes.
/// </summary>
public static class ChatStore
{
    /// <summary>Le même plafond que l'historique envoyé au modèle.</summary>
    public const int MaxTurns = 24;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public static string Path => System.IO.Path.Combine(AppConfig.Folder, "discussion.json");

    public static List<StoredTurn> Load()
    {
        try
        {
            if (!File.Exists(Path))
            {
                return [];
            }
            List<StoredTurn>? turns = JsonSerializer.Deserialize<List<StoredTurn>>(File.ReadAllText(Path));
            if (turns is null)
            {
                return [];
            }
            // Un fichier abîmé ou écrit par une version future ne doit pas
            // empêcher le démarrage : on garde ce qui est lisible.
            turns.RemoveAll(turn => turn.Text.Length == 0 || turn.Role.Length == 0);
            return turns.Count <= MaxTurns ? turns : turns.GetRange(turns.Count - MaxTurns, MaxTurns);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Error("lecture de la discussion", ex);
            return [];
        }
    }

    public static void Save(IEnumerable<ChatMessage> messages)
    {
        try
        {
            var turns = new List<StoredTurn>();
            foreach (ChatMessage message in messages)
            {
                if (message.Text.Length == 0)
                {
                    continue;
                }
                turns.Add(new StoredTurn
                {
                    Role = message.Role,
                    Text = message.Text,
                    At = message.SentAt,
                });
            }
            if (turns.Count > MaxTurns)
            {
                turns.RemoveRange(0, turns.Count - MaxTurns);
            }
            Directory.CreateDirectory(AppConfig.Folder);
            // Fichier temporaire puis renommage : une coupure au mauvais moment
            // ne laisse pas un JSON tronqué à la place de l'ancien.
            string temporary = Path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(turns, Options));
            File.Move(temporary, Path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("écriture de la discussion", ex);
        }
    }

    public static void Delete()
    {
        try
        {
            if (File.Exists(Path))
            {
                File.Delete(Path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("effacement de la discussion", ex);
        }
    }
}
