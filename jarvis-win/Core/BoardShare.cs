using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>
/// Le partage du tableau entre deux postes du lycée : l'hôte écoute, affiche un
/// code à six chiffres, et envoie le document entier à chaque changement ; le
/// spectateur le reçoit et le suit. Pas de journal d'opérations à rejouer : un
/// tableau tient en quelques dizaines de kilo-octets, un envoi complet est plus
/// simple et se rétablit tout seul après une coupure.
/// </summary>
public sealed class BoardShare : IDisposable
{
    private const int Port = 47811;

    private readonly TcpListener? _listener;
    private readonly string _code;
    private readonly int _port;
    private readonly List<TcpClient> _guests = [];
    private readonly object _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private BoardDocument _document = BoardDocument.Empty;
    private int _revision;
    private bool _disposed;

    private BoardShare(TcpListener? listener, string code, bool host, int port)
    {
        _listener = listener;
        _code = code;
        _port = port;
        IsHost = host;
        Reply(host ? "En attente d'un élève…" : "Connexion…");
    }

    /// <summary>Un changement reçu d'un autre poste.</summary>
    public event Action<BoardDocument>? DocumentReceived;

    /// <summary>Un message court pour la barre d'état.</summary>
    public event Action<string>? StatusChanged;

    public bool IsHost { get; }

    /// <summary>Le code à communiquer aux élèves (hôte seulement).</summary>
    public string Code => _code;

    /// <summary>Ouvre l'écoute. Le code est tiré au hasard à chaque session.</summary>
    public static BoardShare StartHost(int port = Port)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        var share = new BoardShare(listener, NewCode(), host: true, port);
        _ = share.AcceptAsync();
        return share;
    }

    /// <summary>Rejoint un poste qui partage, et suit son tableau.</summary>
    public static BoardShare StartGuest(string address, string code, int port = Port)
    {
        var share = new BoardShare(null, code.Trim(), host: false, port);
        _ = share.FollowAsync(address);
        return share;
    }

    /// <summary>Le code visible : six chiffres, jamais commençant par zéro.</summary>
    public static string NewCode()
    {
        int value = Random.Shared.Next(100000, 1000000);
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Publie le tableau courant vers les spectateurs.</summary>
    public void Publish(BoardDocument document)
    {
        if (!IsHost || _disposed)
        {
            return;
        }
        lock (_gate)
        {
            _document = document;
            _revision++;
        }
        Broadcast();
    }

    private void Broadcast()
    {
        string payload;
        lock (_gate)
        {
            payload = Frame(new
            {
                t = "doc",
                rev = _revision,
                doc = DocumentPayload(_document),
            }) + "\n";
        }

        List<TcpClient> guests;
        lock (_gate)
        {
            guests = _guests.ToList();
        }
        foreach (TcpClient guest in guests)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(payload);
                guest.GetStream().Write(bytes, 0, bytes.Length);
            }
            catch (IOException)
            {
                Drop(guest);
            }
            catch (ObjectDisposedException)
            {
                Drop(guest);
            }
        }
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested && _listener is not null)
        {
            TcpClient guest;
            try
            {
                guest = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }
            _ = ServeAsync(guest);
        }
    }

    /// <summary>Un spectateur qui arrive reçoit d'abord le code, puis le tableau.</summary>
    private async Task ServeAsync(TcpClient guest)
    {
        try
        {
            using var reader = new StreamReader(guest.GetStream(), Encoding.UTF8);
            string? hello = await reader.ReadLineAsync();
            if (hello is null || !Matches(hello))
            {
                guest.Dispose();
                return;
            }

            lock (_gate)
            {
                _guests.Add(guest);
            }
            Reply("Élève connecté : le tableau suit.");

            lock (_gate)
            {
                if (_document.Shapes.Count > 0)
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(Frame(new
                    {
                        t = "doc",
                        rev = _revision,
                        doc = DocumentPayload(_document),
                    }) + "\n");
                    guest.GetStream().Write(bytes, 0, bytes.Length);
                }
            }

            // On garde le flux ouvert : les envois partent de Publish.
            byte[] buffer = new byte[1];
            while (!_stop.IsCancellationRequested && await guest.GetStream().ReadAsync(buffer) > 0)
            {
            }
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            Drop(guest);
        }
    }

    /// <summary>Le spectateur : se connecte, valide le code, puis suit les envois.</summary>
    private async Task FollowAsync(string address)
    {
        int attempt = 0;
        while (!_stop.IsCancellationRequested && !_disposed)
        {
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(address, _port, _stop.Token);
                using var writer = new StreamWriter(client.GetStream(), new UTF8Encoding(false))
                {
                    AutoFlush = true,
                };
                await writer.WriteLineAsync(Frame(new { t = "hello", code = _code }));

                using var reader = new StreamReader(client.GetStream(), Encoding.UTF8);
                Reply("Connecté.");
                while (!_stop.IsCancellationRequested)
                {
                    string? line = await reader.ReadLineAsync();
                    if (line is null)
                    {
                        break;
                    }
                    Receive(line);
                }
                Reply(IsHost ? "Un élève s'est déconnecté." : "Connexion perdue, nouvelle tentative…");
            }
            catch (SocketException)
            {
                Reply(attempt == 0 ? "Aucun tableau partagé à cette adresse." : "Connexion perdue, nouvelle tentative…");
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                Reply("Connexion perdue, nouvelle tentative…");
            }

            attempt++;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), _stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Receive(string line)
    {
        try
        {
            using JsonDocument message = JsonDocument.Parse(line);
            JsonElement root = message.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("doc", out JsonElement doc))
            {
                return;
            }
            BoardDocument? document = BoardJson.Read(doc);
            if (document is null || document.Shapes.Count == 0)
            {
                return;
            }
            DocumentReceived?.Invoke(document);
        }
        catch (JsonException)
        {
        }
    }

    private bool Matches(string line)
    {
        try
        {
            using JsonDocument message = JsonDocument.Parse(line);
            JsonElement root = message.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                   root.TryGetProperty("code", out JsonElement code) &&
                   code.ValueKind == JsonValueKind.String &&
                   code.GetString() == _code;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Le tableau tel qu'il circule : le même JSON que le fichier .board.</summary>
    private static JsonElement DocumentPayload(BoardDocument document)
    {
        using JsonDocument parsed = JsonDocument.Parse(BoardJson.Write(document));
        return parsed.RootElement.Clone();
    }

    private static string Frame(object message) =>
        JsonSerializer.Serialize(message, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });

    private void Drop(TcpClient guest)
    {
        lock (_gate)
        {
            if (_guests.Remove(guest))
            {
                Reply("Un élève s'est déconnecté.");
            }
        }
        try
        {
            guest.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void Reply(string status) => StatusChanged?.Invoke(status);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _stop.Cancel();
        _listener?.Stop();
        lock (_gate)
        {
            foreach (TcpClient guest in _guests)
            {
                try
                {
                    guest.Dispose();
                }
                catch (ObjectDisposedException)
                {
                }
            }
            _guests.Clear();
        }
        _stop.Dispose();
    }
}
