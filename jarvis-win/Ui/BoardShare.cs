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
/// les autres rejoignent son adresse. Les scènes, les traits et les déplacements
/// passent par des lignes JSON sur un socket TCP. Pas de compte, pas de cloud :
/// à réserver au réseau de la classe.
/// </summary>
public sealed class BoardShare : IDisposable
{
    private readonly List<TcpClient> _clients = [];
    private readonly object _gate = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cancel;
    private BoardScene? _scene;

    public int Port { get; private set; }
    public bool IsHost { get; private set; }

    public event Action<BoardScene>? SceneReceived;
    public event Action? ClientJoined;
    public event Action<IReadOnlyList<BoardPoint>, string, double>? InkReceived;
    public event Action<string, double, double>? MoveReceived;

    public void Host(int port = 47811, bool localOnly = false)
    {
        Port = port;
        IsHost = true;
        _listener = new TcpListener(localOnly ? IPAddress.Loopback : IPAddress.Any, port);
        _listener.Start();
        _cancel = new CancellationTokenSource();
        _ = AcceptAsync(_listener, _cancel.Token);
    }

    public async Task JoinAsync(string host, int port = 47811)
    {
        Port = port;
        IsHost = false;
        var client = new TcpClient();
        await client.ConnectAsync(host, port);
        Add(client);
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
        try
        {
            using NetworkStream stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            while (await reader.ReadLineAsync() is string line)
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
    }
}
