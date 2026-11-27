using System.Diagnostics;
using System.IO;
using System.Text;

namespace Jarvis.Core;

/// <summary>
/// Journal local, dans <c>%APPDATA%\Jarvis\jarvis.log</c>. Une application
/// installée chez un élève n'a pas de console : sans ce fichier, un « ça ne
/// marche pas » ne laisse aucune trace exploitable.
/// On n'y écrit que des messages et le type des exceptions : jamais un jeton,
/// une clé ni le contenu d'un fichier lu.
/// </summary>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;

    private static readonly object Gate = new();

    public static string Path => System.IO.Path.Combine(AppConfig.Folder, "jarvis.log");

    /// <summary>Branche les filets de sécurité du processus (hors interface WPF).</summary>
    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Error("exception non gérée", args.ExceptionObject as Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Error("tâche non observée", args.Exception);
            args.SetObserved();
        };
    }

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppConfig.Folder);
                Rotate();
                File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch (Exception)
        {
            // Un journal ne doit jamais faire tomber l'application.
        }
    }

    /// <summary>
    /// Trace une panne. Le message d'une exception peut contenir une URL : on
    /// garde son type et son texte, jamais les en-têtes de la requête.
    /// </summary>
    public static void Error(string context, Exception? exception)
    {
        if (exception is null)
        {
            Write(context);
            return;
        }
        Write($"{context} : {exception.GetType().Name} — {exception.Message}");
    }

    /// <summary>Garde un fichier courant et un fichier précédent, d'un mégaoctet chacun.</summary>
    private static void Rotate()
    {
        var file = new FileInfo(Path);
        if (!file.Exists || file.Length < MaxBytes)
        {
            return;
        }
        string previous = Path + ".1";
        if (File.Exists(previous))
        {
            File.Delete(previous);
        }
        File.Move(Path, previous);
    }
}
