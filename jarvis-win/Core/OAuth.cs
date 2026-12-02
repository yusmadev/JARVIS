using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

/// <summary>
/// Une application OAuth : où l'on demande l'autorisation, où l'on échange le
/// code, et avec quelles permissions. <see cref="ClientId"/> à null signifie que
/// le service sait enregistrer un client à la volée (RFC 7591) : l'élève n'a
/// alors rien à créer.
/// </summary>
public sealed record OAuthApp(
    string Key,
    string Label,
    string AuthorizeUrl,
    string TokenUrl,
    IReadOnlyList<string> Scopes,
    string? ClientId = null,
    string? ClientSecret = null,
    string? RegisterUrl = null,
    string ScopeSeparator = " ",
    bool JsonTokenRequest = false,
    IReadOnlyList<(string Name, string Value)>? ExtraParameters = null);

/// <summary>Les jetons reçus, gardés chiffrés pour le compte Windows courant.</summary>
public sealed record OAuthTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

/// <summary>Un refus ou un échec du service, avec un message déjà lisible.</summary>
public sealed class OAuthException(string message) : Exception(message);

/// <summary>
/// Le flux OAuth 2.0 « application installée » (RFC 8252) : le navigateur fait
/// la connexion, le service renvoie un code à un petit serveur local, et Jarvis
/// échange ce code contre des jetons. Aucun mot de passe ne passe par
/// l'application, et aucune clé n'est recopiée à la main.
/// </summary>
public static class OAuth
{
    /// <summary>
    /// Le port d'écoute. Fixe pour que les services qui exigent une adresse de
    /// retour exacte la reconnaissent ; on bascule sur le suivant s'il est pris.
    /// </summary>
    public const int FirstPort = 43117;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>
    /// Comment l'adresse est ouverte. Le test le remplace par une requête vers
    /// un faux service : le reste du flux est alors exercé pour de vrai, sans
    /// navigateur et sans compte.
    /// </summary>
    internal static Func<string, Task>? BrowserOverride { get; set; }

    public static string RedirectUri(int port) => $"http://127.0.0.1:{port}/callback";

    /// <summary>
    /// L'état anti-CSRF voyage dans le chemin : les services qui rajoutent leurs
    /// paramètres à l'adresse de retour ne peuvent pas l'écraser.
    /// </summary>
    public static string RedirectUri(int port, string state) =>
        RedirectUri(port) + "/" + Uri.EscapeDataString(state);

    private static string Access(SecretStore secrets, string key) => "oauth." + key + ".access";

    private static string Refresh(SecretStore secrets, string key) => "oauth." + key + ".refresh";

    private static string Expiry(SecretStore secrets, string key) => "oauth." + key + ".expires";

    private static string StoredClient(SecretStore secrets, string key) => "oauth." + key + ".client";

    private static string StoredSecret(SecretStore secrets, string key) => "oauth." + key + ".secret";

    private static string StoredRedirect(SecretStore secrets, string key) => "oauth." + key + ".redirect";

    public static bool IsConnected(SecretStore secrets, string key) =>
        secrets.Has(Access(secrets, key)) || secrets.Has(Refresh(secrets, key));

    public static void Disconnect(SecretStore secrets, string key)
    {
        secrets.Set(Access(secrets, key), "");
        secrets.Set(Refresh(secrets, key), "");
        secrets.Set(Expiry(secrets, key), "");
    }

    /// <summary>Un vérificateur PKCE neuf (43 caractères base64url).</summary>
    public static string NewVerifier() => RandomToken();

    /// <summary>Un état anti-CSRF neuf.</summary>
    public static string NewState() => RandomToken();

    /// <summary>Ouvre le navigateur, attend le retour, garde les jetons.</summary>
    public static async Task<OAuthTokens> SignInAsync(OAuthApp app, SecretStore secrets,
        CancellationToken token = default)
    {
        if (app.ClientId is { Length: 0 })
        {
            throw new OAuthException(
                $"{app.Label} demande une application OAuth enregistrée : renseigne son identifiant dans Jarvis.");
        }
        string verifier = NewVerifier();
        string state = NewState();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        TcpListener? listener = null;
        try
        {
            (listener, int port) = Listen();
            string redirect = RedirectUri(port);
            string clientId = await ClientAsync(app, secrets, redirect, timeout.Token);
            string url = BuildAuthorizeUrl(app, clientId, state, verifier, redirect);
            string code = await BrowseAsync(listener, url, state, timeout.Token);
            JsonObject body = await PostAsync(app, secrets, timeout.Token,
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = code,
                    ["redirect_uri"] = redirect,
                    ["client_id"] = clientId,
                    ["code_verifier"] = verifier,
                }, clientId);
            return Save(app.Key, secrets, RequireToken(app.Label, body));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new OAuthException($"Connexion {app.Label} expirée (5 minutes).");
        }
        finally
        {
            listener?.Stop();
        }
    }

    /// <summary>
    /// Reçoit un code sans échange : c'est le cas de Supabase, qui veut ensuite
    /// son propre appel avec le vérificateur PKCE.
    /// </summary>
    public static async Task<string> ReceiveCodeAsync(Func<string, string> buildUrl, string state,
        CancellationToken token = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        TcpListener? listener = null;
        try
        {
            (listener, int port) = Listen();
            string redirect = RedirectUri(port, state);
            return await BrowseAsync(listener, buildUrl(redirect), state, timeout.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new OAuthException("Connexion expirée (5 minutes).");
        }
        finally
        {
            listener?.Stop();
        }
    }

    /// <summary>Un jeton d'accès valide, renouvelé sans intervention s'il a expiré.</summary>
    public static async Task<string> AccessTokenAsync(OAuthApp app, SecretStore secrets,
        CancellationToken token = default)
    {
        string access = secrets.Get(Access(secrets, app.Key));
        if (access.Length > 0 && ExpiresAt(secrets, app.Key) > DateTimeOffset.UtcNow.AddSeconds(60))
        {
            return access;
        }
        string refresh = secrets.Get(Refresh(secrets, app.Key));
        if (refresh.Length == 0)
        {
            if (access.Length > 0 && ExpiresAt(secrets, app.Key) == DateTimeOffset.MinValue)
            {
                // Un service peut ne pas annoncer d'expiration : le jeton reste bon.
                return access;
            }
            Disconnect(secrets, app.Key);
            throw new OAuthException($"{app.Label} : session expirée, reconnecte-toi.");
        }
        try
        {
            string clientId = app.ClientId is { Length: > 0 }
                ? app.ClientId
                : secrets.Get(StoredClient(secrets, app.Key));
            JsonObject body = await PostAsync(app, secrets, token, new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refresh,
                ["client_id"] = clientId,
            }, clientId);
            return Save(app.Key, secrets, RequireToken(app.Label, body)).AccessToken;
        }
        catch (OAuthException)
        {
            // Jeton révoqué ou compte fermé : on oublie tout plutôt que d'afficher
            // « connecté » alors que plus rien ne passe.
            Disconnect(secrets, app.Key);
            throw;
        }
    }

    /// <summary>L'adresse à ouvrir, avec le défi PKCE et l'état anti-CSRF.</summary>
    public static string BuildAuthorizeUrl(OAuthApp app, string clientId, string state,
        string verifier, string redirect)
    {
        var parts = new List<string>
        {
            "client_id=" + Uri.EscapeDataString(clientId),
            "redirect_uri=" + Uri.EscapeDataString(redirect),
            "response_type=code",
            "state=" + Uri.EscapeDataString(state),
            "code_challenge=" + Challenge(verifier),
            "code_challenge_method=S256",
        };
        if (app.Scopes.Count > 0)
        {
            parts.Add("scope=" + Uri.EscapeDataString(string.Join(app.ScopeSeparator, app.Scopes)));
        }
        foreach ((string name, string value) in app.ExtraParameters ?? [])
        {
            parts.Add(Uri.EscapeDataString(name) + "=" + Uri.EscapeDataString(value));
        }
        string separator = app.AuthorizeUrl.Contains('?') ? "&" : "?";
        return app.AuthorizeUrl + separator + string.Join("&", parts);
    }

    /// <summary>Le défi S256 d'un vérificateur PKCE (RFC 7636).</summary>
    public static string Challenge(string verifier)
    {
        byte[] hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>La valeur d'un paramètre dans une cible HTTP (« /callback?code=… »).</summary>
    public static string QueryValue(string target, string name)
    {
        int mark = target.IndexOf('?');
        if (mark < 0)
        {
            return "";
        }
        foreach (string pair in target[(mark + 1)..].Split('&'))
        {
            int equals = pair.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }
            if (pair[..equals].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' '));
            }
        }
        return "";
    }

    private static OAuthTokens Save(string key, SecretStore secrets, JsonObject body)
    {
        string access = body["access_token"]?.GetValue<string>() ?? "";
        string refresh = body["refresh_token"]?.GetValue<string>() ?? "";
        int seconds = body["expires_in"] is JsonNode expiry && int.TryParse(expiry.ToString(), out int value)
            ? value
            : 0;
        DateTimeOffset expires = seconds > 0
            ? DateTimeOffset.UtcNow.AddSeconds(seconds)
            : DateTimeOffset.MinValue;
        secrets.Set(Access(secrets, key), access);
        if (refresh.Length > 0)
        {
            secrets.Set(Refresh(secrets, key), refresh);
        }
        secrets.Set(Expiry(secrets, key), expires == DateTimeOffset.MinValue
            ? ""
            : expires.ToUnixTimeSeconds().ToString());
        return new OAuthTokens(access, refresh, expires);
    }

    private static DateTimeOffset ExpiresAt(SecretStore secrets, string key) =>
        long.TryParse(secrets.Get(Expiry(secrets, key)), out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : DateTimeOffset.MinValue;

    private static JsonObject RequireToken(string label, JsonObject body)
    {
        if (body["access_token"]?.GetValue<string>() is not { Length: > 0 })
        {
            throw new OAuthException($"{label} n'a pas renvoyé de jeton d'accès.");
        }
        return body;
    }

    private static string RandomToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Le premier port libre de la plage locale.</summary>
    private static (TcpListener Listener, int Port) Listen()
    {
        for (int port = FirstPort; port < FirstPort + 6; port++)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                listener.Start();
                return (listener, port);
            }
            catch (SocketException)
            {
                listener.Stop();
            }
        }
        throw new OAuthException(
            $"Les ports {FirstPort} à {FirstPort + 5} sont occupés : ferme l'application qui les utilise.");
    }

    /// <summary>
    /// Le client OAuth : celui enregistré à l'avance, ou un client public créé à
    /// la volée quand le service l'accepte (Todoist). Le client créé est gardé
    /// pour la même adresse de retour, pour ne pas en empiler un par clic.
    /// </summary>
    private static async Task<string> ClientAsync(OAuthApp app, SecretStore secrets,
        string redirect, CancellationToken token)
    {
        if (app.ClientId is { Length: > 0 })
        {
            return app.ClientId;
        }
        if (app.RegisterUrl is not { Length: > 0 })
        {
            throw new OAuthException($"{app.Label} n'a pas d'identifiant OAuth configuré.");
        }
        string cached = secrets.Get(StoredClient(secrets, app.Key));
        if (cached.Length > 0 && secrets.Get(StoredRedirect(secrets, app.Key)) == redirect)
        {
            return cached;
        }
        var body = new JsonObject
        {
            ["client_name"] = "Jarvis",
            ["redirect_uris"] = new JsonArray(redirect),
            ["grant_types"] = new JsonArray("authorization_code", "refresh_token"),
            ["response_types"] = new JsonArray("code"),
            ["token_endpoint_auth_method"] = "none",
        };
        if (app.Scopes.Count > 0)
        {
            // Le service contrôle ensuite que l'autorisation demandée tient
            // dans ce qui a été enregistré.
            body["scope"] = string.Join(app.ScopeSeparator, app.Scopes);
        }
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await Http.PostAsync(app.RegisterUrl, content, token);
        string text = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new OAuthException(
                $"{app.Label} a refusé l'enregistrement de Jarvis ({(int)response.StatusCode}).");
        }
        JsonObject parsed = JsonNode.Parse(text) as JsonObject ?? [];
        string clientId = parsed["client_id"]?.GetValue<string>() ?? "";
        if (clientId.Length == 0)
        {
            throw new OAuthException($"{app.Label} n'a pas renvoyé d'identifiant de client.");
        }
        secrets.Set(StoredClient(secrets, app.Key), clientId);
        secrets.Set(StoredSecret(secrets, app.Key), parsed["client_secret"]?.GetValue<string>() ?? "");
        secrets.Set(StoredRedirect(secrets, app.Key), redirect);
        return clientId;
    }

    /// <summary>Ouvre le navigateur et attend le code, en vérifiant l'état.</summary>
    private static async Task<string> BrowseAsync(TcpListener listener, string url, string state,
        CancellationToken token)
    {
        // L'ouverture et l'attente avancent ensemble : un navigateur qui attend
        // la réponse du serveur local (le cas du test) ne peut pas le bloquer.
        Task opened = OpenBrowserAsync(url);
        Task<string> received = WaitForCodeAsync(listener, state, token);
        if (await Task.WhenAny(opened, received) == opened)
        {
            // Une erreur d'ouverture (navigateur absent, stratégie bloquante)
            // remonte tout de suite, au lieu d'attendre cinq minutes.
            await opened;
        }
        return await received;
    }

    private static Task OpenBrowserAsync(string url)
    {
        if (BrowserOverride is { } browser)
        {
            return browser(url);
        }
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    private static async Task<string> WaitForCodeAsync(TcpListener listener, string state,
        CancellationToken token)
    {
        while (true)
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(token);
            using NetworkStream stream = client.GetStream();
            string head = await ReadHeadAsync(stream, token);
            string line = head.Split("\r\n", StringSplitOptions.None)[0];
            string target = line.Split(' ').ElementAtOrDefault(1) ?? "/";
            if (!target.StartsWith("/callback", StringComparison.OrdinalIgnoreCase))
            {
                await ReplyAsync(stream, 404, "Page inconnue",
                    "Cette adresse n'est pas celle que Jarvis attend.", false, token);
                continue;
            }
            string code = QueryValue(target, "code");
            // Le message lisible passe avant le code technique (« access_denied »).
            string error = QueryValue(target, "error_description");
            if (error.Length == 0)
            {
                error = QueryValue(target, "error");
            }
            if (!IsExpectedState(target, state))
            {
                await ReplyAsync(stream, 400, "Connexion interrompue",
                    "Réponse inattendue : recommence la connexion depuis Jarvis.", false, token);
                throw new OAuthException("Réponse OAuth inattendue (état invalide).");
            }
            await ReplyAsync(stream, 200,
                error.Length > 0 ? "Connexion refusée" : "Connexion terminée",
                error.Length > 0
                    ? "Le service a refusé la connexion. Tu peux fermer cet onglet et revenir à Jarvis."
                    : "Tu peux fermer cet onglet et revenir à Jarvis.",
                error.Length == 0, token);
            if (error.Length > 0)
            {
                throw new OAuthException("Le service a refusé la connexion (" + error + ").");
            }
            if (code.Length == 0)
            {
                throw new OAuthException("Le service n'a pas renvoyé de code d'autorisation.");
            }
            return code;
        }
    }

    /// <summary>
    /// L'état est accepté dans le chemin (Supabase, qui rajoute ses propres
    /// paramètres) ou en paramètre (services tiers). Le chemin est lu en
    /// premier : un fournisseur qui ajoute un « state » à lui ne casse rien.
    /// </summary>
    private static bool IsExpectedState(string target, string state)
    {
        int mark = target.IndexOf('?');
        string path = mark < 0 ? target : target[..mark];
        int slash = path.LastIndexOf('/');
        string part = slash < 0 ? "" : Uri.UnescapeDataString(path[(slash + 1)..]);
        if (string.Equals(part, state, StringComparison.Ordinal))
        {
            return true;
        }
        return string.Equals(QueryValue(target, "state"), state, StringComparison.Ordinal);
    }

    /// <summary>La requête du navigateur arrive parfois en plusieurs morceaux.</summary>
    private static async Task<string> ReadHeadAsync(NetworkStream stream, CancellationToken token)
    {
        var buffer = new byte[8192];
        var text = new StringBuilder();
        while (!text.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            int read = await stream.ReadAsync(buffer, token);
            if (read <= 0)
            {
                break;
            }
            text.Append(Encoding.ASCII.GetString(buffer, 0, read));
            if (text.Length > 32768)
            {
                break;
            }
        }
        return text.ToString();
    }

    private static async Task ReplyAsync(NetworkStream stream, int status, string heading,
        string message, bool success, CancellationToken token)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(OAuthPage.Render(heading, message, success));
        string head = $"HTTP/1.1 {status} {Reason(status)}\r\n" +
            "Content-Type: text/html; charset=utf-8\r\n" +
            "Cache-Control: no-store\r\n" +
            $"Content-Length: {bytes.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), token);
        await stream.WriteAsync(bytes, token);
        await stream.FlushAsync(token);
    }

    /// <summary>Deux styles de service : formulaire classique, ou JSON + Basic (Notion).</summary>
    private static string Reason(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        404 => "Not Found",
        _ => "Error",
    };

    private static async Task<JsonObject> PostAsync(OAuthApp app, SecretStore secrets,
        CancellationToken token, Dictionary<string, string> fields, string clientId)
    {
        string secret = app.ClientSecret is { Length: > 0 } own
            ? own
            : secrets.Get(StoredSecret(secrets, app.Key));
        using var request = new HttpRequestMessage(HttpMethod.Post, app.TokenUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (app.JsonTokenRequest)
        {
            string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(clientId + ":" + secret));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
            var payload = new JsonObject();
            foreach ((string name, string value) in fields)
            {
                payload[name] = value;
            }
            request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        }
        else
        {
            request.Content = new FormUrlEncodedContent(fields);
        }

        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string text = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new OAuthException(
                $"{app.Label} a refusé la demande ({(int)response.StatusCode}).");
        }
        JsonObject? body;
        try
        {
            body = JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            throw new OAuthException($"{app.Label} a renvoyé une réponse illisible.");
        }
        return body ?? throw new OAuthException($"{app.Label} a renvoyé une réponse illisible.");
    }
}
