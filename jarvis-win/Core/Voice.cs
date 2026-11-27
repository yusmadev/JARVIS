using System.IO;
using System.Net.Http;
using System.Speech.Synthesis;
using System.Text;
using System.Text.Json;
using NAudio.Wave;

namespace Jarvis.Core;

public static class VoiceEngines
{
    /// <summary>Voix neuronales gratuites du service de lecture d'Edge.</summary>
    public const string Neural = "edge";
    public const string Windows = "windows";
    public const string ElevenLabs = "elevenlabs";
}

/// <summary>
/// Les voix de Jarvis : Windows (voix modernes hors ligne, repli SAPI) ou
/// ElevenLabs (cloud). La sortie audio passe par NAudio, sauf pour le repli SAPI
/// qui lit directement.
///
/// Les phrases arrivent au fil de la réponse : la file les lit dans l'ordre et
/// la première commence à parler pendant que la suite se prépare.
/// </summary>
public sealed class Voice : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    private readonly AppConfig _config;
    private readonly SecretStore _secrets;
    private readonly SpeechSynthesizer _synth = new();
    private readonly object _audioLock = new();
    private readonly object _queueLock = new();
    private readonly Queue<string> _queue = new();
    private TaskCompletionSource _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _streamOpen;
    private WaveOutEvent? _output;
    private int _generation;
    private bool _pumping;
    private string? _apiVoice;

    public Voice(AppConfig config, SecretStore secrets)
    {
        _config = config;
        _secrets = secrets;
    }

    public event Action<bool>? SpeakingChanged;

    /// <summary>Le texte d'une phrase qui commence à être prononcée (synchronisation du tableau).</summary>
    public event Action<string>? Utterance;

    /// <summary>Un échec de moteur de voix vient d'être enregistré.</summary>
    public event Action? ErrorChanged;

    public bool IsSpeaking { get; private set; }

    /// <summary>Dernier échec d'un moteur de voix, affiché dans les réglages.</summary>
    public string LastError { get; private set; } = "";

    public IReadOnlyList<string> InstalledVoices()
    {
        try
        {
            return _synth.GetInstalledVoices()
                .Where(v => v.Enabled)
                .Select(v => v.VoiceInfo.Name)
                .ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>Remplace toute lecture en cours par ce texte.</summary>
    public void Speak(string text)
    {
        if (!_config.Voice.Enabled || string.IsNullOrWhiteSpace(text))
        {
            return;
        }
        Stop();
        LastError = "";
        Enqueue(text);
    }

    /// <summary>
    /// Une réponse est en cours d'écriture : les phrases vont arriver par à-coups.
    /// La voix reste donc « en train de parler » même entre deux phrases, au lieu
    /// de clignoter vers le repos à chaque file vide.
    /// </summary>
    public void BeginSpeech()
    {
        lock (_queueLock)
        {
            _streamOpen = true;
        }
    }

    /// <summary>La réponse est terminée : la voix s'arrêtera après la dernière phrase.</summary>
    public void EndSpeech()
    {
        TaskCompletionSource wake;
        lock (_queueLock)
        {
            _streamOpen = false;
            wake = _wake;
        }
        wake.TrySetResult();
    }

    /// <summary>
    /// Ajoute une phrase à la suite de ce qui est déjà en train d'être lu.
    /// C'est ce qui permet de commencer à parler avant la fin de la réponse.
    /// </summary>
    public void SpeakQueued(string text)
    {
        if (!_config.Voice.Enabled || string.IsNullOrWhiteSpace(text))
        {
            return;
        }
        lock (_queueLock)
        {
            _queue.Enqueue(text);
            _wake.TrySetResult();
        }
        StartPumpIfIdle();
    }

    private void StartPumpIfIdle()
    {
        int generation;
        lock (_queueLock)
        {
            if (_pumping)
            {
                return;
            }
            _pumping = true;
            generation = ++_generation;
        }
        SetSpeaking(true);
        _ = PumpAsync(generation);
    }

    private void Enqueue(string text)
    {
        lock (_queueLock)
        {
            _queue.Enqueue(text);
            _wake.TrySetResult();
        }
        StartPumpIfIdle();
    }

    private async Task PumpAsync(int generation)
    {
        try
        {
            while (true)
            {
                string? next;
                Task? wait;
                lock (_queueLock)
                {
                    if (generation != _generation)
                    {
                        return;
                    }
                    if (_queue.Count > 0)
                    {
                        next = _queue.Dequeue();
                        wait = null;
                    }
                    else if (!_streamOpen)
                    {
                        return;
                    }
                    else
                    {
                        // La suite de la réponse n'est pas encore là : on garde
                        // l'état « parle » et on attend la phrase suivante.
                        next = null;
                        _wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        wait = _wake.Task;
                    }
                }
                if (wait is not null)
                {
                    await wait;
                    continue;
                }
                Utterance?.Invoke(next!);
                try
                {
                    await SpeakOneAsync(next!, generation);
                }
                catch (Exception ex)
                {
                    Fail("Voix : " + ex.Message);
                }
            }
        }
        finally
        {
            bool finished;
            lock (_queueLock)
            {
                finished = generation == _generation;
                if (finished)
                {
                    _pumping = false;
                }
            }
            if (finished)
            {
                SetSpeaking(false);
            }
        }
    }

    private async Task SpeakOneAsync(string text, int generation)
    {
        if (_config.Voice.Engine == VoiceEngines.Neural)
        {
            try
            {
                await SpeakNeuralAsync(text, generation);
                return;
            }
            catch (Exception ex)
            {
                Fail("Voix naturelle : " + ex.Message);
                if (generation != _generation)
                {
                    return;
                }
            }
        }

        if (_config.Voice.Engine == VoiceEngines.ElevenLabs &&
            !string.IsNullOrWhiteSpace(_secrets.Get("elevenlabs")))
        {
            try
            {
                await SpeakElevenLabsAsync(text, generation);
                return;
            }
            catch (Exception ex)
            {
                Fail("ElevenLabs : " + ex.Message);
                if (generation != _generation)
                {
                    return;
                }
            }
        }

        try
        {
            await SpeakSystemAsync(text, generation);
            return;
        }
        catch (Exception ex)
        {
            Fail("Voix Windows : " + ex.Message);
            if (generation != _generation)
            {
                return;
            }
        }

        // Dernier recours : les voix SAPI historiques, toujours présentes.
        await SpeakWindowsAsync(text, generation);
    }

    /// <summary>Une voix neuronale gratuite (Denise, Henri…), lue en ligne.</summary>
    private async Task SpeakNeuralAsync(string text, int generation)
    {
        byte[] audio = await EdgeTts.RenderAsync(text, _config.Voice.VoiceName, _config.Voice.Rate);
        if (generation != _generation || audio.Length == 0)
        {
            return;
        }
        string path = TempFile(".mp3");
        try
        {
            await File.WriteAllBytesAsync(path, audio);
            if (generation != _generation)
            {
                TryDelete(path);
                return;
            }
            await PlayFileAsync(path, generation);
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    /// <summary>La voix moderne de Windows (Julie, Paul…), rendue en WAV hors ligne.</summary>
    private async Task SpeakSystemAsync(string text, int generation)
    {
        byte[] wav = await SystemVoices.RenderAsync(text, _config.Voice.VoiceName, _config.Voice.Rate);
        if (generation != _generation || wav.Length == 0)
        {
            return;
        }
        string path = TempFile(".wav");
        try
        {
            await File.WriteAllBytesAsync(path, wav);
            if (generation != _generation)
            {
                TryDelete(path);
                return;
            }
            await PlayFileAsync(path, generation);
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    public void Stop()
    {
        _generation++;
        TaskCompletionSource wake;
        lock (_queueLock)
        {
            _queue.Clear();
            _pumping = false;
            _streamOpen = false;
            wake = _wake;
        }
        wake.TrySetResult();
        try
        {
            _synth.SpeakAsyncCancelAll();
        }
        catch (Exception)
        {
            // Rien à annuler.
        }

        WaveOutEvent? output;
        lock (_audioLock)
        {
            output = _output;
            _output = null;
        }
        try
        {
            output?.Stop();
        }
        catch (Exception)
        {
            // Périphérique déjà arrêté.
        }
        SetSpeaking(false);
    }

    private async Task SpeakWindowsAsync(string text, int generation)
    {
        if (generation != _generation)
        {
            return;
        }
        try
        {
            _synth.Rate = Math.Clamp(_config.Voice.Rate, -4, 4);
            string wanted = _config.Voice.VoiceName;
            if (string.IsNullOrWhiteSpace(wanted))
            {
                string? french = InstalledVoices().FirstOrDefault(v =>
                    v.Contains("fr-FR", StringComparison.OrdinalIgnoreCase) ||
                    v.Contains("French", StringComparison.OrdinalIgnoreCase));
                wanted = french ?? "";
            }
            if (!string.IsNullOrWhiteSpace(wanted))
            {
                _synth.SelectVoice(wanted);
            }

            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnCompleted(object? sender, SpeakCompletedEventArgs args) => done.TrySetResult();
            _synth.SpeakCompleted += OnCompleted;
            try
            {
                _synth.SpeakAsyncCancelAll();
                _synth.SpeakAsync(text);
                await done.Task.WaitAsync(TimeSpan.FromMinutes(3));
            }
            finally
            {
                _synth.SpeakCompleted -= OnCompleted;
            }
        }
        catch (Exception ex)
        {
            // Voix absente ou occupée : l'écrit reste lisible, on n'interrompt pas la réponse.
            Fail("Voix Windows : " + ex.Message);
        }
    }

    private async Task SpeakElevenLabsAsync(string text, int generation)
    {
        byte[] audio = await RequestElevenAsync(text);
        if (generation != _generation || audio.Length == 0)
        {
            return;
        }
        string path = TempFile(".mp3");
        try
        {
            await File.WriteAllBytesAsync(path, audio);
            if (generation != _generation)
            {
                TryDelete(path);
                return;
            }
            await PlayFileAsync(path, generation);
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    /// <summary>
    /// Demande l'audio à ElevenLabs. Si le modèle ou la voix sont refusés
    /// (offre gratuite, voix retirée du catalogue), on réessaie avec une voix
    /// du compte et un modèle plus récent. L'échec, lui, remonte tel quel.
    /// </summary>
    private async Task<byte[]> RequestElevenAsync(string text)
    {
        string voice = string.IsNullOrWhiteSpace(_config.Voice.ElevenVoiceId)
            ? _apiVoice ??= await FirstVoiceAsync()
            : _config.Voice.ElevenVoiceId.Trim();

        (byte[]? audio, string error, int status) =
            await PostSpeechAsync(voice, "eleven_multilingual_v2", text);
        if (audio is not null)
        {
            return audio;
        }

        if (status is 400 or 404 or 422)
        {
            string fallbackVoice = _apiVoice ??= await FirstVoiceAsync();
            (audio, error, status) = await PostSpeechAsync(fallbackVoice, "eleven_turbo_v2_5", text);
            if (audio is not null)
            {
                return audio;
            }
        }
        throw new InvalidOperationException(error);
    }

    private async Task<(byte[]? Audio, string Error, int Status)> PostSpeechAsync(
        string voice, string model, string text)
    {
        string url = $"https://api.elevenlabs.io/v1/text-to-speech/{Uri.EscapeDataString(voice)}" +
                     "?output_format=mp3_44100_128";
        string payload = JsonSerializer.Serialize(new
        {
            text,
            model_id = model,
            voice_settings = new { stability = 0.45, similarity_boost = 0.75 },
        });

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("xi-api-key", _secrets.Get("elevenlabs"));
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await Http.SendAsync(request);
        if (response.IsSuccessStatusCode)
        {
            return (await response.Content.ReadAsByteArrayAsync(), "", (int)response.StatusCode);
        }

        string body = await response.Content.ReadAsStringAsync();
        return (null, $"HTTP {(int)response.StatusCode} — {ApiMessage(body)}", (int)response.StatusCode);
    }

    /// <summary>La première voix du compte, pour ne pas dépendre d'un identifiant fixe.</summary>
    private async Task<string> FirstVoiceAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.elevenlabs.io/v1/voices");
        request.Headers.Add("xi-api-key", _secrets.Get("elevenlabs"));
        using HttpResponseMessage response = await Http.SendAsync(request);
        string body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"lecture des voix impossible (HTTP {(int)response.StatusCode} — {ApiMessage(body)})");
        }

        using JsonDocument document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("voices", out JsonElement voices) ||
            voices.ValueKind != JsonValueKind.Array || voices.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("le compte n'a aucune voix disponible");
        }

        string? chosen = null;
        foreach (JsonElement entry in voices.EnumerateArray())
        {
            string? id = entry.TryGetProperty("voice_id", out JsonElement idNode)
                ? idNode.GetString() : null;
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }
            chosen ??= id;
            string language = entry.TryGetProperty("labels", out JsonElement labels) &&
                              labels.TryGetProperty("language", out JsonElement lang)
                ? lang.GetString() ?? "" : "";
            if (language.StartsWith("fr", StringComparison.OrdinalIgnoreCase))
            {
                chosen = id;
                break;
            }
        }
        return chosen ?? throw new InvalidOperationException("le compte n'a aucune voix disponible");
    }

    /// <summary>Le message lisible d'une erreur ElevenLabs (JSON API).</summary>
    private static string ApiMessage(string body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement detail = document.RootElement;
            if (detail.TryGetProperty("detail", out JsonElement node))
            {
                detail = node;
            }
            if (detail.ValueKind == JsonValueKind.String)
            {
                return Shorten(detail.GetString());
            }
            if (detail.ValueKind == JsonValueKind.Object &&
                detail.TryGetProperty("message", out JsonElement message))
            {
                return Shorten(message.GetString());
            }
        }
        catch (JsonException)
        {
            // Corps non JSON : on affiche le début brut.
        }
        return Shorten(body);
    }

    private static string Shorten(string? text)
    {
        text = text?.Replace('\n', ' ').Replace('\r', ' ').Trim() ?? "";
        if (text.Length == 0)
        {
            return "réponse vide";
        }
        return text.Length <= 160 ? text : text[..157] + "…";
    }

    private void Fail(string message)
    {
        LastError = message;
        ErrorChanged?.Invoke();
    }

    /// <summary>Lit un fichier audio et attend la fin (ou l'arrêt demandé).</summary>
    private async Task PlayFileAsync(string path, int generation)
    {
        if (generation != _generation)
        {
            TryDelete(path);
            return;
        }

        WaveStream reader;
        try
        {
            reader = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                ? new WaveFileReader(path)
                : new MediaFoundationReader(path);
        }
        catch (Exception ex)
        {
            TryDelete(path);
            throw new InvalidOperationException("lecture audio : " + ex.Message, ex);
        }

        var output = new WaveOutEvent { DesiredLatency = 150 };
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, _) =>
        {
            try
            {
                output.Dispose();
                reader.Dispose();
            }
            catch (Exception)
            {
                // Périphérique déjà libéré.
            }
            TryDelete(path);
            done.TrySetResult();
        };

        lock (_audioLock)
        {
            _output = output;
        }
        output.Init(reader);
        output.Play();
        await done.Task;
        lock (_audioLock)
        {
            if (ReferenceEquals(_output, output))
            {
                _output = null;
            }
        }
    }

    private void SetSpeaking(bool speaking)
    {
        if (IsSpeaking == speaking)
        {
            return;
        }
        IsSpeaking = speaking;
        SpeakingChanged?.Invoke(speaking);
    }

    private static string TempFile(string extension) =>
        Path.Combine(Path.GetTempPath(), $"jarvis-voix-{Guid.NewGuid():N}{extension}");

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Fichier temporaire : Windows le nettoiera.
        }
    }

    public void Dispose()
    {
        Stop();
        _synth.Dispose();
    }
}
