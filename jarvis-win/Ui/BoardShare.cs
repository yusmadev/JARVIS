using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>Message échangé par une session de tableau partagé (une ligne JSON).</summary>
public sealed class ShareMessage
{
    public string Kind { get; set; } = "";
    public string Code { get; set; } = "";
    public BoardScene? Scene { get; set; }
    public List<BoardPoint>? Points { get; set; }
    public string Color { get; set; } = "encre";
    public double Width { get; set; } = 3;
    public string Id { get; set; } = "";
    public double Dx { get; set; }
    public double Dy { get; set; }
}

/// <summary>
/// Session de tableau partagé sur le réseau local : le premier élève héberge,
/// les autres rejoignent son adresse en saisissant le code affiché chez l'hôte.
/// Les scènes, les traits et les déplacements passent par des lignes JSON sur un
/// socket TCP. Pas de compte, pas de cloud : à réserver au réseau de la classe.
/// Le code n'est pas un chiffrement — quelqu'un qui écoute le réseau peut le
/// lire — mais il empêche un inconnu du même Wi-Fi de dessiner sur le tableau.
/// </summary>
public sealed class BoardShare : IDisposable
{
    /// <summary>Une scène légitime fait quelques dizaines de kilo-octets.</summary>
    private const int MaxLine = 1024 * 1024;

    private readonly List<TcpClient> _clients = [];
    private readonly object _gate = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cancel;
    private BoardScene? _scene;

    public int Port { get; private set; }
    public bool IsHost { get; private set; }

    /// <summary>Code de la session, à six chiffres, affiché chez l'hôte.</summary>
    public string Code { get; private set; } = "";

    public event Action<BoardScene>? SceneReceived;
    public event Action? ClientJoined;
    public event Action<IReadOnlyList<BoardPoint>, string, double>? InkReceived;
    public event Action<string, double, double>? MoveReceived;

    /// <summary>Ouvre l'écoute et renvoie le code que les autres devront saisir.</summary>
    public string Host(int port = 47811, bool localOnly = false)
    {
        Port = port;
        IsHost = true;
        Code = Random.Shared.Next(100000, 1000000).ToString(CultureInfo.InvariantCulture);
        _listener = new TcpListener(localOnly ? IPAddress.Loopback : IPAddress.Any, port);
        _listener.Start();
        _cancel = new CancellationTokenSource();
        _ = AcceptAsync(_listener, _cancel.Token);
        return Code;
    }

    public async Task JoinAsync(string host, string code, int port = 47811)
    {
        Port = port;
        IsHost = false;
        Code = code.Trim();
        var client = new TcpClient();
        await client.ConnectAsync(host, port);
        Add(client);
        // L'hôte refuse tout ce qui n'est pas précédé du bon code.
        Write(client, JsonSerializer.Serialize(new ShareMessage { Kind = "hello", Code = Code }));
    }

    private async Task AcceptAsync(TcpListener listener, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                TcpClient client = await listener.AcceptTcpClientAsync(token);
                Add(client);
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (SocketException)
            {
                return;
            }
        }
    }

    private void Add(TcpClient client)
    {
        lock (_gate)
        {
            _clients.Add(client);
        }
        if (IsHost)
        {
            if (_scene is not null)
            {
                Write(client, JsonSerializer.Serialize(new ShareMessage
                {
                    Kind = "scene",
                    Scene = _scene,
                }));
            }
            ClientJoined?.Invoke();
        }
        _ = ReadAsync(client);
    }

    private async Task ReadAsync(TcpClient client)
    {
        // Chez le client, l'hôte est déjà authentifié : c'est nous qui avons
        // envoyé le code pour entrer.
        bool trusted = !IsHost;
        try
        {
            NetworkStream stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (await ReadLineAsync(reader) is string line)
            {
                if (line.Length == 0)
                {
                    continue;
                }
                ShareMessage? message;
                try
                {
                    message = JsonSerializer.Deserialize<ShareMessage>(line);
                }
                catch (JsonException)
                {
                    continue;
                }
                if (message is null)
                {
                    continue;
                }

                if (!trusted)
                {
                    // Premier message obligatoire : le code de la session. Sans
                    // lui, n'importe qui sur le réseau dessinait sur le tableau.
                    if (message.Kind != "hello" ||
                        !string.Equals(message.Code.Trim(), Code, StringComparison.Ordinal))
                    {
                        return;
                    }
                    trusted = true;
                    continue;
                }
                if (message.Kind == "hello")
                {
                    // Un client peut en recevoir un de l'hôte : rien à faire.
                    continue;
                }

                Dispatch(message);
                if (IsHost)
                {
                    Broadcast(line, client);
                }
            }
        }
        catch (Exception)
        {
            // Une connexion qui tombe ne doit pas arrêter la session.
        }
        finally
        {
            lock (_gate)
            {
                _clients.Remove(client);
            }
            client.Dispose();
        }
    }

    /// <summary>
    /// Une ligne, mais bornée : sans limite, un pair pouvait envoyer un flux
    /// sans fin et faire grossir la mémoire de Jarvis jusqu'au plantage.
    /// </summary>
    private static async Task<string?> ReadLineAsync(StreamReader reader)
    {
        var text = new StringBuilder(256);
        var buffer = new char[1024];
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length));
            if (read == 0)
            {
                return text.Length == 0 ? null : text.ToString();
            }
            for (int index = 0; index < read; index++)
            {
                char letter = buffer[index];
                if (letter == '\n')
                {
                    return text.ToString().TrimEnd('\r');
                }
                text.Append(letter);
                if (text.Length > MaxLine)
                {
                    return null;
                }
            }
        }
    }

    private void Dispatch(ShareMessage message)
    {
        switch (message.Kind)
        {
            case "scene" when message.Scene is not null:
                SceneReceived?.Invoke(message.Scene);
                break;
            case "ink" when message.Points is { Count: > 1 }:
                InkReceived?.Invoke(message.Points, message.Color, message.Width);
                break;
            case "move" when message.Id.Length > 0:
                MoveReceived?.Invoke(message.Id, message.Dx, message.Dy);
                break;
        }
    }

    private void Broadcast(string line, TcpClient except)
    {
        TcpClient[] targets;
        lock (_gate)
        {
            targets = _clients.Where(client => client != except).ToArray();
        }
        foreach (TcpClient target in targets)
        {
            Write(target, line);
        }
    }

    public void SendScene(BoardScene scene)
    {
        _scene = scene;
        Send(new ShareMessage { Kind = "scene", Scene = scene });
    }

    public void SendInk(IReadOnlyList<BoardPoint> points, string color, double width) =>
        Send(new ShareMessage { Kind = "ink", Points = points.ToList(), Color = color, Width = width });

    public void SendMove(string id, double dx, double dy) =>
        Send(new ShareMessage { Kind = "move", Id = id, Dx = dx, Dy = dy });

    private void Send(ShareMessage message)
    {
        TcpClient[] targets;
        lock (_gate)
        {
            targets = _clients.ToArray();
        }
        string line = JsonSerializer.Serialize(message);
        foreach (TcpClient target in targets)
        {
            Write(target, line);
        }
    }

    private static void Write(TcpClient client, string line)
    {
        try
        {
            NetworkStream stream = client.GetStream();
            byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
            stream.Write(bytes, 0, bytes.Length);
        }
        catch (Exception)
        {
            // Le client sera retiré par sa boucle de lecture.
        }
    }

    public void Dispose()
    {
        _cancel?.Cancel();
        _listener?.Stop();
        TcpClient[] clients;
        lock (_gate)
        {
            clients = _clients.ToArray();
            _clients.Clear();
        }
        foreach (TcpClient client in clients)
        {
            client.Dispose();
        }
        _listener = null;
        _cancel = null;
        Code = "";
    }
}
