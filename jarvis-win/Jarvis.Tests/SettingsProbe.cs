using System.IO;
using System.Text.Json;
using System.Windows;
using Jarvis.Core;
using Jarvis.Core.Ent;
using Jarvis.Ui;

namespace Jarvis.Tests;

/// <summary>
/// Les tests tournent sur un dossier jetable : sans cela, <see cref="Skills"/>
/// (créé par la section Mémoire) et le coffre de notes écriraient dans le profil
/// Windows de l'élève. L'initialiseur de module s'exécute avant le premier test.
/// </summary>
internal static class TestData
{
    public static string Folder { get; } = Path.Combine(
        Path.GetTempPath(), "jarvis-tests-" + Environment.ProcessId);

    private static void Isolate()
    {
        Directory.CreateDirectory(Folder);
        Environment.SetEnvironmentVariable("JARVIS_DATA_DIR", Folder);
    }

    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Initialize() => Isolate();
}

/// <summary>
/// Une page de réglages isolée : configuration, secrets et services jetables,
/// aucune trace dans les données réelles. Le fichier de configuration sert de
/// témoin — s'il apparaît, c'est qu'un enregistrement a eu lieu.
/// </summary>
internal sealed class SettingsProbe : IDisposable
{
    private readonly string _folder;
    private readonly Voice _voice;

    public SettingsProbe()
    {
        _folder = Path.Combine(TestData.Folder, "reglages-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_folder);
        Config = new AppConfig
        {
            StudentName = "Camille",
            ClassName = "4e B",
            Voice = new VoiceSettings
            {
                Enabled = true,
                Engine = VoiceEngines.Neural,
                Rate = 0,
                // Une voix déjà choisie : la page ne doit donc rien décider pour nous.
                VoiceName = EdgeTts.Voices[0].ShortName,
            },
            Wake = new WakeSettings { Enabled = false, Threshold = 0.5 },
        };
        Config.PathOverride = ConfigPath;
        Secrets = new SecretStore(SecretsPath);
        _voice = new Voice(Config, Secrets);
        Ent = new EntService(Config, Secrets);
    }

    public AppConfig Config { get; }

    public SecretStore Secrets { get; }

    public EntService Ent { get; }

    public string ConfigPath => Path.Combine(_folder, "config.json");

    private string SecretsPath => Path.Combine(_folder, "secrets.dat");

    /// <summary>Une écriture au moins a eu lieu : le fichier de configuration existe.</summary>
    public bool ConfigWritten => File.Exists(ConfigPath);

    public int Appearances { get; private set; }

    public int KeyChanges { get; private set; }

    public int Logins { get; private set; }

    public List<uint[]> HotkeyCalls { get; } = [];

    public List<bool> WakeToggles { get; } = [];

    public SettingsPage NewPage()
    {
        var page = new SettingsPage(Config, Secrets, _voice, Ent,
            () => Logins++,
            () => Appearances++,
            (modifiers, key) =>
            {
                HotkeyCalls.Add([modifiers, key]);
                return true;
            },
            wake: null,
            wakeToggled: enabled => WakeToggles.Add(enabled),
            mcp: null);
        page.KeysChanged += () => KeyChanges++;
        return page;
    }

    /// <summary>Valeur réellement écrite dans le fichier, relue comme un utilisateur le ferait.</summary>
    public string SavedText(string property)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(ConfigPath));
        return document.RootElement.GetProperty(property).ToString();
    }

    /// <summary>Un contrôle de la page par son nom XAML, avec un message clair s'il a bougé.</summary>
    public static T Find<T>(SettingsPage page, string name) where T : FrameworkElement =>
        page.FindName(name) as T
        ?? throw new InvalidOperationException($"Contrôle « {name} » introuvable dans les réglages.");

    public void Dispose()
    {
        _voice.Dispose();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // Un fichier encore ouvert : le dossier de test disparaîtra au redémarrage.
        }
    }
}
