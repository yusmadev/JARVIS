using NAudio.Wave;

namespace Jarvis.Core;

/// <summary>
/// Interruption pendant la réponse parlée : le micro surveille le niveau et
/// signale une voix nettement plus forte que le fond. Le fond comprend la voix
/// de Jarvis reprise par les haut-parleurs ; avec un casque il est quasi nul et
/// la première syllabe suffit. Rien n'est enregistré ni envoyé.
/// </summary>
public sealed class BargeIn : IDisposable
{
    private const int SampleRate = 16000;
    private const int History = 40;           // 40 blocs × 50 ms = 2 s de référence
    // Une toux, un éternuement ou un objet posé sur la table durent quelques
    // dizaines de millisecondes : 600 ms de voix continue sont exigés pour
    // qu'une interruption soit crue. Un vrai « attends » les dépasse toujours.
    private const int SustainBuffers = 12;    // 600 ms de voix continue
    private const int GraceMilliseconds = 700; // laisse la voix de Jarvis s'installer
    private const double MinimumLevel = 850;   // RMS minimal pour une vraie prise de parole
    private const double Ratio = 2.0;          // fois le niveau de fond médian

    private readonly object _lock = new();
    private readonly double[] _levels = new double[History];
    private readonly ManualResetEventSlim _closed = new(true);
    private WaveInEvent? _input;
    private int _levelsSeen;
    private int _loud;
    private int _triggered;
    private DateTime _armedAt;

    private static double _sensitivity = 1.0;

    /// <summary>
    /// Sensibilité réglée dans les réglages : 1 = défaut ; plus grand = plus
    /// sensible (seuil abaissé), plus petit = il faut parler plus fort.
    /// </summary>
    public static double Sensitivity
    {
        get => Volatile.Read(ref _sensitivity);
        set => Volatile.Write(ref _sensitivity, Math.Clamp(value, 0.2, 4));
    }

    /// <summary>
    /// À chaque bloc de 50 ms : niveau du micro, seuil calculé, détection. Sert à
    /// l'indicateur des réglages, qui montre pourquoi une prise de parole passe
    /// (ou pas) pendant la réponse.
    /// </summary>
    public static event Action<double, double, bool>? Monitored;

    /// <summary>Déclenché une fois par écoute quand une voix couvre la réponse.</summary>
    public event Action? Spoken;

    public bool Running
    {
        get
        {
            lock (_lock)
            {
                return _input is not null;
            }
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_input is not null)
            {
                return;
            }
            if (!_closed.Wait(2000))
            {
                return;
            }

            _levelsSeen = 0;
            Array.Clear(_levels);
            _loud = 0;
            _triggered = 0;
            _armedAt = DateTime.UtcNow.AddMilliseconds(GraceMilliseconds);

            var input = new WaveInEvent
            {
                WaveFormat = new WaveFormat(SampleRate, 16, 1),
                BufferMilliseconds = 50,
                NumberOfBuffers = 3,
            };
            input.DataAvailable += OnData;
            try
            {
                input.StartRecording();
            }
            catch (Exception)
            {
                input.DataAvailable -= OnData;
                input.Dispose();
                return;
            }
            _closed.Reset();
            _input = input;
        }
    }

    public void Stop()
    {
        WaveInEvent? input;
        lock (_lock)
        {
            input = _input;
            _input = null;
        }
        if (input is null)
        {
            // Rien à arrêter, ou arrêt déjà en cours : on attend qu'il finisse.
            _closed.Wait(2000);
            return;
        }
        input.DataAvailable -= OnData;
        try
        {
            input.StopRecording();
        }
        catch (Exception)
        {
            // Périphérique déjà arrêté.
        }
        input.Dispose();
        _closed.Set();
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (DateTime.UtcNow < _armedAt || Volatile.Read(ref _triggered) == 1)
        {
            return;
        }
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
        double rms = Math.Sqrt(sum / count);

        double background = Background();
        _levels[_levelsSeen % History] = rms;
        _levelsSeen++;

        double sensitivity = Math.Max(0.2, Sensitivity);
        double floor = MinimumLevel / sensitivity;
        double ratio = 1 + (Ratio - 1) / sensitivity;
        double threshold = Math.Max(floor, background * ratio);
        _loud = rms > threshold ? _loud + 1 : 0;

        // Un choc isolé (toux, micro tapé, porte) fait un pic très au-dessus
        // du reste : s'il porte presque toute l'énergie de la fenêtre, ce
        // n'est pas de la parole et on remet le compteur à zéro.
        bool now = _loud >= SustainBuffers && Spreads();
        Monitored?.Invoke(rms, threshold, now);
        if (!now)
        {
            return;
        }
        if (Interlocked.Exchange(ref _triggered, 1) == 1)
        {
            return;
        }
        _loud = 0;
        Spoken?.Invoke();
    }

    /// <summary>
    /// La voix remplit la fenêtre d'énergie de façon régulière ; une toux n'est
    /// qu'un pic. Si le bloc le plus fort pèse plus de la moitié du total, on
    /// considère que c'est un bruit court, pas quelqu'un qui parle.
    /// </summary>
    private bool Spreads()
    {
        int count = Math.Min(_levelsSeen, SustainBuffers);
        if (count < 2)
        {
            return false;
        }
        double sum = 0;
        double max = 0;
        for (int index = 1; index <= count; index++)
        {
            double level = _levels[(_levelsSeen - index) % History];
            sum += level;
            max = Math.Max(max, level);
        }
        // Un pic qui écrase le reste : toux, choc, micro cogné.
        return max < sum * 0.45;
    }

    /// <summary>Niveau médian récent : la voix de Jarvis y est incluse, une vraie prise de parole doit la dépasser.</summary>
    private double Background()
    {
        int count = Math.Min(_levelsSeen, History);
        if (count == 0)
        {
            return 0;
        }
        var copy = new double[count];
        Array.Copy(_levels, copy, count);
        Array.Sort(copy);
        return copy[count / 2];
    }

    public void Dispose() => Stop();
}
