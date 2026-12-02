using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Jarvis.Core;

/// <summary>
/// Les mains de Jarvis sur Windows : applications, fichiers, presse-papiers,
/// fenêtres, écran (avec lecture OCR), souris, clavier, commandes, alimentation.
/// Les actions destructrices passent par une confirmation de l'élève.
/// </summary>
public static class ComputerTools
{
    /// <summary>Demande une confirmation ; renvoie false si personne ne répond.</summary>
    public static Func<string, string, bool>? Confirm { get; set; }

    /// <summary>
    /// Vrai quand l'élève a réglé cet outil sur « toujours autoriser » : la
    /// confirmation est alors sautée. Posé par <see cref="ToolBox"/> autour de
    /// l'appel, pour que chacun des outils n'ait pas à connaître les réglages.
    /// Le drapeau suit le fil asynchrone et non le processus : deux outils menés
    /// en parallèle ne se volent plus l'accord l'un de l'autre.
    /// </summary>
    private static readonly AsyncLocal<bool> Approved = new();

    public static bool AutoApprove
    {
        get => Approved.Value;
        set => Approved.Value = value;
    }

    /// <summary>Une confirmation peut-elle être demandée, ou est-elle déjà accordée ?</summary>
    private static bool CanConfirm => AutoApprove || Confirm is not null;

    /// <summary>L'accord de l'élève, sauf si cet outil est réglé sur « toujours ».</summary>
    private static bool Ask(string title, string detail) =>
        AutoApprove || (Confirm is not null && Confirm(title, detail));

    /// <summary>
    /// Applique la politique : refuse, demande, ou laisse passer. Renvoie le
    /// message à donner au modèle, ou null quand l'action continue. Une décision
    /// « demander » de la politique n'est jamais couverte par « toujours
    /// autoriser » : elle porte sur ce qu'il y a dans la fenêtre, pas sur l'outil.
    /// </summary>
    private static string? Guard(SafetyVerdict verdict)
    {
        if (verdict.Refused)
        {
            return "Action refusée : " + verdict.Reason;
        }
        if (verdict.Decision != SafetyDecision.Confirm)
        {
            return null;
        }
        if (Confirm is null)
        {
            return "Action sensible : la confirmation n'est pas disponible, je ne la fais pas.";
        }
        return Confirm("Action sensible", verdict.Reason) ? null : "L'élève a refusé l'action.";
    }

    /// <summary>Le processus de la fenêtre au premier plan, sans extension.</summary>
    public static string ForegroundProcess()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        try
        {
            return pid == 0 ? "" : Process.GetProcessById((int)pid).ProcessName;
        }
        catch (Exception)
        {
            // Processus terminé entre le clic et la question.
            return "";
        }
    }

    private static readonly string Profile =
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static readonly Dictionary<string, string> Apps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "chrome.exe",
        ["edge"] = "msedge.exe",
        ["firefox"] = "firefox.exe",
        ["word"] = "winword.exe",
        ["excel"] = "excel.exe",
        ["powerpoint"] = "powerpnt.exe",
        ["bloc-notes"] = "notepad.exe",
        ["notepad"] = "notepad.exe",
        ["calculatrice"] = "calc.exe",
        ["calc"] = "calc.exe",
        ["explorateur"] = "explorer.exe",
        ["fichiers"] = "explorer.exe",
        ["parametres"] = "ms-settings:",
        ["paramètres"] = "ms-settings:",
        ["store"] = "ms-windows-store:",
        ["spotify"] = "spotify:",
        ["vscode"] = "code.exe",
        ["terminal"] = "wt.exe",
        ["paint"] = "mspaint.exe",
        ["photos"] = "ms-photos:",
        ["mail"] = "outlook.exe",
        ["ent"] = "https://www.monbureaunumerique.fr",
    };

    /// <summary>
    /// L'adresse du Moodle de l'établissement, réglée par l'élève. Elle était
    /// écrite en dur : « ouvre Moodle » ouvrait le Moodle d'un lycée précis
    /// chez tout le monde.
    /// </summary>
    public static Func<string>? MoodleUrl { get; set; }

    // ---------- Applications et fichiers ----------

    public static string Launch(string name)
    {
        string key = name.Trim();
        if (key.Length == 0)
        {
            return "Précise l'application à lancer.";
        }
        string target;
        if (key.Equals("moodle", StringComparison.OrdinalIgnoreCase))
        {
            string url = MoodleUrl?.Invoke()?.Trim() ?? "";
            if (url.Length == 0)
            {
                return "L'adresse du Moodle n'est pas encore réglée : Réglages → Moodle.";
            }
            target = url;
        }
        else
        {
            target = Apps.TryGetValue(key, out string? mapped) ? mapped : key;
        }
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return $"J'ai lancé {key}.";
        }
        catch (Exception ex)
        {
            return $"Je n'ai pas pu lancer {key} : {ex.Message}";
        }
    }

    public static string Close(string name)
    {
        string key = Path.GetFileNameWithoutExtension(name.Trim());
        if (key.Length == 0)
        {
            return "Précise l'application à fermer.";
        }
        SafetyVerdict closing = Safety.ForWindow(key, "");
        if (closing.Refused)
        {
            return "Fermeture refusée : " + closing.Reason;
        }
        if (!CanConfirm)
        {
            return "Action bloquée : la confirmation n'est pas disponible.";
        }
        if (!Ask("Fermer " + key,
                "Jarvis va fermer toutes les fenêtres de « " + key + " ». Les documents non enregistrés peuvent être perdus."))
        {
            return "L'élève a refusé la fermeture.";
        }
        int closed = 0;
        foreach (Process process in Process.GetProcesses())
        {
            try
            {
                bool match = process.ProcessName.Equals(key, StringComparison.OrdinalIgnoreCase) ||
                             (process.MainWindowTitle.Length > 0 &&
                              process.MainWindowTitle.Contains(name, StringComparison.OrdinalIgnoreCase));
                if (match)
                {
                    process.Kill();
                    closed++;
                }
            }
            catch (Exception)
            {
                // Processus protégé ou déjà terminé.
            }
            finally
            {
                process.Dispose();
            }
        }
        return closed == 0 ? $"Aucun processus « {name} » trouvé." : $"{closed} processus « {name} » fermé(s).";
    }

    public static string Open(string path)
    {
        string full = Expand(path);
        if (!InsideProfile(full))
        {
            return OutsideProfile;
        }
        if (!File.Exists(full) && !Directory.Exists(full))
        {
            return "Introuvable : " + full;
        }
        SafetyVerdict opening = Safety.ForOpen(full);
        if (opening.Decision == SafetyDecision.Confirm &&
            !Ask("Ouvrir un programme", opening.Reason))
        {
            return "L'élève a refusé l'ouverture.";
        }
        try
        {
            Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
            return "Ouvert : " + full;
        }
        catch (Exception ex)
        {
            return "Ouverture impossible : " + ex.Message;
        }
    }

    public static string Search(string pattern, string? folder)
    {
        string root = string.IsNullOrWhiteSpace(folder) ? Profile : Expand(folder);
        if (!InsideProfile(root))
        {
            return OutsideProfile;
        }
        if (!Directory.Exists(root))
        {
            return "Dossier introuvable : " + root;
        }
        string wanted = Normalize(pattern);
        var found = new List<string>();
        var queue = new Queue<(string Path, int Depth)>();
        queue.Enqueue((root, 0));
        while (queue.Count > 0 && found.Count < 25)
        {
            (string current, int depth) = queue.Dequeue();
            try
            {
                foreach (string file in Directory.EnumerateFiles(current))
                {
                    if (Normalize(Path.GetFileName(file)).Contains(wanted, StringComparison.Ordinal))
                    {
                        found.Add($"{file} ({new FileInfo(file).Length / 1024} Ko)");
                    }
                    if (found.Count >= 25)
                    {
                        break;
                    }
                }
                if (depth < 5)
                {
                    foreach (string dir in Directory.EnumerateDirectories(current))
                    {
                        var info = new DirectoryInfo(dir);
                        if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 &&
                            !dir.Contains("node_modules", StringComparison.OrdinalIgnoreCase) &&
                            !dir.Contains("AppData", StringComparison.OrdinalIgnoreCase))
                        {
                            queue.Enqueue((dir, depth + 1));
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Dossier inaccessible.
            }
        }
        return found.Count == 0
            ? $"Aucun fichier contenant « {pattern} » sous {root}."
            : "Fichiers trouvés :\n- " + string.Join("\n- ", found);
    }

    public static string Read(string path)
    {
        string full = Expand(path);
        if (!InsideProfile(full))
        {
            return OutsideProfile;
        }
        if (Guard(Safety.ForPath(full)) is string refused)
        {
            return refused;
        }
        if (!File.Exists(full))
        {
            return "Fichier introuvable : " + full;
        }
        var info = new FileInfo(full);
        if (info.Length > 300_000)
        {
            return $"Fichier trop gros ({info.Length / 1024} Ko) pour être lu d'un coup.";
        }
        try
        {
            byte[] bytes = File.ReadAllBytes(full);
            if (bytes.Take(4000).Contains((byte)0))
            {
                return "C'est un fichier binaire : je ne peux pas le lire comme du texte.";
            }
            string text = Encoding.UTF8.GetString(bytes);
            return $"Contenu de {full} :\n" + (text.Length > 8000 ? text[..8000] + "…" : text);
        }
        catch (Exception ex)
        {
            return "Lecture impossible : " + ex.Message;
        }
    }

    public static string Write(string path, string content)
    {
        string full = Expand(path);
        if (!InsideProfile(full))
        {
            return OutsideProfile;
        }
        if (Guard(Safety.ForPath(full)) is string refused)
        {
            return refused;
        }
        if (!CanConfirm)
        {
            return "Action bloquée : la confirmation n'est pas disponible.";
        }
        if (!Ask("Écrire un fichier",
                "Jarvis va écrire " + content.Length + " caractères dans :\n" + full))
        {
            return "L'élève a refusé l'écriture.";
        }
        try
        {
            string? dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            // Une écriture peut être annulée : l'ancien contenu reste à côté.
            string backup = "";
            if (File.Exists(full))
            {
                backup = full + ".jarvis-avant";
                File.Copy(full, backup, overwrite: true);
            }
            File.WriteAllText(full, content);
            return "Écrit : " + full +
                   (backup.Length > 0 ? " (ancienne version gardée dans " + backup + ")" : "");
        }
        catch (Exception ex)
        {
            return "Écriture impossible : " + ex.Message;
        }
    }

    // ---------- Presse-papiers ----------

    public static string Clipboard(string action, string? text)
    {
        try
        {
            if (action.Equals("lire", StringComparison.OrdinalIgnoreCase) ||
                action.Equals("read", StringComparison.OrdinalIgnoreCase))
            {
                string current = System.Windows.Clipboard.ContainsText()
                    ? System.Windows.Clipboard.GetText()
                    : "";
                return current.Length == 0 ? "Le presse-papiers est vide." : "Presse-papiers :\n" + current;
            }
            System.Windows.Clipboard.SetText(text ?? "");
            return "Presse-papiers remplacé.";
        }
        catch (Exception ex)
        {
            return "Presse-papiers indisponible : " + ex.Message;
        }
    }

    // ---------- Fenêtres et écran ----------

    public static string ListWindows()
    {
        var lines = new List<string>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle))
            {
                return true;
            }
            int length = GetWindowTextLength(handle);
            if (length == 0)
            {
                return true;
            }
            var title = new StringBuilder(length + 1);
            GetWindowText(handle, title, title.Capacity);
            GetWindowRect(handle, out RECT rect);
            uint pid;
            GetWindowThreadProcessId(handle, out pid);
            string process = "";
            try
            {
                process = Process.GetProcessById((int)pid).ProcessName;
            }
            catch (Exception)
            {
                // Processus terminé.
            }
            lines.Add($"- « {title} » ({process}) {rect.Right - rect.Left}×{rect.Bottom - rect.Top} en ({rect.Left},{rect.Top})");
            return lines.Count < 20;
        }, IntPtr.Zero);
        return lines.Count == 0 ? "Aucune fenêtre visible." : "Fenêtres ouvertes :\n" + string.Join("\n", lines);
    }

    public static async Task<string> CaptureAsync(bool signal = true)
    {
        // L'aura s'allume : Jarvis regarde vraiment l'écran. Un contrôle de
        // développement peut capturer sans allumer l'aura.
        if (signal)
        {
            DesktopSignals.Look();
        }
        string path = Path.Combine(Path.GetTempPath(), "jarvis-ecran.png");
        try
        {
            int x = GetSystemMetrics(76);
            int y = GetSystemMetrics(77);
            int width = GetSystemMetrics(78);
            int height = GetSystemMetrics(79);
            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr memory = CreateCompatibleDC(screen);
            IntPtr bitmap = CreateCompatibleBitmap(screen, width, height);
            IntPtr previous = SelectObject(memory, bitmap);
            BitBlt(memory, 0, 0, width, height, screen, x, y, 0x00CC0020);
            SelectObject(memory, previous);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);

            BitmapSource source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            DeleteObject(bitmap);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));
            await using (FileStream file = File.Create(path))
            {
                encoder.Save(file);
            }

            string text = await OcrAsync(path);
            return $"Capture enregistrée : {path}" +
                   (text.Length > 0 ? "\nTexte lu à l'écran :\n" + text : "\nAucun texte reconnu.");
        }
        catch (Exception ex)
        {
            return "Capture impossible : " + ex.Message;
        }
    }

    private static async Task<string> OcrAsync(string path)
    {
        try
        {
            OcrEngine? engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine is null)
            {
                return "";
            }
            byte[] bytes = await File.ReadAllBytesAsync(path);
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
            }
            stream.Seek(0);
            Windows.Graphics.Imaging.BitmapDecoder decoder =
                await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
            using Windows.Graphics.Imaging.SoftwareBitmap image = await decoder.GetSoftwareBitmapAsync();
            OcrResult result = await engine.RecognizeAsync(image);
            string text = string.Join("\n", result.Lines.Select(line => line.Text));
            return text.Length > 2500 ? text[..2500] + "…" : text;
        }
        catch (Exception)
        {
            return "";
        }
    }

    // ---------- Souris et clavier ----------

    /// <summary>Première fenêtre visible dont le titre contient ce texte.</summary>
    public static IntPtr FindWindow(string part)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle))
            {
                return true;
            }
            int length = GetWindowTextLength(handle);
            if (length == 0)
            {
                return true;
            }
            var title = new StringBuilder(length + 1);
            GetWindowText(handle, title, title.Capacity);
            if (title.ToString().Contains(part, StringComparison.OrdinalIgnoreCase))
            {
                found = handle;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Met une fenêtre au premier plan (test et automatisation).</summary>
    public static void BringToFront(IntPtr handle)
    {
        SetForegroundWindow(handle);
    }

    /// <summary>Titre de la fenêtre au premier plan (diagnostic de test).</summary>
    public static string ForegroundTitle()
    {
        IntPtr handle = GetForegroundWindow();
        int length = GetWindowTextLength(handle);
        var title = new StringBuilder(length + 1);
        GetWindowText(handle, title, title.Capacity);
        return title.ToString();
    }

    /// <summary>Centre d'une fenêtre, en pixels écran.</summary>
    public static (int X, int Y) Center(IntPtr handle)
    {
        GetWindowRect(handle, out RECT rect);
        return ((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2);
    }

    public static string Click(string text)
    {
        if (Guard(Safety.ForWindow(ForegroundProcess(), ForegroundTitle())) is string refused)
        {
            return refused;
        }
        try
        {
            AutomationElement? element = FindByText(text);
            if (element is null)
            {
                return $"Je ne trouve pas d'élément « {text} » dans la fenêtre active.";
            }
            System.Windows.Rect rect = element.Current.BoundingRectangle;
            if (rect.IsEmpty)
            {
                return "L'élément est trouvé mais pas visible à l'écran.";
            }
            int x = (int)(rect.Left + rect.Width / 2);
            int y = (int)(rect.Top + rect.Height / 2);
            DesktopSignals.Act();
            DesktopSignals.Click(x, y);
            SetCursorPos(x, y);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
            return $"J'ai cliqué sur « {element.Current.Name} ».";
        }
        catch (Exception ex)
        {
            return "Clic impossible : " + ex.Message;
        }
    }

    public static string ClickAt(int x, int y, string button)
    {
        if (Guard(Safety.ForWindow(ForegroundProcess(), ForegroundTitle())) is string refused)
        {
            return refused;
        }
        int width = GetSystemMetrics(78);
        int height = GetSystemMetrics(79);
        if (x < 0 || y < 0 || x > width || y > height)
        {
            return $"Coordonnées hors écran ({x},{y}) ; l'écran fait {width}×{height}.";
        }
        DesktopSignals.Act();
        DesktopSignals.Click(x, y);
        SetCursorPos(x, y);
        uint down = button.Contains("droit", StringComparison.OrdinalIgnoreCase) ? 0x0008u : 0x0002u;
        uint up = button.Contains("droit", StringComparison.OrdinalIgnoreCase) ? 0x0010u : 0x0004u;
        mouse_event(down, 0, 0, 0, UIntPtr.Zero);
        mouse_event(up, 0, 0, 0, UIntPtr.Zero);
        return $"Clic en ({x},{y}).";
    }

    public static string Type(string text)
    {
        if (Guard(Safety.ForWindow(ForegroundProcess(), ForegroundTitle())) is string refused)
        {
            return refused;
        }
        if (text.Length == 0)
        {
            return "Rien à taper.";
        }
        if (text.Length > 2000)
        {
            text = text[..2000];
        }
        DesktopSignals.Type();
        try
        {
            // Coller est infiniment plus fiable que simuler chaque touche :
            // les caractères accentués et la mise en forme passent tels quels.
            bool had = System.Windows.Clipboard.ContainsText();
            string backup = had ? System.Windows.Clipboard.GetText() : "";
            System.Windows.Clipboard.SetText(text);
            SendKeys("ctrl+v");
            Thread.Sleep(180);
            if (had)
            {
                System.Windows.Clipboard.SetText(backup);
            }
            else
            {
                System.Windows.Clipboard.Clear();
            }
            return $"J'ai tapé {text.Length} caractères.";
        }
        catch (Exception ex)
        {
            return "Frappe impossible : " + ex.Message;
        }
    }

    public static string Keys(string sequence)
    {
        if (Guard(Safety.ForWindow(ForegroundProcess(), ForegroundTitle())) is string refused)
        {
            return refused;
        }
        return SendKeys(sequence);
    }

    /// <summary>Les touches, sans repasser par la politique (appel interne).</summary>
    private static string SendKeys(string sequence)
    {
        string[] parts = sequence.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return "Précise les touches, par exemple « ctrl+s ».";
        }
        DesktopSignals.Type();
        var modifiers = new List<byte>();
        foreach (string part in parts[..^1])
        {
            byte? key = VirtualKey(part);
            if (key is null)
            {
                return "Touche inconnue : " + part;
            }
            modifiers.Add(key.Value);
        }
        byte? main = VirtualKey(parts[^1]);
        if (main is null)
        {
            return "Touche inconnue : " + parts[^1];
        }
        foreach (byte key in modifiers)
        {
            keybd_event(key, 0, 0, UIntPtr.Zero);
        }
        keybd_event(main.Value, 0, 0, UIntPtr.Zero);
        keybd_event(main.Value, 0, 2, UIntPtr.Zero);
        for (int index = modifiers.Count - 1; index >= 0; index--)
        {
            keybd_event(modifiers[index], 0, 2, UIntPtr.Zero);
        }
        return "Touches envoyées : " + sequence;
    }

    // ---------- Commandes et alimentation ----------

    public static async Task<string> CommandAsync(string command, CancellationToken token)
    {
        SafetyVerdict run = Safety.ForCommand(command);
        if (run.Refused)
        {
            return "Commande refusée : " + run.Reason;
        }
        if (!CanConfirm)
        {
            return "Action bloquée : la confirmation n'est pas disponible.";
        }
        if (!Ask("Exécuter une commande",
                "Jarvis va exécuter dans une invite de commandes :\n" + command))
        {
            return "L'élève a refusé la commande.";
        }
        try
        {
            var info = new ProcessStartInfo("cmd.exe", "/c " + command)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using Process process = Process.Start(info) ?? throw new InvalidOperationException("démarrage impossible");
            Task<string> output = process.StandardOutput.ReadToEndAsync(token);
            Task<string> error = process.StandardError.ReadToEndAsync(token);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(25));
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(true);
                }
                catch (Exception)
                {
                    // Déjà terminé.
                }
                return "Commande interrompue après 25 s.";
            }
            string text = (await output) + (await error);
            text = text.Trim();
            return exit(process.ExitCode) + (text.Length == 0 ? "" : "\n" + (text.Length > 3000 ? text[..3000] + "…" : text));

            static string exit(int code) => $"Code de sortie : {code}.";
        }
        catch (Exception ex)
        {
            return "Commande impossible : " + ex.Message;
        }
    }

    public static string Power(string action)
    {
        string wanted = action.ToLowerInvariant();
        bool restart = wanted.Contains("redémarre") || wanted.Contains("redemarre") || wanted.Contains("restart");
        bool cancel = wanted.Contains("annule") || wanted.Contains("cancel");
        if (cancel)
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", "/a") { CreateNoWindow = true, UseShellExecute = false });
            return "Extinction annulée.";
        }
        if (!CanConfirm)
        {
            return "Action bloquée : la confirmation n'est pas disponible.";
        }
        if (!Ask(restart ? "Redémarrer" : "Éteindre",
                restart ? "L'ordinateur va redémarrer dans 30 secondes." : "L'ordinateur va s'éteindre dans 30 secondes."))
        {
            return "L'élève a refusé.";
        }
        Process.Start(new ProcessStartInfo("shutdown.exe", restart ? "/r /t 30" : "/s /t 30")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        });
        return restart ? "Redémarrage programmé dans 30 secondes (dis « annule » pour arrêter)."
                       : "Extinction programmée dans 30 secondes (dis « annule » pour arrêter).";
    }

    // ---------- Aides ----------

    private static AutomationElement? FindByText(string text)
    {
        AutomationElement? window = AutomationElement.FromHandle(GetForegroundWindow());
        AutomationElement? element = window?.FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.NameProperty, text));
        if (element is not null)
        {
            return element;
        }
        window ??= AutomationElement.RootElement;
        return window.FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.NameProperty, text));
    }

    private static byte? VirtualKey(string name) => name.ToLowerInvariant() switch
    {
        "ctrl" or "control" => 0x11,
        "alt" => 0x12,
        "maj" or "shift" => 0x10,
        "win" or "windows" => 0x5B,
        "entree" or "entrée" or "enter" => 0x0D,
        "tab" => 0x09,
        "echap" or "échap" or "escape" => 0x1B,
        "espace" or "space" => 0x20,
        "retour" or "backspace" => 0x08,
        "suppr" or "supprimer" or "delete" => 0x2E,
        "haut" or "up" => 0x26,
        "bas" or "down" => 0x28,
        "gauche" or "left" => 0x25,
        "droite" or "right" => 0x27,
        "home" or "debut" => 0x24,
        "end" or "fin" => 0x23,
        "pageup" or "pagehaut" => 0x21,
        "pagedown" or "pagebas" => 0x22,
        "f1" => 0x70, "f2" => 0x71, "f3" => 0x72, "f4" => 0x73, "f5" => 0x74, "f6" => 0x75,
        "f7" => 0x76, "f8" => 0x77, "f9" => 0x78, "f10" => 0x79, "f11" => 0x7A, "f12" => 0x7B,
        _ when name.Length == 1 && char.IsLetterOrDigit(name[0]) =>
            (byte)char.ToUpperInvariant(name[0]),
        _ => null,
    };

    private const string OutsideProfile =
        "Je reste dans ton dossier utilisateur (et hors d'AppData) : ce chemin est en dehors.";

    /// <summary>
    /// Lit et écrit seulement dans le profil de l'élève, jamais dans AppData.
    /// Un segment qui est un point d'analyse (jonction, lien symbolique) est
    /// refusé : sinon un lien posé dans Documents ramenait sur C:\Windows sans
    /// que la comparaison de préfixes de chemins le voie.
    /// </summary>
    private static bool InsideProfile(string full)
    {
        if (HasReparsePoint(full))
        {
            return false;
        }
        string profile = Profile.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(profile, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        string appData = Path.Combine(Profile, "AppData") + Path.DirectorySeparatorChar;
        return !full.StartsWith(appData, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Vrai si un des dossiers du chemin est une jonction ou un lien.</summary>
    private static bool HasReparsePoint(string full)
    {
        try
        {
            string root = Path.GetPathRoot(full) ?? string.Empty;
            string current = root;
            foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar,
                         StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(current);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    // Le segment n'existe pas encore : aucun lien ne peut mener ailleurs.
                    return false;
                }
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
        {
            // Un chemin qu'on ne sait pas lire n'est pas un chemin de confiance.
            return true;
        }
        return false;
    }

    private static string Expand(string path)
    {
        string expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        return Path.IsPathRooted(expanded)
            ? Path.GetFullPath(expanded)
            : Path.GetFullPath(Path.Combine(Profile, expanded));
    }

    // Le repli d'accents est partagé avec Brain : deux copies divergeaient.
    private static string Normalize(string text) => TextFold.Fold(text);

    // ---------- Win32 ----------

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr handle, out RECT rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr handle, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height,
        IntPtr source, int sourceX, int sourceY, uint flags);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
}
