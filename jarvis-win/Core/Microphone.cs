using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using NAudio.Wave;

namespace Jarvis.Core;

/// <summary>Enregistre le micro en 16 kHz mono et fait transcrire par Whisper (Groq).</summary>
public sealed class Microphone : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };

    private const double VoiceLevel = 700; // amplitude RMS au-dessus de laquelle on parle
    private WaveInEvent? _input;
    private WaveFileWriter? _writer;
    private string? _path;
    private DateTime _lastVoiceAt;
    private bool _heardVoice;

    public bool IsRecording => _input is not null;

    public void Start()
    {
        if (_input is not null)
        {
            return;
        }
        _heardVoice = false;
        _lastVoiceAt = DateTime.UtcNow;
        _path = Path.Combine(Path.GetTempPath(), $"jarvis-{Guid.NewGuid():N}.wav");
        _writer = new WaveFileWriter(_path, new WaveFormat(16000, 16, 1));
        _input = new WaveInEvent
        {
            WaveFormat = new WaveFormat(16000, 16, 1),
            BufferMilliseconds = 50,
        };
        _input.DataAvailable += OnData;
        try
        {
            _input.StartRecording();
        }
        catch
        {
            Stop();
            TryDelete(_path);
            _path = null;
            throw;
        }
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        _writer?.Write(e.Buffer, 0, e.BytesRecorded);

        int count = e.BytesRecorded / 2;
        if (count == 0)
        {
            return;
        }
        double sum = 0;
        for (int index = 0; index < count; index++)
        {
            short sample = BitConverter.ToInt16(e.Buffer, index * 2);
            sum += (double)sample * sample;
        }
        if (Math.Sqrt(sum / count) > VoiceLevel)
        {
            _heardVoice = true;
            _lastVoiceAt = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Enregistre jusqu'au silence qui suit la phrase, ou jusqu'au délai maximal :
    /// utilisé après « Hey Jarvis » pour ne pas laisser le micro ouvert.
    /// </summary>
    public async Task RecordUntilSilenceAsync(TimeSpan max, TimeSpan silence,
        CancellationToken token = default)
    {
        if (_input is null)
        {
            return;
        }
        DateTime started = DateTime.UtcNow;
        while (_input is not null && !token.IsCancellationRequested)
        {
            await Task.Delay(60, token);
            DateTime now = DateTime.UtcNow;
            if (now - started >= max)
            {
                return;
            }
            if (_heardVoice && now - _lastVoiceAt >= silence)
            {
                return;
            }
            if (!_heardVoice && now - started >= TimeSpan.FromSeconds(5))
            {
                return;
            }
        }
    }

    /// <summary>Arrête l'enregistrement et renvoie le texte transcrit.</summary>
    public async Task<string> StopAndTranscribeAsync(string groqKey, CancellationToken token = default)
    {
        Stop();
        if (_path is null || !File.Exists(_path))
        {
            return "";
        }
        if (string.IsNullOrWhiteSpace(groqKey))
        {
            File.Delete(_path);
            throw new InvalidOperationException(
                "Pour parler, il faut une clé Groq (transcription Whisper) : écris ta question au clavier en attendant, ou ajoute la clé dans les réglages.");
        }

        try
        {
            byte[] audio = await File.ReadAllBytesAsync(_path, token);
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(audio);
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "audio.wav");
            form.Add(new StringContent("whisper-large-v3-turbo"), "model");
            form.Add(new StringContent("fr"), "language");
            form.Add(new StringContent("json"), "response_format");

            using var request = new HttpRequestMessage(HttpMethod.Post,
                "https://api.groq.com/openai/v1/audio/transcriptions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", groqKey);
            request.Content = form;

            using HttpResponseMessage response = await Http.SendAsync(request, token);
            string body = await response.Content.ReadAsStringAsync(token);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Transcription impossible (HTTP {(int)response.StatusCode}).");
            }
            using JsonDocument doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("text", out JsonElement text)
                ? text.GetString()?.Trim() ?? ""
                : "";
        }
        finally
        {
            TryDelete(_path);
            _path = null;
        }
    }

    private void Stop()
    {
        if (_input is not null)
        {
            try
            {
                _input.StopRecording();
            }
            catch (Exception)
            {
                // Périphérique déjà coupé.
            }
            _input.DataAvailable -= OnData;
            _input.Dispose();
            _input = null;
        }
        _writer?.Dispose();
        _writer = null;
    }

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
        if (_path is not null)
        {
            TryDelete(_path);
            _path = null;
        }
    }
}
