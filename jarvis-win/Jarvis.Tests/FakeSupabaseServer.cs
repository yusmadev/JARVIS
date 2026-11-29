using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Jarvis.Tests;

/// <summary>
/// Un faux projet Supabase en local : autorisation Google, échange PKCE,
/// renouvellement, déconnexion, lecture du compte et table `profiles`. Il
/// permet d'exercer les appels réels de Jarvis sans projet, sans compte et sans
/// réseau.
/// </summary>
internal sealed class FakeSupabaseServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private string _validAccess = "acces-1";

    public FakeSupabaseServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptAsync);
    }

    public int Port { get; }

    public string Base => $"http://127.0.0.1:{Port}";

    public string AccessToken { get; private set; } = "acces-1";

    public string RefreshToken { get; private set; } = "rafraichir-1";

    public string UserId { get; } = "user-1";

    public string Email { get; } = "eleve@exemple.fr";

    public int TokenCalls { get; private set; }

    public int RefreshCalls { get; private set; }

    public int LogoutCalls { get; private set; }

    public int ProfilePosts { get; private set; }

    public string LastProfileBody { get; private set; } = "";

    public string LastLogoutAuthorization { get; private set; } = "";

    public string LastPkceBody { get; private set; } = "";

    /// <summary>Ce que renvoie la lecture de `profiles`.</summary>
    public string ProfileJson { get; set; } = "[]";

    /// <summary>Rend le jeton courant invalide, comme une session périmée.</summary>
    public void InvalidateSession() => _validAccess = "perime";

    /// <summary>Le « navigateur » du test : suit la redirection jusqu'au retour local.</summary>
    public async Task BrowseAsync(string url)
    {
        (int status, string location) = await GetAsync(url);
        if (status != 302 || location.Length == 0)
        {
            throw new InvalidOperationException("Le faux Supabase n'a pas redirigé.");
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
                    string[] first = head.Split("\r\n")[0].Split(' ');
                    string method = first[0];
                    string target = first.Length > 1 ? first[1] : "/";
                    var headers = Headers(head);
                    string body = method == "POST" ? await ReadBodyAsync(stream, head) : "";
                    await RouteAsync(stream, method, target, headers, body);
                }
                catch (Exception)
                {
                    // Le client s'est fermé : le test lira l'échec côté Jarvis.
                }
            }
        }
    }

    private async Task RouteAsync(NetworkStream stream, string method, string target,
        Dictionary<string, string> headers, string body)
    {
        string path = target.Contains('?') ? target[..target.IndexOf('?')] : target;
        if (path == "/auth/v1/authorize")
        {
            string redirect = QueryValue(target, "redirect_to");
            await ReplyAsync(stream, "302 Found",
                "Location: " + redirect + "?code=code-pkce\r\n", "");
            return;
        }
        if (path == "/auth/v1/token")
        {
            TokenCalls++;
            if (target.Contains("grant_type=pkce", StringComparison.Ordinal))
            {
                LastPkceBody = body;
                await ReplyAsync(stream, "200 OK", JsonHeader, Session());
                return;
            }
            if (target.Contains("grant_type=refresh_token", StringComparison.Ordinal))
            {
                RefreshCalls++;
                AccessToken = "acces-2";
                RefreshToken = "rafraichir-2";
                _validAccess = AccessToken;
                await ReplyAsync(stream, "200 OK", JsonHeader, Session());
                return;
            }
            await ReplyAsync(stream, "400 Bad Request", JsonHeader,
                "{\"error\":\"unsupported_grant_type\"}");
            return;
        }
        if (path == "/auth/v1/logout")
        {
            LogoutCalls++;
            LastLogoutAuthorization = headers.GetValueOrDefault("authorization", "");
            await ReplyAsync(stream, "204 No Content", "", "");
            return;
        }
        if (path == "/auth/v1/user")
        {
            string bearer = headers.GetValueOrDefault("authorization", "");
            if (bearer != "Bearer " + _validAccess)
            {
                await ReplyAsync(stream, "401 Unauthorized", JsonHeader,
                    "{\"message\":\"invalid token\"}");
                return;
            }
            await ReplyAsync(stream, "200 OK", JsonHeader,
                "{\"id\":\"" + UserId + "\",\"email\":\"" + Email + "\"}");
            return;
        }
        if (path == "/rest/v1/profiles" && method == "POST")
        {
            ProfilePosts++;
            LastProfileBody = body;
            await ReplyAsync(stream, "201 Created", "", "");
            return;
        }
        if (path == "/rest/v1/profiles")
        {
            await ReplyAsync(stream, "200 OK", JsonHeader, ProfileJson);
            return;
        }
        await ReplyAsync(stream, "404 Not Found", JsonHeader, "{\"message\":\"not found\"}");
    }

    private string Session() =>
        "{\"access_token\":\"" + AccessToken + "\",\"refresh_token\":\"" + RefreshToken + "\"," +
        "\"expires_in\":3600,\"token_type\":\"bearer\",\"user\":{\"id\":\"" + UserId + "\"," +
        "\"email\":\"" + Email + "\",\"user_metadata\":{\"full_name\":\"Léa\"}}}";

    private const string JsonHeader = "Content-Type: application/json\r\n";

    private static Dictionary<string, string> Headers(string head)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in head.Split("\r\n").Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon > 0)
            {
                headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
        }
        return headers;
    }

    private static string QueryValue(string target, string name)
    {
        int mark = target.IndexOf('?');
        if (mark < 0)
        {
            return "";
        }
        foreach (string pair in target[(mark + 1)..].Split('&'))
        {
            int equals = pair.IndexOf('=');
            if (equals > 0 && pair[..equals].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' '));
            }
        }
        return "";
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
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"GET {uri.PathAndQuery} HTTP/1.1\r\nHost: {uri.Authority}\r\nConnection: close\r\n\r\n"));
        using var reader = new StreamReader(stream, Encoding.ASCII);
        string? statusLine = await reader.ReadLineAsync();
        int status = 0;
        if (statusLine is not null)
        {
            string[] parts = statusLine.Split(' ');
            _ = int.TryParse(parts.Length > 1 ? parts[1] : "", out status);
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

    private static async Task<string> ReadBodyAsync(NetworkStream stream, string head)
    {
        int split = head.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        string body = split >= 0 ? head[(split + 4)..] : "";
        int length = 0;
        foreach (string line in head.Split("\r\n"))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
            {
                _ = int.TryParse(line["Content-Length:".Length..].Trim(), out length);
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
