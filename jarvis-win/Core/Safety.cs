using System.IO;

namespace Jarvis.Core;

/// <summary>Ce que la politique permet, demande ou interdit.</summary>
public enum SafetyDecision
{
    /// <summary>L'action passe sans question.</summary>
    Allow,

    /// <summary>L'action demande l'accord de l'élève (sauf « toujours autoriser »).</summary>
    Confirm,

    /// <summary>L'action est refusée, quel que soit le réglage.</summary>
    Deny,
}

/// <summary>La réponse de la politique, avec la raison montrée à l'élève.</summary>
public readonly record struct SafetyVerdict(SafetyDecision Decision, string Reason)
{
    public static SafetyVerdict Allow => new(SafetyDecision.Allow, "");

    public static SafetyVerdict Confirm(string reason) => new(SafetyDecision.Confirm, reason);

    public static SafetyVerdict Deny(string reason) => new(SafetyDecision.Deny, reason);

    public bool Refused => Decision == SafetyDecision.Deny;
}

/// <summary>
/// La liste noire de Jarvis, en un seul endroit. Avant, chaque outil décidait
/// seul : on pouvait cliquer dans la session ENT ouverte dans Chrome, taper
/// dans une invite de commandes pour contourner la confirmation, lire
/// <c>~/.ssh/id_rsa</c> et l'envoyer au modèle. Une règle posée ici vaut pour
/// tous les chemins d'appel, et se teste sans écran ni souris.
/// </summary>
public static class Safety
{
    /// <summary>Applications dans lesquelles Jarvis ne clique ni ne tape jamais.</summary>
    private static readonly string[] Never =
    [
        // Lui-même : un clic dans ses réglages peut couper sa propre sûreté.
        "jarvis",
        // Coffres de mots de passe.
        "1password", "bitwarden", "keepass", "keepassxc", "keepass2", "dashlane",
        "lastpass", "nordpass", "enpass", "roboform",
        // La fenêtre d'élévation de Windows.
        "consent",
        // Les terminaux : les commandes passent par l'outil dédié, qui demande.
        "cmd", "powershell", "pwsh", "windowsterminal", "wt", "conhost",
        // Outils d'administration qui n'ont rien à faire dans un devoir.
        "regedit", "taskmgr", "mmc", "diskpart",
    ];

    /// <summary>
    /// Navigateurs : la session ENT, Moodle et les comptes Google y vivent.
    /// Un clic dans une page peut valider un formulaire ou rendre un devoir,
    /// donc on demande, on n'interdit pas (l'élève peut en avoir besoin).
    /// </summary>
    private static readonly string[] Browsers =
    [
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "thorium", "librewolf",
    ];

    /// <summary>Fichiers et dossiers qui contiennent des clés ou des sessions.</summary>
    private static readonly string[] KeyPaths =
    [
        ".ssh", ".aws", ".gnupg", ".kube", ".netrc", ".pgpass", ".env",
        "id_rsa", "id_dsa", "id_ecdsa", "id_ed25519",
        "secrets.dat", "auth.json", "credentials.json", "login data", "cookies", "local state",
    ];

    /// <summary>Commandes qui effacent un disque ou le démarrage : jamais.</summary>
    private static readonly string[] Destroyers =
    [
        "diskpart", "format.com", "format c:", "format d:", "bcdedit", "vssadmin delete", "cipher /w",
        "del /f /s /q c:\\", "del /q /s /f c:\\", "rd /s /q c:\\", "rmdir /s /q c:\\",
        "remove-item -recurse -force c:\\", "rm -rf /",
    ];

    /// <summary>Extensions qu'« ouvrir » exécute au lieu de les afficher.</summary>
    private static readonly string[] Executables =
    [
        ".exe", ".msi", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".scr", ".reg", ".hta", ".jar",
    ];

    /// <summary>La fenêtre qui va recevoir le clic ou la frappe.</summary>
    public static SafetyVerdict ForWindow(string? process, string? title)
    {
        string app = Clean(process);
        if (app.Length == 0)
        {
            // Sans nom de processus, on ne sait pas où l'on clique : on demande.
            return SafetyVerdict.Confirm("je ne reconnais pas la fenêtre au premier plan.");
        }
        if (app == "jarvis")
        {
            return SafetyVerdict.Deny("je ne pilote jamais ma propre fenêtre : un clic pourrait changer mes réglages.");
        }
        if (Never.Contains(app))
        {
            return SafetyVerdict.Deny(app is "cmd" or "powershell" or "pwsh" or "windowsterminal" or "wt" or "conhost"
                ? "je ne tape pas dans un terminal : passe par l'outil de commande, qui demande ta confirmation."
                : $"« {app} » est un programme protégé (mots de passe, administration ou sécurité de Windows).");
        }
        if (Browsers.Contains(app))
        {
            return SafetyVerdict.Confirm(
                $"« {Display(app)} » peut contenir ta session ENT ou Moodle : un clic dans une page peut " +
                "valider un formulaire ou rendre un devoir." +
                (string.IsNullOrWhiteSpace(title) ? "" : "\nFenêtre : « " + title.Trim() + " »"));
        }
        return SafetyVerdict.Allow;
    }

    /// <summary>Un fichier lu ou écrit par Jarvis.</summary>
    public static SafetyVerdict ForPath(string fullPath)
    {
        string folded = Fold(fullPath).Replace('/', '\\');
        foreach (string marker in KeyPaths)
        {
            if (folded.Contains("\\" + marker + "\\", StringComparison.Ordinal) ||
                folded.EndsWith("\\" + marker, StringComparison.Ordinal) ||
                folded.Contains("\\" + marker + ".", StringComparison.Ordinal))
            {
                return SafetyVerdict.Deny(
                    $"« {marker} » peut contenir des clés, des mots de passe ou une session : je ne le lis pas.");
            }
        }
        return SafetyVerdict.Allow;
    }

    /// <summary>Une commande passée à l'invite de commandes.</summary>
    public static SafetyVerdict ForCommand(string command)
    {
        string flat = string.Join(' ', (command ?? "").Split((char[]?)null,
            StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        foreach (string pattern in Destroyers)
        {
            if (flat.Contains(pattern, StringComparison.Ordinal))
            {
                return SafetyVerdict.Deny(
                    $"« {pattern} » efface ou casse le système : je refuse, même avec ta confirmation.");
            }
        }
        return SafetyVerdict.Allow;
    }

    /// <summary>Un fichier qu'on s'apprête à lancer depuis l'explorateur.</summary>
    public static SafetyVerdict ForOpen(string fullPath)
    {
        foreach (string extension in Executables)
        {
            if (fullPath.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return SafetyVerdict.Confirm(
                    "ce fichier est un programme : l'ouvrir l'exécute, avec tes droits.");
            }
        }
        return SafetyVerdict.Allow;
    }

    private static string Display(string app) => app switch
    {
        "chrome" => "Chrome",
        "msedge" => "Edge",
        "firefox" => "Firefox",
        _ => char.ToUpperInvariant(app[0]) + app[1..],
    };

    /// <summary>« chrome.exe » ou « C:\...\chrome.exe » donnent « chrome ».</summary>
    private static string Clean(string? process)
    {
        string name = Path.GetFileNameWithoutExtension((process ?? "").Trim());
        return Fold(name);
    }

    private static string Fold(string text) => TextFold.Fold(text ?? "").ToLowerInvariant();
}
