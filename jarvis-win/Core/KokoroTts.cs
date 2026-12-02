using System.IO;
using KokoroSharp;
using KokoroSharp.Core;

namespace Jarvis.Core;

/// <summary>
/// Le moteur de voix local : Kokoro 82M, exécuté par l'ONNX Runtime déjà
/// présent dans l'application (KokoroSharp, MIT ; poids Apache-2.0 ; la
/// phonémisation française de MisakiSharp est réécrite en C#, sans espeak-ng).
/// Une fois le modèle téléchargé, la synthèse ne sort plus de la machine.
/// </summary>
public static class KokoroTts
{
    /// <summary>La seule voix française de Kokoro 1.0.</summary>
    public const string VoiceId = "ff_siwis";

    public const string ModelSize = "156 Mo";

    /// <summary>Le modèle fp16 de la release officielle de KokoroSharp.</summary>
    private const string ModelUrl =
        "https://github.com/Lyrcaxis/KokoroSharpBinaries/releases/download/v2.0.0/kokoro-fp16.onnx";

    private static readonly object Gate = new();

    private static KokoroWavSynthesizer? _engine;
    private static KokoroVoice? _voice;
    private static Task<KokoroWavSynthesizer>? _loading;

    public static string Folder => Path.Combine(AppConfig.Folder, "kokoro");

    public static string ModelPath => Path.Combine(Folder, "kokoro.onnx");

    /// <summary>
    /// Vrai quand le modèle est là et complet. Le seuil écarte un fichier
    /// partiel laissé par un téléchargement interrompu.
    /// </summary>
    public static bool Installed
    {
        get
        {
            try
            {
                var info = new FileInfo(ModelPath);
                return info.Exists && info.Length > 100_000_000;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Le fichier de voix livré dans « voices », à côté de l'exécutable. C'est
    /// ce dossier que KokoroSharp lit : sans lui, le modèle seul ne parle pas.
    /// </summary>
    public static string VoicePath => Path.Combine(AppContext.BaseDirectory, "voices", VoiceId + ".npy");

    /// <summary>Le modèle et sa voix : la synthèse locale peut vraiment parler.</summary>
    public static bool Ready => Installed && File.Exists(VoicePath);

    /// <summary>Télécharge le modèle une fois, dans le dossier de l'application.</summary>
    public static Task DownloadAsync(IProgress<string>? progress, CancellationToken token = default) =>
        Downloads.DownloadAsync(ModelUrl, ModelPath, progress, token, "Voix locale");

    /// <summary>
    /// La synthèse, écrite dans un WAV temporaire prêt à lire. Le moteur rend
    /// des échantillons PCM bruts : sans l'en-tête que pose SaveAudioToFile,
    /// WaveFileReader refuserait le fichier.
    /// </summary>
    public static async Task<string> RenderFileAsync(string text)
    {
        KokoroWavSynthesizer engine = await EngineAsync();
        byte[] pcm = await engine.SynthesizeAsync(text, Voice());
        string path = Path.Combine(Path.GetTempPath(), $"jarvis-voix-{Guid.NewGuid():N}.wav");
        KokoroWavSynthesizer.SaveAudioToFile(pcm, path);
        return path;
    }

    /// <summary>
    /// Le moteur ne se charge qu'une fois, à la première phrase : le modèle
    /// pèse 156 Mo et l'ouvrir au démarrage ralentirait tout le monde.
    /// </summary>
    private static Task<KokoroWavSynthesizer> EngineAsync()
    {
        lock (Gate)
        {
            if (_engine is not null)
            {
                return Task.FromResult(_engine);
            }
            return _loading ??= Task.Run(() =>
            {
                var engine = new KokoroWavSynthesizer(ModelPath);
                _engine = engine;
                return engine;
            });
        }
    }

    private static KokoroVoice Voice()
    {
        if (_voice is not null)
        {
            return _voice;
        }
        if (!File.Exists(VoicePath))
        {
            throw new InvalidOperationException(
                "voix française absente du dossier « voices » (réinstalle Jarvis)");
        }
        try
        {
            _voice = KokoroVoiceManager.GetVoice(VoiceId);
        }
        catch (Exception)
        {
            // Le paquet a changé de nom de voix : la première voix française
            // (préfixe « ff_ ») fait aussi l'affaire.
            _voice = KokoroVoiceManager.Voices.FirstOrDefault(voice =>
                voice.Name.StartsWith("ff_", StringComparison.OrdinalIgnoreCase));
        }
        return _voice ?? throw new InvalidOperationException(
            $"la voix française « {VoiceId} » est absente du paquet Kokoro");
    }
}
