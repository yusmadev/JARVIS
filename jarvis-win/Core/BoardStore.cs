using System.IO;
using System.Text;

namespace Jarvis.Core;

/// <summary>
/// L'enregistrement des tableaux. Un fichier <c>.board</c> par tableau, dans un
/// dossier de l'utilisateur : le tableau survit à la fermeture de la fenêtre et
/// se rouvre le lendemain.
/// </summary>
public static class BoardStore
{
    /// <summary>
    /// Le dossier des tableaux, créé à la demande. Il est dans AppData (et non
    /// LocalAppData, où vit le programme) : la désinstallation supprime le
    /// dossier d'installation, elle ne doit pas emporter les tableaux de l'élève.
    /// </summary>
    public static string Folder
    {
        get
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string path = Path.Combine(root, "Jarvis", "tableaux");
            Directory.CreateDirectory(path);
            return path;
        }
    }

    /// <summary>Écrit le tableau et renvoie le chemin du fichier.</summary>
    public static string Save(BoardDocument document, string? path = null)
    {
        path ??= Path.Combine(Folder, FileName(document));
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, BoardJson.Write(document), Encoding.UTF8);
        File.Move(temporary, path, overwrite: true);
        return path;
    }

    /// <summary>Relit un fichier ; null s'il est absent ou abîmé.</summary>
    public static BoardDocument? Load(string path)
    {
        try
        {
            return File.Exists(path) ? BoardJson.Read(File.ReadAllText(path, Encoding.UTF8)) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Le nom du fichier : le titre, débarrassé de ce qu'un chemin refuse.</summary>
    private static string FileName(BoardDocument document)
    {
        var name = new StringBuilder();
        foreach (char letter in document.Title)
        {
            if (char.IsLetterOrDigit(letter) || letter is ' ' or '-' or '_' || letter == '\'')
            {
                name.Append(letter);
            }
        }
        string clean = name.ToString().Trim();
        if (clean.Length == 0)
        {
            clean = "tableau";
        }
        if (clean.Length > 60)
        {
            clean = clean[..60].Trim();
        }
        return clean + ".board";
    }
}
