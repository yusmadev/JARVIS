using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using NAudio.Wave;

namespace Jarvis.Core;

/// <summary>
/// Le mot d'activation « Hey Jarvis », détecté hors ligne par les modèles
/// openWakeWord : le micro tourne en fond, une petite fenêtre de 0,8 s est
/// classée toutes les 80 ms, et rien ne part sur le réseau avant la détection.
/// </summary>
public sealed class WakeWord : IDisposable
{
    private const int SampleRate = 16000;
    private const int ChunkSamples = 1280;

    private static readonly string[] ModelFiles =
    [
        "melspectrogram.onnx",
        "embedding_model.onnx",
        "hey_jarvis_v0.1.onnx",
    ];

    private const string ModelUrl =
        "https://github.com/dscripka/openWakeWord/releases/download/v0.5.1/";

    /// <summary>
    /// La file d'audio en attente. 64 blocs de 80 ms = 5,1 s de marge : sur un
    /// PC de lycée, une inférence ONNX peut dépasser les 80 ms d'un bloc, et une
    /// file trop courte perdait des blocs — donc des « Hey Jarvis » entiers.
    /// </summary>
    private const int QueueBlocks = 64;

    private readonly AppConfig _config;
    private readonly BlockingCollection<short[]> _queue =
        new(new ConcurrentQueue<short[]>(), QueueBlocks);
    private readonly object _stateLock = new();
    private readonly ManualResetEventSlim _closed = new(true);
    private WaveInEvent? _input;
    private CancellationTokenSource? _cts;
    private Thread? _worker;
    private DateTime _lastDetection = DateTime.MinValue;

    public WakeWord(AppConfig config)
    {
        _config = config;
    }

    /// <summary>Les trois modèles, ~3,7 Mo, dans %APPDATA%\Jarvis\wake.</summary>
    public static string Folder => Path.Combine(AppConfig.Folder, "wake");

    public static bool Installed => ModelFiles.All(name => File.Exists(Path.Combine(Folder, name)));

    public event Action? Detected;

    public bool Running
    {
        get
        {
            lock (_stateLock)
            {
                return _input is not null;
            }
        }
    }

    public string LastError { get; private set; } = "";

    public static async Task InstallAsync(IProgress<string>? progress = null,
        CancellationToken token = default)
    {
        Directory.CreateDirectory(Folder);
        foreach (string name in ModelFiles)
        {
            string target = Path.Combine(Folder, name);
            if (File.Exists(target))
            {
                continue;
            }
            progress?.Report($"Téléchargement du mot d'activation ({name})…");
            await Downloads.DownloadAsync(ModelUrl + name, target, progress, token, name + " ");
        }
        progress?.Report("Mot d'activation installé.");
    }

    public void Start()
    {
        if (Running)
        {
            return;
        }
        if (!Installed)
        {
            LastError = "Les modèles du mot d'activation ne sont pas encore téléchargés.";
            return;
        }

        // Une écoute précédente doit avoir rendu le micro : sinon deux WaveInEvent
        // se disputent le même périphérique et l'enregistrement échoue.
        if (!_closed.Wait(5000))
        {
            LastError = "L'écoute précédente n'a pas encore rendu le micro.";
            return;
        }

        while (_queue.TryTake(out _))
        {
            // Vide un éventuel reste de session précédente.
        }
        LastError = "";
        lock (_stateLock)
        {
            if (_cts is not null || _worker is not null)
            {
                return;
            }
            var cts = new CancellationTokenSource();
            CancellationToken token = cts.Token;
            var worker = new Thread(() => Listen(token))
            {
                IsBackground = true,
                Name = "Jarvis-HeyJarvis",
                // L'inférence doit passer devant le reste : sur un processeur
                // déjà chargé, un bloc traité trop tard laissait la file se
                // remplir et la détection devenait aléatoire.
                Priority = ThreadPriority.AboveNormal,
            };
            // Tout est posé avant le départ du thread : un Stop concurrent voit soit
            // rien, soit une écoute complète, jamais un état à moitié construit.
            _closed.Reset();
            _cts = cts;
            _worker = worker;
            worker.Start();
        }
    }

    /// <summary>
    /// Arrête l'écoute en fond et ne rend la main qu'une fois le micro réellement
    /// libéré : l'enregistrement de la question peut alors ouvrir le périphérique
    /// sans se heurter à la veille. Renvoie faux si le micro est resté pris.
    /// </summary>
    public bool Stop()
    {
        CancellationTokenSource? cts;
        Thread? worker;
        lock (_stateLock)
        {
            cts = _cts;
            _cts = null;
            worker = _worker;
            _worker = null;
        }
        if (cts is null && worker is null)
        {
            // Rien à arrêter, ou un arrêt déjà en cours : on attend qu'il finisse.
            return _closed.Wait(5000);
        }

        cts?.Cancel();
        // Coupe la capture tout de suite : le thread de fond n'a plus qu'à terminer,
        // et le périphérique est rendu même s'il tarde.
        WaveInEvent? input;
        lock (_stateLock)
        {
            input = _input;
        }
        try
        {
            input?.StopRecording();
        }
        catch (Exception)
        {
            // Périphérique déjà arrêté par le thread de fond.
        }
        worker?.Join(5000);
        bool released = _closed.Wait(5000);
        if (!released)
        {
            LastError = "Le micro de l'écoute en fond n'a pas pu être libéré.";
        }
        cts?.Dispose();
        return released;
    }

    /// <summary>
    /// Met un bloc dans la file. Si elle est pleine, on jette le plus ancien
    /// plutôt que le nouveau : le mot d'activation est toujours dans les blocs
    /// les plus récents, et jeter le dernier revenait à ignorer ce que le micro
    /// venait d'entendre.
    /// </summary>
    private void Enqueue(short[] samples)
    {
        if (_queue.TryAdd(samples))
        {
            return;
        }
        _queue.TryTake(out _);
        _queue.TryAdd(samples);
    }

    private void Listen(CancellationToken token)
    {
        WaveInEvent? input = null;
        try
        {
            using var detector = new WakeDetector(Folder);
            input = new WaveInEvent
            {
                WaveFormat = new WaveFormat(SampleRate, 16, 1),
                BufferMilliseconds = 80,
                // 8 tampons au lieu de 4 : le pilote a plus de place pour
                // attendre que le thread de détection se libère.
                NumberOfBuffers = 8,
            };
            input.DataAvailable += (_, e) =>
            {
                var samples = new short[e.BytesRecorded / 2];
                Buffer.BlockCopy(e.Buffer, 0, samples, 0, samples.Length * 2);
                Enqueue(samples);
            };
            input.StartRecording();
            lock (_stateLock)
            {
                _input = input;
            }

            float threshold = (float)Math.Clamp(_config.Wake.Threshold, 0.15, 0.95);
            // Le mot se prononce sur ~600 ms, soit sept ou huit blocs : garder le
            // meilleur score des cinq derniers évite de rater un pic coupé par le
            // découpage. Deux blocs de plus qu'avant, parce qu'un « Hey Jarvis »
            // dit vite passait parfois juste entre deux fenêtres.
            var recent = new Queue<float>();
            while (!token.IsCancellationRequested)
            {
                if (!_queue.TryTake(out short[]? chunk, 200))
                {
                    continue;
                }
                recent.Enqueue(detector.Push(chunk));
                while (recent.Count > 5)
                {
                    recent.Dequeue();
                }
                float score = recent.Max();
                if (score < threshold)
                {
                    continue;
                }
                // Un « Hey Jarvis » répété juste après doit repasser : 1,2 s suffit
                // pour ne pas relancer deux fois la même phrase.
                if ((DateTime.UtcNow - _lastDetection).TotalSeconds < 1.2)
                {
                    continue;
                }
                _lastDetection = DateTime.UtcNow;
                Detected?.Invoke();
            }
        }
        catch (Exception ex)
        {
            LastError = "Micro indisponible pour « Hey Jarvis » : " + ex.Message;
        }
        finally
        {
            try
            {
                input?.StopRecording();
            }
            catch (Exception)
            {
                // Périphérique déjà arrêté.
            }
            input?.Dispose();
            lock (_stateLock)
            {
                _input = null;
            }
            _closed.Set();
        }
    }

    /// <summary>
    /// Note de test : enregistre le micro quelques secondes et renvoie la meilleure
    /// probabilité de « Hey Jarvis ». Le périphérique est rendu avant le retour.
    /// </summary>
    /// <summary>
    /// Contrôle sans micro : envoie un signal synthétique dans les trois réseaux
    /// et vérifie qu'ils produisent bien cinq trames par bloc et un score.
    /// </summary>
    public static string SelfCheck()
    {
        if (!Installed)
        {
            return "Les modèles du mot d'activation ne sont pas téléchargés.";
        }
        using var detector = new WakeDetector(Folder);
        var random = new Random(7);
        var chunk = new short[ChunkSamples];
        float best = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        const int steps = 40;
        for (int step = 0; step < steps; step++)
        {
            for (int index = 0; index < chunk.Length; index++)
            {
                double time = (step * chunk.Length + index) / 16000.0;
                double speech = 0.25 * Math.Sin(2 * Math.PI * 180 * time) *
                                (1 + Math.Sin(2 * Math.PI * 3 * time));
                double noise = 0.02 * (random.NextDouble() * 2 - 1);
                chunk[index] = (short)(Math.Clamp(speech + noise, -1, 1) * short.MaxValue * 0.5);
            }
            best = Math.Max(best, detector.Push(chunk));
        }
        watch.Stop();
        return $"{steps} blocs de 80 ms, {detector.FramesLastPush} trames au dernier bloc, " +
               $"meilleur score {best:F3}, {watch.ElapsedMilliseconds} ms au total.";
    }

    /// <summary>
    /// Suit le score en direct, pour régler le seuil en parlant : chaque bloc de
    /// 80 ms remonte sa probabilité, sans couper l'application.
    /// </summary>
    public static WakeMeter StartMeter(Action<float> onScore) => new(onScore);

    public static Task<float> MeasureAsync(TimeSpan duration, CancellationToken token = default)
    {
        if (!Installed)
        {
            throw new InvalidOperationException(
                "Les modèles du mot d'activation ne sont pas encore téléchargés.");
        }
        return Task.Run(() =>
        {
            using var detector = new WakeDetector(Folder);
            using var queue = new BlockingCollection<short[]>(new ConcurrentQueue<short[]>(), 32);
            using var input = new WaveInEvent
            {
                WaveFormat = new WaveFormat(SampleRate, 16, 1),
                BufferMilliseconds = 80,
                NumberOfBuffers = 4,
            };
            input.DataAvailable += (_, e) =>
            {
                var samples = new short[e.BytesRecorded / 2];
                Buffer.BlockCopy(e.Buffer, 0, samples, 0, samples.Length * 2);
                try
                {
                    queue.TryAdd(samples);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                {
                    // File fermée : le test se termine.
                }
            };

            float best = 0;
            input.StartRecording();
            try
            {
                DateTime end = DateTime.UtcNow + duration;
                while (DateTime.UtcNow < end && !token.IsCancellationRequested)
                {
                    if (queue.TryTake(out short[]? chunk, 200))
                    {
                        best = Math.Max(best, detector.Push(chunk));
                    }
                }
            }
            finally
            {
                try
                {
                    input.StopRecording();
                }
                catch (Exception)
                {
                    // Déjà arrêté.
                }
            }
            return best;
        }, token);
    }

    public void Dispose() => Stop();
}

/// <summary>
/// Le suivi en direct du score, sur le même pipeline que la détection : sert à
/// voir ce que le micro entend pendant qu'on prononce « Hey Jarvis ».
/// </summary>
public sealed class WakeMeter : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly BlockingCollection<short[]> _queue =
        new(new ConcurrentQueue<short[]>(), 32);
    private readonly Thread _worker;
    private WaveInEvent? _input;

    internal WakeMeter(Action<float> onScore)
    {
        _worker = new Thread(() => Listen(onScore))
        {
            IsBackground = true,
            Name = "Jarvis-WakeMeter",
        };
        _worker.Start();
    }

    public string LastError { get; private set; } = "";

    private void Listen(Action<float> onScore)
    {
        try
        {
            using var detector = new WakeDetector(WakeWord.Folder);
            _input = new WaveInEvent
            {
                WaveFormat = new WaveFormat(16000, 16, 1),
                BufferMilliseconds = 80,
                NumberOfBuffers = 4,
            };
            _input.DataAvailable += (_, e) =>
            {
                var samples = new short[e.BytesRecorded / 2];
                Buffer.BlockCopy(e.Buffer, 0, samples, 0, samples.Length * 2);
                try
                {
                    _queue.TryAdd(samples);
                }
                catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException)
                {
                    // File fermée : le suivi se termine.
                }
            };
            _input.StartRecording();
            while (!_cts.IsCancellationRequested)
            {
                if (_queue.TryTake(out short[]? chunk, 150))
                {
                    onScore(detector.Push(chunk));
                }
            }
        }
        catch (Exception error)
        {
            LastError = error.Message;
            onScore(0);
        }
        finally
        {
            try
            {
                _input?.StopRecording();
            }
            catch (Exception)
            {
                // Périphérique déjà arrêté.
            }
            _input?.Dispose();
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _worker.Join(4000);
        _cts.Dispose();
    }
}

/// <summary>
/// Les trois réseaux d'openWakeWord, enchaînés comme dans la version Python :
/// mél-spectrogramme → empreinte vocale (96 valeurs) → probabilité du mot.
/// </summary>
internal sealed class WakeDetector : IDisposable
{
    private const int SampleRate = 16000;
    private const int ChunkSamples = 1280;
    private const int MelBins = 32;
    private const int Window = 76;
    private const int EmbeddingValues = 96;
    private const int FeatureFrames = 16;
    private const int MelMaxRows = 970;

    private readonly InferenceSession _mel;
    private readonly InferenceSession _embedding;
    private readonly InferenceSession _wake;
    private readonly string _melInput;
    private readonly string _embeddingInput;
    private readonly string _wakeInput;
    private readonly float[] _carry = new float[480];
    private readonly List<float[]> _melRows = new();
    private readonly Queue<float[]> _features = new();
    private int _warmup;

    public WakeDetector(string folder)
    {
        var options = new SessionOptions { InterOpNumThreads = 1, IntraOpNumThreads = 1 };
        _mel = new InferenceSession(Path.Combine(folder, "melspectrogram.onnx"), options);
        _embedding = new InferenceSession(Path.Combine(folder, "embedding_model.onnx"), options);
        _wake = new InferenceSession(Path.Combine(folder, "hey_jarvis_v0.1.onnx"), options);
        _melInput = _mel.InputMetadata.Keys.First();
        _embeddingInput = _embedding.InputMetadata.Keys.First();
        _wakeInput = _wake.InputMetadata.Keys.First();

        // Amorçage : un spectrogramme neutre, comme openWakeWord au démarrage.
        for (int row = 0; row < Window; row++)
        {
            _melRows.Add(NeutralRow());
        }
        float[] neutral = Embed(_melRows);
        for (int frame = 0; frame < FeatureFrames; frame++)
        {
            _features.Enqueue(neutral);
        }
    }

    private static float[] NeutralRow() => Enumerable.Repeat(2f, MelBins).ToArray();

    /// <summary>Ajoute un bloc de 80 ms et renvoie la probabilité du mot (0–1).</summary>
    /// <summary>Nombre de trames produites par le dernier bloc (5 attendues).</summary>
    public int FramesLastPush { get; private set; }

    public float Push(short[] samples)
    {
        // Fenêtre fixe de 1 760 échantillons : les 480 de recouvrement puis les
        // 1 280 du bloc. Une longueur variable décalait le spectrogramme par
        // rapport au son et rendait les scores trop bas pour être fiables.
        var window = new float[ChunkSamples + 480];
        Array.Copy(_carry, window, _carry.Length);
        int count = Math.Min(samples.Length, ChunkSamples);
        Array.Copy(samples, 0, window, 480, count);
        Array.Copy(window, window.Length - _carry.Length, _carry, 0, _carry.Length);

        using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> mel = _mel.Run(
            [NamedOnnxValue.CreateFromTensor(_melInput,
                new DenseTensor<float>(window, [1, ChunkSamples + 480]))]))
        {
            Tensor<float> output = mel[0].AsTensor<float>();
            // Forme réelle : 1×1×trames×bandes (le modèle ajoute une dimension).
            ReadOnlySpan<int> shape = output.Dimensions;
            int frames = shape.Length >= 2 ? shape[^2] : 1;
            FramesLastPush = frames;
            float[] flat = output.ToArray();
            int first = Math.Max(0, frames - 8);
            for (int frame = first; frame < frames; frame++)
            {
                var row = new float[MelBins];
                for (int bin = 0; bin < MelBins; bin++)
                {
                    row[bin] = flat[frame * MelBins + bin] / 10f + 2f;
                }
                _melRows.Add(row);
            }
            if (_melRows.Count > MelMaxRows)
            {
                _melRows.RemoveRange(0, _melRows.Count - MelMaxRows);
            }
        }

        _features.Enqueue(Embed(_melRows));
        while (_features.Count > 120)
        {
            _features.Dequeue();
        }

        // Deux blocs d'amorçage : le temps que le spectrogramme contienne du vrai son.
        if (_warmup++ < 2)
        {
            return 0f;
        }
        return Score();
    }

    private float[] Embed(List<float[]> rows)
    {
        int count = Math.Min(rows.Count, Window);
        var data = new float[Window * MelBins];
        int offset = (Window - count) * MelBins;
        for (int index = 0; index < count; index++)
        {
            Array.Copy(rows[rows.Count - count + index], 0, data, offset + index * MelBins, MelBins);
        }

        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> result = _embedding.Run(
            [NamedOnnxValue.CreateFromTensor(_embeddingInput,
                new DenseTensor<float>(data, [1, Window, MelBins, 1]))]);
        float[] values = result[0].AsTensor<float>().ToArray();
        var embedding = new float[EmbeddingValues];
        Array.Copy(values, embedding, Math.Min(values.Length, EmbeddingValues));
        return embedding;
    }

    private float Score()
    {
        float[][] features = _features.ToArray();
        int count = Math.Min(features.Length, FeatureFrames);
        var data = new float[FeatureFrames * EmbeddingValues];
        int offset = (FeatureFrames - count) * EmbeddingValues;
        for (int index = 0; index < count; index++)
        {
            Array.Copy(features[features.Length - count + index], 0, data,
                offset + index * EmbeddingValues, EmbeddingValues);
        }

        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> result = _wake.Run(
            [NamedOnnxValue.CreateFromTensor(_wakeInput,
                new DenseTensor<float>(data, [1, FeatureFrames, EmbeddingValues]))]);
        float[] scores = result[0].AsTensor<float>().ToArray();
        return scores.Length == 0 ? 0f : scores[0];
    }

    public void Dispose()
    {
        _mel.Dispose();
        _embedding.Dispose();
        _wake.Dispose();
    }
}
