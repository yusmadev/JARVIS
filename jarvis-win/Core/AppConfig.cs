using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jarvis.Core;

/// <summary>Réglages de l'application, dans %APPDATA%\Jarvis\config.json.</summary>
/// <summary>Un devoir coché, gardé pour l'afficher dans « Fait ».</summary>
public sealed class HomeworkArchiveItem
{
    public string Id { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset? Due { get; set; }
    public string Text { get; set; } = "";
    public DateTimeOffset MarkedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AppConfig
{
    public string StudentName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public LlmSettings Llm { get; set; } = new();
    public VoiceSettings Voice { get; set; } = new();
    public PersonaSettings Persona { get; set; } = new();
    public UiSettings Ui { get; set; } = new();
    public EntSettings Ent { get; set; } = new();

    public MoodleSettings Moodle { get; set; } = new();
    public CalendarSettings Calendar { get; set; } = new();
    public ControlSettings Control { get; set; } = new();
    public HotkeySettings Hotkey { get; set; } = new();
    public WakeSettings Wake { get; set; } = new();

    /// <summary>Identifiants des devoirs cochés « fait » sur cet ordinateur.</summary>
    public List<string> HomeworkDone { get; set; } = [];

    /// <summary>
    /// Copie des devoirs cochés faits. Mon Bureau Numérique les retire de sa
    /// liste une fois faits : sans cette copie, ils disparaîtraient aussi de
    /// la section « Fait » au premier rafraîchissement.
    /// </summary>
    public List<HomeworkArchiveItem> HomeworkArchive { get; set; } = [];
    public bool SetupCompleted { get; set; }

    /// <summary>
    /// Version du format de ce fichier. Un profil enregistré avant la
    /// numérotation vaut 0 : la migration le ramène à jour une seule fois.
    /// </summary>
    public int SchemaVersion { get; set; }

    [JsonIgnore]
    public static string Folder => Path.Combine(
        Environment.GetEnvironmentVariable("JARVIS_DATA_DIR") ??
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jarvis");

    [JsonIgnore]
    public static string FilePath => Path.Combine(Folder, "config.json");

    /// <summary>Prénom à utiliser : celui des réglages, sinon celui de l'ENT.</summary>
    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            string name = (StudentName ?? "").Trim();
            return name.Length > 0
                ? name
                : ((Ent.FirstName ?? "") + " " + (Ent.LastName ?? "")).Trim();
        }
    }

    /// <summary>Classe à utiliser : celle des réglages, sinon celle de l'ENT.</summary>
    [JsonIgnore]
    public string DisplayClass
    {
        get
        {
            string classroom = (ClassName ?? "").Trim();
            return classroom.Length > 0 ? classroom : (Ent.ClassName ?? "").Trim();
        }
    }

    /// <summary>Chemin de sauvegarde alternatif (tests hors ligne).</summary>
    [JsonIgnore]
    public string? PathOverride { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // La position de la boule peut être NaN (jamais placée) : sans cela, Save échoue.
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                AppConfig config = JsonSerializer.Deserialize<AppConfig>(json, Options) ?? new AppConfig();
                config.Migrate();
                return config;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Configuration illisible : on repart des valeurs par défaut sans bloquer le démarrage.
        }
        return new AppConfig();
    }

    /// <summary>
    /// Ramène un profil enregistré au format courant. Chaque changement de
    /// structure du fichier s'ajoute ici par un palier numéroté, plutôt que par
    /// une normalisation dispersée dans <see cref="Load"/>.
    /// </summary>
    private void Migrate()
    {
        Persona.Normalize();
        Ui.Normalize();
        if (SchemaVersion < 1)
        {
            // Avant la version 1, les réglages étaient normalisés un à un, sans numéro.
            Voice.NormalizeEngine();
            Llm.NormalizeModels();
            // Les profils enregistrés avant le retrait de Gemini ne doivent plus
            // le proposer : la cascade ne garde que les fournisseurs pris en charge.
            Llm.Order = Llm.Order
                .Where(name => name is "groq" or "openrouter" or "unorouter" or "ollama")
                .Distinct()
                .ToList();
            Llm.Models.Remove("gemini");
            Wake.Normalize();
            SchemaVersion = 1;
        }
    }

    public void Save()
    {
        try
        {
            string target = PathOverride ?? FilePath;
            string? directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            string temp = target + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Options));
            File.Move(temp, target, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Rien de vital : les réglages seront retentés au prochain changement.
        }
    }
}

public sealed class LlmSettings
{
    /// <summary>
    /// L'ordre d'essai. Chaque offre gratuite a son quota : en enchaîner
    /// plusieurs, c'est tenir toute la journée quand un fournisseur dit
    /// « plus de jetons ». Le modèle local ferme la marche, sans quota.
    /// </summary>
    public List<string> Order { get; set; } =
        ["groq", "cerebras", "mistral", "gemini", "openrouter", "unorouter", "ollama"];

    public Dictionary<string, string> Models { get; set; } = new()
    {
        ["groq"] = "openai/gpt-oss-120b",
        ["cerebras"] = "gpt-oss-120b",
        ["mistral"] = "mistral-small-latest",
        ["gemini"] = "gemini-2.5-flash",
        ["openrouter"] = "nvidia/nemotron-3.5-lightning:free",
        ["unorouter"] = "gpt-oss-120b:free",
        ["ollama"] = "qwen2.5:0.5b",
    };
    public double Temperature { get; set; } = 0.4;

    /// <summary>
    /// Les offres gratuites changent : un modèle enregistré peut avoir été
    /// retiré ou être devenu payant. On bascule une seule fois vers le modèle
    /// vérifié, au chargement, pour qu'une ancienne configuration continue de
    /// répondre au lieu d'échouer à chaque message.
    /// </summary>
    public void NormalizeModels()
    {
        string[] retiredOpenRouter =
        [
            "meta-llama/llama-3.3-70b-instruct:free",
            "meta-llama/llama-3.1-8b-instruct:free",
            "meta-llama/llama-4-maverick:free",
            "meta-llama/llama-4-scout:free",
            "deepseek/deepseek-chat-v3-0324:free",
            "deepseek/deepseek-r1:free",
            "deepseek/deepseek-r1-0528:free",
            "qwen/qwen-2.5-72b-instruct:free",
            "qwen/qwen3-235b-a22b:free",
            "mistralai/mistral-small-3.2-24b-instruct:free",
            "microsoft/mai-ds-r1:free",
            "thudm/glm-4-9b:free",
        ];
        string[] retiredGroq =
        [
            "llama-3.3-70b-versatile",
            "llama-3.1-8b-instant",
            "llama3-70b-8192",
            "llama3-8b-8192",
            "mixtral-8x7b-32768",
            "gemma2-9b-it",
            "qwen/qwen3-32b",
        ];
        if (Models.TryGetValue("openrouter", out string? openRouter) &&
            retiredOpenRouter.Contains(openRouter, StringComparer.OrdinalIgnoreCase))
        {
            Models["openrouter"] = LlmClient.DefaultModel("openrouter");
        }
        if (Models.TryGetValue("groq", out string? groq) &&
            retiredGroq.Contains(groq, StringComparer.OrdinalIgnoreCase))
        {
            Models["groq"] = LlmClient.DefaultModel("groq");
        }
        // UnoRouter arrive après coup : une configuration existante doit le voir
        // dans sa cascade sans perdre son ordre. Sans clé, il est simplement ignoré.
        if (!Order.Contains("unorouter"))
        {
            Order.Add("unorouter");
        }
        // Les trois secours arrivés ensuite se glissent juste avant le modèle
        // local, pour ne pas changer l'ordre déjà choisi par l'élève.
        string[] later = ["cerebras", "mistral", "gemini"];
        int insertAt = Order.IndexOf("ollama");
        foreach (string name in later)
        {
            if (Order.Contains(name))
            {
                continue;
            }
            if (insertAt < 0)
            {
                Order.Add(name);
            }
            else
            {
                Order.Insert(insertAt++, name);
            }
            if (!Models.ContainsKey(name))
            {
                Models[name] = LlmClient.DefaultModel(name);
            }
        }
        // Le secours local arrive en dernier : sans Ollama lancé, il échoue vite
        // et le disjoncteur le met de côté.
        if (!Order.Contains("ollama"))
        {
            Order.Add("ollama");
        }
    }
}

/// <summary>
/// La façon dont Jarvis parle : elle ne change ni ses outils ni ses données,
/// seulement la tournure de ses réponses.
/// </summary>
public sealed class PersonaSettings
{
    /// <summary>« frere », « prof », « direct » ou « detendu ».</summary>
    public string Tone { get; set; } = "frere";

    /// <summary>« court », « normal » ou « long ».</summary>
    public string Length { get; set; } = "normal";

    /// <summary>Un emoji de temps en temps, jamais plus d'un par réponse.</summary>
    public bool Emoji { get; set; }

    public bool Humor { get; set; } = true;

    /// <summary>Le petit nom que Jarvis donne à l'élève (vide : son prénom).</summary>
    public string Nickname { get; set; } = "";

    /// <summary>Une valeur inconnue (profil bricolé à la main) revient au défaut.</summary>
    public void Normalize()
    {
        if (Tone is not ("frere" or "prof" or "direct" or "detendu"))
        {
            Tone = "frere";
        }
        if (Length is not ("court" or "normal" or "long"))
        {
            Length = "normal";
        }
        Nickname = (Nickname ?? "").Trim();
    }
}

/// <summary>Le contrôle de l'ordinateur (souris, clavier, fichiers, commandes).</summary>
public sealed class ControlSettings
{
    /// <summary>Interrupteur général : false coupe tous les outils Windows.</summary>
    public bool Enabled { get; set; } = true;
}

public sealed class VoiceSettings
{
    public bool Enabled { get; set; } = true;
    public int Rate { get; set; }
    public string VoiceName { get; set; } = "";

    /// <summary>« edge » (voix naturelles), « windows » ou « elevenlabs ».</summary>
    public string Engine { get; set; } = VoiceEngines.Neural;

    /// <summary>Le choix des voix naturelles a déjà été proposé : on n'y revient plus.</summary>
    public bool NeuralChosen { get; set; }

    /// <summary>
    /// Une ancienne configuration peut nommer un moteur retiré (Piper), ou
    /// encore « windows » alors que les voix naturelles n'existaient pas : on
    /// bascule une seule fois, puis le choix de l'élève est respecté.
    /// </summary>
    public void NormalizeEngine()
    {
        if (Engine == "piper")
        {
            Engine = VoiceEngines.Neural;
            VoiceName = "";
        }
        if (Engine == VoiceEngines.Windows && !NeuralChosen)
        {
            Engine = VoiceEngines.Neural;
            VoiceName = "";
        }
        NeuralChosen = true;
        if (Engine is not (VoiceEngines.Neural or VoiceEngines.Windows or VoiceEngines.ElevenLabs))
        {
            Engine = VoiceEngines.Neural;
            VoiceName = "";
        }
    }

    /// <summary>Identifiant de la voix ElevenLabs (vide : la voix par défaut).</summary>
    public string ElevenVoiceId { get; set; } = "";

    /// <summary>Mode vocal direct (inactif : aucune interface ne l'active).</summary>
    public bool Live { get; set; }

    /// <summary>Modèle du mode vocal direct, conservé pour les anciens profils.</summary>
    public string LiveModel { get; set; } = "";

    /// <summary>Sensibilité de l'interruption pendant la réponse (1 = défaut).</summary>
    public double BargeSensitivity { get; set; } = 1.0;

}

/// <summary>Le mot d'activation « Hey Jarvis », écouté en fond par openWakeWord.</summary>
public sealed class WakeSettings
{
    public bool Enabled { get; set; }

    /// <summary>Version du réglage ; 0 = l'ancien défaut de 0,5.</summary>
    public int ThresholdVersion { get; set; }

    /// <summary>Seuil de détection (0–1) : au-dessus, Jarvis ouvre l'écoute.</summary>
    public double Threshold { get; set; } = 0.4;

    /// <summary>
    /// Une configuration enregistrée avant ce réglage garde 0,5, l'ancien défaut :
    /// on la ramène à 0,4 une seule fois, sans écraser un choix fait ensuite.
    /// </summary>
    public void Normalize()
    {
        if (ThresholdVersion < 1)
        {
            if (Math.Abs(Threshold - 0.5) < 0.001)
            {
                Threshold = 0.4;
            }
            ThresholdVersion = 1;
        }
        Threshold = Math.Clamp(Threshold, 0.1, 0.95);
    }
}

/// <summary>
/// État de la connexion à l'ENT (Skolengo). L'adresse OIDC est choisie depuis
/// l'établissement : chaque région a son SSO, Mon Bureau Numérique n'est que
/// la valeur de départ.
/// </summary>
public sealed class EntSettings
{
    public string WellKnown { get; set; } =
        "https://sso.monbureaunumerique.fr/oidc/.well-known";
    public string EmsCode { get; set; } = "gdest";
    public string SchoolId { get; set; } = "";
    public string SchoolName { get; set; } = "";
    public string Sub { get; set; } = "";
    public string StudentId { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
}

/// <summary>L'agenda externe : l'adresse secrète d'un flux ICS, sans compte ni jeton.</summary>
public sealed class CalendarSettings
{
    public string FeedUrl { get; set; } = "";
}

/// <summary>Le Moodle de l'établissement : une adresse, un identifiant, et un jeton chiffré à part.</summary>
public sealed class MoodleSettings
{
    public string Url { get; set; } = "";

    /// <summary>Identifiant Moodle, gardé pour ne pas le retaper (le mot de passe, non).</summary>
    public string Username { get; set; } = "";
}

public sealed class HotkeySettings
{
    public uint Modifiers { get; set; } = 0x0001 | 0x0002; // Alt + Ctrl
    public uint Key { get; set; } = 0x20; // Space
}

public static class HotkeyFormatter
{
    public static string Format(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((modifiers & 0x0001) != 0) parts.Add("Alt");
        if ((modifiers & 0x0004) != 0) parts.Add("Maj");
        if ((modifiers & 0x0008) != 0) parts.Add("Windows");

        string key = virtualKey switch
        {
            0x20 => "Espace",
            >= 0x30 and <= 0x39 => ((char)virtualKey).ToString(),
            >= 0x41 and <= 0x5A => ((char)virtualKey).ToString(),
            >= 0x70 and <= 0x87 => $"F{virtualKey - 0x6F}",
            _ => ((System.Windows.Input.Key)System.Windows.Input.KeyInterop.KeyFromVirtualKey((int)virtualKey)).ToString(),
        };
        parts.Add(key);
        return string.Join(" + ", parts);
    }
}

public sealed class UiSettings
{
    public double OrbX { get; set; } = double.NaN;
    public double OrbY { get; set; } = double.NaN;
    public double OrbSize { get; set; } = 56;

    /// <summary>L'aura bleue et la souris de Jarvis pendant qu'il agit.</summary>
    public bool Aura { get; set; } = true;

    /// <summary>« craie », « foret », « sepia » ou « nuit ». Appliqué au démarrage.</summary>
    public string Theme { get; set; } = "craie";

    /// <summary>Coupé : plus de rebond de la boule, de clignements ni de transitions.</summary>
    public bool ReduceMotion { get; set; }

    /// <summary>Échelle du texte des réponses (0,85 à 1,3), appliquée au démarrage.</summary>
    public double TextScale { get; set; } = 1.0;

    /// <summary>Une valeur inconnue ou hors bornes revient à un réglage sûr.</summary>
    public void Normalize()
    {
        if (Theme is not ("craie" or "foret" or "sepia" or "nuit"))
        {
            Theme = "craie";
        }
        if (double.IsNaN(TextScale) || TextScale < 0.85 || TextScale > 1.3)
        {
            TextScale = 1.0;
        }
    }
}
