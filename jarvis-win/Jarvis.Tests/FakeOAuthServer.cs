using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Jarvis.Tests;

/// <summary>
/// Un service OAuth minimal, en local : il redirige l'autorisation vers
/// l'adresse de retour avec un code, puis répond à l'échange. Il sert à
/// exercer le vrai flux de Jarvis (serveur local, état, échange) sans
/// navigateur, sans compte et sans réseau.
/// </summary>
internal sealed class FakeOAuthServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();

    public FakeOAuthServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    public string Base => $"http://127.0.0.1:{Port}";

    /// <summary>Le code envoyé au retour ; peut être remplacé par un test.</summary>
    public string Code { get; set; } = "code-de-test";

    /// <summary>Faux si le service renvoie un état qui n'est pas le bon.</summary>
    public bool EchoState { get; set; } = true;

    public string LastTokenBody { get; private set; } = "";

    public int TokenCalls { get; private set; }

    /// <summary>Le « navigateur » du test : suit la redirection jusqu'au retour local.</summary>
    public async Task BrowseAsync(string url)
    {
        (int status, string location) = await GetAsync(url);
        if (status != 302 || location.Length == 0)
        {
            throw new InvalidOperationException("Le faux service n'a pas redirigé.");
        }
        await GetAsync(location);
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception)
            {
                return;
            }
            using (client)
            {
                try
                {
                    using NetworkStream stream = client.GetStream();
                    string head = await ReadHeadAsync(stream);
                    string line = head.Split("\r\n")[0];
                    string[] parts = line.Split(' ');
                    string method = parts[0];
                    string target = parts.Length > 1 ? parts[1] : "/";
                    string body = method == "POST" ? await ReadBodyAsync(stream, head) : "";
                    if (target.StartsWith("/authorize", StringComparison.Ordinal))
                    {
                        await ReplyRedirectAsync(stream, target);
                    }
                    else if (target.StartsWith("/token", StringComparison.Ordinal))
                    {
                        TokenCalls++;
                        LastTokenBody = body;
                        await ReplyJsonAsync(stream);
                    }
                    else
                    {
                        await ReplyAsync(stream, "404 Not Found", "", "");
                    }
                }
                catch (Exception)
                {
                    // Le client s'est fermé : le test lira l'échec côté Jarvis.
                }
            }
        }
    }

    private async Task ReplyRedirectAsync(NetworkStream stream, string target)
    {
        string query = target.Contains('?') ? target[(target.IndexOf('?') + 1)..] : "";
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=');
            if (equals > 0)
            {
                values[Uri.UnescapeDataString(pair[..equals])] =
                    Uri.UnescapeDataString(pair[(equals + 1)..]);
            }
        }
        string redirect = values.GetValueOrDefault("redirect_uri", "");
        string state = values.GetValueOrDefault("state", "");
        string echoed = EchoState ? state : "mauvais-etat";
        string location = redirect + (redirect.Contains('?') ? "&" : "?") +
            "code=" + Uri.EscapeDataString(Code) + "&state=" + Uri.EscapeDataString(echoed);
        await ReplyAsync(stream, "302 Found", "Location: " + location + "\r\n", "");
    }

    private static async Task ReplyJsonAsync(NetworkStream stream)
    {
        const string json = "{\"access_token\":\"acces-1\",\"refresh_token\":\"rafraichir-1\"," +
                            "\"expires_in\":3600,\"token_type\":\"bearer\"}";
        await ReplyAsync(stream, "200 OK", "Content-Type: application/json\r\n", json);
    }

    private static async Task ReplyAsync(NetworkStream stream, string status, string headers,
        string body)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(body);
        string head = $"HTTP/1.1 {status}\r\n{headers}Content-Length: {bytes.Length}\r\n" +
                      "Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        await stream.WriteAsync(bytes);
        await stream.FlushAsync();
    }

    private static async Task<(int Status, string Location)> GetAsync(string url)
    {
        var uri = new Uri(url);
        using var client = new TcpClient();
        await client.ConnectAsync(uri.Host, uri.Port);
        using NetworkStream stream = client.GetStream();
        string target = uri.PathAndQuery;
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"GET {target} HTTP/1.1\r\nHost: {uri.Authority}\r\nConnection: close\r\n\r\n"));
        using var reader = new StreamReader(stream, Encoding.ASCII);
        string? statusLine = await reader.ReadLineAsync();
        int status = 0;
        if (statusLine is not null)
        {
            string[] parts = statusLine.Split(' ');
            int.TryParse(parts.Length > 1 ? parts[1] : "", out status);
        }
        string location = "";
        while (await reader.ReadLineAsync() is { } header && header.Length > 0)
        {
            if (header.StartsWith("Location:", StringComparison.OrdinalIgnoreCase))
            {
                location = header["Location:".Length..].Trim();
            }
        }
        await reader.ReadToEndAsync();
        return (status, location);
    }

    private static async Task<string> ReadHeadAsync(NetworkStream stream)
    {
        var buffer = new byte[8192];
        var text = new StringBuilder();
        while (!text.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            int read = await stream.ReadAsync(buffer);
            if (read <= 0)
            {
                break;
            }
            text.Append(Encoding.ASCII.GetString(buffer, 0, read));
        }
        return text.ToString();
    }

    /// <summary>Le corps d'un POST arrive après l'en-tête, parfois déjà dans le tampon.</summary>
    private static async Task<string> ReadBodyAsync(NetworkStream stream, string head)
    {
        int split = head.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        string body = split >= 0 ? head[(split + 4)..] : "";
        int length = 0;
        foreach (string line in head.Split("\r\n"))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
            {
                int.TryParse(line["Content-Length:".Length..].Trim(), out length);
            }
        }
        var buffer = new byte[4096];
        while (Encoding.UTF8.GetByteCount(body) < length)
        {
            int read = await stream.ReadAsync(buffer);
            if (read <= 0)
            {
                break;
            }
            body += Encoding.UTF8.GetString(buffer, 0, read);
        }
        return body;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }
}
