using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Jarvis.Tests;

/// <summary>
/// Un Moodle minimal, en local : il sert launch.php (qui renvoie vers la page
/// de connexion), la page de connexion (qui rend le jeton au schéma de Jarvis)
/// et le web service qui valide ce jeton. Il exerce le vrai chemin de Jarvis —
/// requête réelle, redirections, décodage, stockage — sans compte, sans réseau
/// et sans navigateur.
/// </summary>
internal sealed class FakeMoodleServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();

    public FakeMoodleServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    public string Base => $"http://127.0.0.1:{Port}";

    /// <summary>Le jeton que la page de connexion rend à Jarvis.</summary>
    public string Token { get; } = "jeton" + Guid.NewGuid().ToString("N");

    /// <summary>Vrai : le web service refuse ce jeton (400 invalidtoken).</summary>
    public bool RejectToken { get; set; }

    /// <summary>Les paramètres reçus par launch.php (service, passport, urlscheme).</summary>
    public Dictionary<string, string> LaunchQuery { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>L'adresse que Moodle rend après la connexion.</summary>
    public string Callback => "jarvismoodle://token=" + Convert.ToBase64String(
        Encoding.UTF8.GetBytes("signature-test:::" + Token + ":::jeton-prive"));

    /// <summary>Le « navigateur » du test : une requête GET, sans suivre la redirection.</summary>
    public async Task<(int Status, string Location)> GetAsync(string url)
    {
        var uri = new Uri(url);
        using var client = new TcpClient();
        await client.ConnectAsync(uri.Host, uri.Port);
        using NetworkStream stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"GET {uri.PathAndQuery} HTTP/1.1\r\nHost: {uri.Authority}\r\nConnection: close\r\n\r\n"));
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
                    string target = parts.Length > 1 ? parts[1] : "/";
                    if (target.StartsWith("/admin/tool/mobile/launch.php", StringComparison.Ordinal))
                    {
                        ParseQuery(target);
                        await RedirectAsync(stream, Base + "/login/index.php");
                    }
                    else if (target.StartsWith("/login/index.php", StringComparison.Ordinal))
                    {
                        await RedirectAsync(stream, Callback);
                    }
                    else if (target.StartsWith("/webservice/rest/server.php", StringComparison.Ordinal))
                    {
                        await ReplyAsync(stream, "200 OK", "Content-Type: application/json\r\n",
                            RejectToken
                                ? "{\"error\":\"Jeton inconnu\",\"errorcode\":\"invalidtoken\"," +
                                  "\"exception\":\"moodle_exception\"}"
                                : "{\"sitename\":\"Lycée Test\",\"userid\":42,\"username\":\"eleve\"}");
                    }
                    else
                    {
                        await ReplyAsync(stream, "404 Not Found", "", "");
                    }
                }
                catch (Exception)
                {
                    // Le client s'est déjà fermé : le test lira l'échec côté Jarvis.
                }
            }
        }
    }

    private void ParseQuery(string target)
    {
        LaunchQuery.Clear();
        int mark = target.IndexOf('?');
        if (mark < 0)
        {
            return;
        }
        foreach (string pair in target[(mark + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=');
            if (equals > 0)
            {
                LaunchQuery[Uri.UnescapeDataString(pair[..equals])] =
                    Uri.UnescapeDataString(pair[(equals + 1)..]);
            }
        }
    }

    private static Task RedirectAsync(NetworkStream stream, string location) =>
        ReplyAsync(stream, "303 See Other", "Location: " + location + "\r\n", "");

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

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }
}
