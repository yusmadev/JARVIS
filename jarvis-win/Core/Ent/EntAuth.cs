using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;

namespace Jarvis.Core.Ent;

public sealed class EntAuthException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Connexion OIDC à Mon Bureau Numérique. Le client mobile Skolengo est le seul
/// autorisé ; on rejoue son flux, l'utilisateur se connectant dans une fenêtre
/// WebView2. Les jetons sont conservés chiffrés et rafraîchis automatiquement.
/// </summary>
public sealed class EntAuth
{
    public const string ApiBase = "https://api.skolengo.com/api/v1/bff-sko-app";
    private const string ClientId = "SkoApp.Prod.0d349217-9a4e-41ec-9af9-df9e69e09494";
    private const string ClientSecret = "7cb4d9a8-2580-4041-9ae8-d5803869183f";
    private const string RedirectUri = "skoapp-prod://sign-in-callback";
    private const string Scope = "openid offline_access";
    private const string TokenSecret = "ent_tokens";

    private static readonly HttpClient SharedHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(40),
    };

    private readonly HttpClient _http;
    private readonly HttpClient? _profileHttp;
    private readonly AppConfig _config;
    private readonly SecretStore _secrets;
    private JsonNode? _discovery;
    private JsonObject? _tokens;
    private string? _pendingState;
    private string? _pendingNonce;

    public EntAuth(AppConfig config, SecretStore secrets)
        : this(config, secrets, null)
    {
    }

    /// <summary>Le client HTTP est injectable pour tester le rafraîchissement hors ligne.</summary>
    public EntAuth(AppConfig config, SecretStore secrets, HttpClient? http, HttpClient? profileHttp = null)
    {
        _config = config;
        _secrets = secrets;
        _http = http ?? SharedHttp;
        _profileHttp = profileHttp;
        LoadTokens();
    }

    public bool Connected => !string.IsNullOrWhiteSpace(AccessToken);

    public string AccessToken => _tokens?["access_token"]?.GetValue<string>() ?? "";

    public string Sub
    {
        get
        {
            JsonNode? claims = Claims();
            return claims?["sub"]?.GetValue<string>() ?? _config.Ent.Sub;
        }
    }

    public static bool IsCallback(string url) =>
        url.StartsWith("skoapp-prod://", StringComparison.OrdinalIgnoreCase);

    public async Task<string> BuildAuthorizeUrlAsync(CancellationToken token = default)
    {
        JsonNode discovery = await DiscoverAsync(token);
        string endpoint = discovery["authorization_endpoint"]?.GetValue<string>()
            ?? throw new EntAuthException("Le SSO n'a pas fourni d'adresse de connexion.");
        string state = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        _pendingState = state;
        string nonce = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        _pendingNonce = nonce;
        var query = new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = RedirectUri,
            ["scope"] = Scope,
            ["state"] = state,
            ["nonce"] = nonce,
        };
        string separator = endpoint.Contains('?') ? "&" : "?";
        return endpoint + separator + string.Join("&",
            query.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
    }

    /// <summary>Échange le code reçu dans l'URL de retour contre des jetons.</summary>
    public async Task<EntProfile> CompleteLoginAsync(string callbackUrl, CancellationToken token = default)
    {
        string expectedState = _pendingState ?? "";
        string expectedNonce = _pendingNonce ?? "";
        // Le state et le nonce ne servent qu'une fois : un retour rejoué est refusé.
        _pendingState = null;
        _pendingNonce = null;
        if (expectedState.Length == 0 ||
            !string.Equals(expectedState, ExtractQueryParameter(callbackUrl, "state"), StringComparison.Ordinal))
        {
            throw new EntAuthException("La vérification de sécurité de la connexion a échoué. Recommence la connexion.");
        }

        string code = ExtractQueryParameter(callbackUrl, "code");
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new EntAuthException("Aucun code de connexion dans cette adresse.");
        }
        JsonNode discovery = await DiscoverAsync(token);
        string endpoint = discovery["token_endpoint"]?.GetValue<string>()
            ?? throw new EntAuthException("Le SSO n'a pas fourni d'adresse de jeton.");

        JsonObject payload = await TokenRequestAsync(endpoint, new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
        }, token);

        if (!NonceMatches(payload, expectedNonce))
        {
            throw new EntAuthException("Le SSO a renvoyé une identité inattendue. Recommence la connexion.");
        }

        Store(payload);
        ApplyClaims();
        try
        {
            return await ResolveProfileAsync(token);
        }
        catch (OperationCanceledException)
        {
            Logout();
            throw;
        }
        catch (Exception error)
        {
            // Pas de session à moitié établie : sans profil, on repart de zéro.
            // La cause réelle est conservée : sans elle, l'écran ne disait rien d'utile.
            Logout();
            string cause = Describe(error);
            LogFailure(cause);
            throw new EntAuthException(
                "La connexion a abouti mais l'identité de l'élève n'a pas pu être lue. " +
                "Recommence la connexion.\n\nCause : " + cause +
                "\n(" + Path.Combine(AppConfig.Folder, "ent-error.txt") + ")", error);
        }
    }

    /// <summary>Garde une copie de l'échec : l'écran peut défiler, le fichier reste.</summary>
    private static void LogFailure(string detail)
    {
        try
        {
            string folder = AppConfig.Folder;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "ent-error.txt"),
                DateTime.Now.ToString("O") + Environment.NewLine + detail + Environment.NewLine);
        }
        catch (Exception)
        {
            // Un diagnostic qui échoue ne doit pas masquer l'erreur d'origine.
        }
    }

    /// <summary>Un jeton ne doit jamais atterrir dans un message affiché ou journalisé.</summary>
    private static string Redact(string text) =>
        Regex.Replace(text, "eyJ[A-Za-z0-9_\\-\\.]{20,}", "[jeton]");

    /// <summary>Chaîne des exceptions, de la plus haute à la plus profonde.</summary>
    private static string Describe(Exception error)
    {
        var parts = new List<string>();
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            string text = $"{current.GetType().Name} : {Redact(current.Message)}";
            if (!parts.Contains(text))
            {
                parts.Add(text);
            }
        }
        return string.Join(" ← ", parts);
    }

    public async Task<string> ApiTokenAsync(CancellationToken token = default)
    {
        if (_tokens is null || string.IsNullOrWhiteSpace(AccessToken))
        {
            throw new EntAuthException("Pas encore connecté à Mon Bureau Numérique.");
        }
        DateTimeOffset expires = _tokens["expires_at"] is JsonNode node && DateTimeOffset.TryParse(node.ToString(), out var parsed)
            ? parsed
            : DateTimeOffset.MinValue;
        if (expires != DateTimeOffset.MinValue && expires.AddSeconds(-90) < DateTimeOffset.UtcNow)
        {
            await RefreshAsync(token);
        }
        return AccessToken;
    }

    public async Task RefreshAsync(CancellationToken token = default)
    {
        string refresh = _tokens?["refresh_token"]?.GetValue<string>() ?? "";
        if (string.IsNullOrWhiteSpace(refresh))
        {
            Logout();
            throw new EntAuthException("Session ENT expirée : reconnecte-toi dans les réglages.");
        }
        JsonNode discovery = await DiscoverAsync(token);
        string endpoint = discovery["token_endpoint"]?.GetValue<string>() ?? "";
        try
        {
            JsonObject payload = await TokenRequestAsync(endpoint, new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refresh,
            }, token);
            payload["refresh_token"] ??= refresh;
            Store(payload);
        }
        catch (EntAuthException)
        {
            Logout();
            throw;
        }
    }

    public async Task<Dictionary<string, string>> ApiHeadersAsync(CancellationToken token = default)
    {
        var headers = new Dictionary<string, string>
        {
            ["authorization"] = "Bearer " + await ApiTokenAsync(token),
            ["x-skolengo-date-format"] = "utc",
        };
        if (!string.IsNullOrWhiteSpace(_config.Ent.SchoolId))
        {
            headers["x-skolengo-school-id"] = _config.Ent.SchoolId;
        }
        if (!string.IsNullOrWhiteSpace(_config.Ent.EmsCode))
        {
            headers["x-skolengo-ems-code"] = _config.Ent.EmsCode;
        }
        return headers;
    }

    public void Logout()
    {
        _tokens = null;
        _secrets.Set(TokenSecret, "");
        _config.Ent.SchoolId = "";
        _config.Ent.StudentId = "";
        _config.Ent.Sub = "";
        _config.Ent.ClassName = "";
        _config.Save();
    }

    /// <summary>L'ENT visé, affiché dans la fenêtre de connexion.</summary>
    public string TargetName => string.IsNullOrWhiteSpace(_config.Ent.SchoolName)
        ? "l'ENT"
        : _config.Ent.SchoolName;

    /// <summary>
    /// Change d'ENT régional : l'adresse OIDC décide de la page de connexion.
    /// L'ancienne session et l'ancienne découverte ne doivent pas survivre.
    /// </summary>
    public void UseSchool(EntSchool school)
    {
        Logout();
        _config.Ent.WellKnown = school.WellKnown;
        _config.Ent.EmsCode = school.EmsCode;
        _config.Ent.SchoolId = school.Id;
        _config.Ent.SchoolName = school.Name;
        _discovery = null;
        _config.Save();
    }

    /// <summary>Identité de l'élève, et l'établissement qui sert aux en-têtes d'API.</summary>
    public async Task<EntProfile> ResolveProfileAsync(CancellationToken token = default)
    {
        var client = new EntClient(this, _config, _profileHttp);
        try
        {
            EntProfile profile = await client.UserInfoAsync(token);
            if (!string.IsNullOrWhiteSpace(profile.SchoolId))
            {
                _config.Ent.SchoolId = profile.SchoolId;
            }
            if (!string.IsNullOrWhiteSpace(profile.SchoolName))
            {
                _config.Ent.SchoolName = profile.SchoolName;
            }
            _config.Ent.Sub = profile.Sub;
            _config.Ent.StudentId = profile.StudentId;
            _config.Ent.ClassName = profile.ClassName;
            _config.Ent.FirstName = profile.FirstName;
            _config.Ent.LastName = profile.LastName;
            _config.Save();
            return profile;
        }
        catch (EntAuthException)
        {
            await ResolveSchoolAsync(token);
            return await client.UserInfoAsync(token);
        }
    }

    /// <summary>Recherche l'établissement par son nom quand l'API ne le donne pas d'elle-même.</summary>
    private async Task ResolveSchoolAsync(CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(_config.Ent.SchoolId) || string.IsNullOrWhiteSpace(_config.Ent.SchoolName))
        {
            return;
        }
        string query = $"{ApiBase}/schools?filter%5Btext%5D={Uri.EscapeDataString(_config.Ent.SchoolName)}&page%5Blimit%5D=10&page%5Boffset%5D=0";
        using var request = new HttpRequestMessage(HttpMethod.Get, query);
        request.Headers.TryAddWithoutValidation("x-skolengo-date-format", "utc");
        using HttpResponseMessage response = await _http.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
        {
            return;
        }
        JsonNode? payload = JsonNode.Parse(await response.Content.ReadAsStringAsync(token));
        if (payload?["data"] is not JsonArray data || data.Count == 0)
        {
            return;
        }

        // Une recherche par nom est approximative : sans correspondance nette,
        // on garde l'ENT choisi. Choisir un autre établissement changerait de
        // région, donc de page de connexion.
        string wanted = Normalize(_config.Ent.SchoolName);
        JsonNode? chosen = data.FirstOrDefault(node =>
            Normalize(node?["attributes"]?["name"]?.GetValue<string>() ?? "") == wanted);
        chosen ??= data.Count == 1 ? data[0] : null;
        if (chosen is null)
        {
            return;
        }

        string id = chosen["id"]?.GetValue<string>() ?? "";
        JsonNode? attributes = chosen["attributes"];
        if (!string.IsNullOrWhiteSpace(id))
        {
            _config.Ent.SchoolId = id;
        }
        if (attributes?["name"]?.GetValue<string>() is { Length: > 0 } name)
        {
            _config.Ent.SchoolName = name;
        }
        if (string.IsNullOrWhiteSpace(_config.Ent.EmsCode) &&
            attributes?["emsCode"]?.GetValue<string>() is { Length: > 0 } ems)
        {
            _config.Ent.EmsCode = ems;
        }
        _config.Save();
    }

    private static string Normalize(string value) => string.Join(" ",
        value.ToLowerInvariant().Replace('\'', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private async Task<JsonNode> DiscoverAsync(CancellationToken token = default)
    {
        if (_discovery is not null)
        {
            return _discovery;
        }
        string url = string.IsNullOrWhiteSpace(_config.Ent.WellKnown)
            ? "https://sso.monbureaunumerique.fr/oidc/.well-known"
            : _config.Ent.WellKnown;
        try
        {
            string body = await _http.GetStringAsync(url, token);
            JsonNode? payload = JsonNode.Parse(body);
            if (payload?["authorization_endpoint"] is null || payload["token_endpoint"] is null)
            {
                throw new EntAuthException("Le SSO a renvoyé une configuration inattendue.");
            }
            _discovery = payload;
            return payload;
        }
        catch (HttpRequestException error)
        {
            throw new EntAuthException($"Impossible de joindre le SSO : {error.Message}");
        }
        catch (JsonException)
        {
            throw new EntAuthException("Réponse du SSO illisible.");
        }
    }

    private async Task<JsonObject> TokenRequestAsync(string url, Dictionary<string, string> data,
        CancellationToken token)
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));
        JsonObject payload = await SendTokenAsync(url, data, basic, token);
        return payload;
    }

    private async Task<JsonObject> SendTokenAsync(string url, Dictionary<string, string> data, string basic,
        CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(data),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        using HttpResponseMessage response = await _http.SendAsync(request, token);
        string body = await response.Content.ReadAsStringAsync(token);

        if (response.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Unauthorized)
        {
            var retry = new Dictionary<string, string>(data)
            {
                ["client_id"] = ClientId,
                ["client_secret"] = ClientSecret,
            };
            using var second = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new FormUrlEncodedContent(retry),
            };
            using HttpResponseMessage retried = await _http.SendAsync(second, token);
            body = await retried.Content.ReadAsStringAsync(token);
            response.Dispose();
            if (!retried.IsSuccessStatusCode)
            {
                throw new EntAuthException($"Le SSO a refusé la demande de jeton ({(int)retried.StatusCode}).");
            }
        }
        else if (!response.IsSuccessStatusCode)
        {
            throw new EntAuthException($"Le SSO a refusé la demande de jeton ({(int)response.StatusCode}).");
        }

        JsonNode? parsed = JsonNode.Parse(body);
        if (parsed is not JsonObject tokens || tokens["access_token"] is null)
        {
            throw new EntAuthException("Réponse de jeton inattendue.");
        }
        return tokens;
    }

    private void Store(JsonObject payload)
    {
        var tokens = (JsonObject)payload.DeepClone();
        if (tokens["expires_in"] is JsonNode seconds &&
            int.TryParse(seconds.ToString(), out int lifetime))
        {
            tokens["expires_at"] = DateTimeOffset.UtcNow.AddSeconds(lifetime).ToString("O");
            tokens.Remove("expires_in");
        }
        _tokens = tokens;
        _secrets.Set(TokenSecret, tokens.ToJsonString());
    }

    private void LoadTokens()
    {
        string raw = _secrets.Get(TokenSecret);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }
        try
        {
            _tokens = JsonNode.Parse(raw) as JsonObject;
        }
        catch (JsonException)
        {
            _tokens = null;
        }
    }

    private void ApplyClaims()
    {
        JsonNode? claims = Claims();
        if (claims is null)
        {
            return;
        }
        _config.Ent.Sub = claims["sub"]?.GetValue<string>() ?? "";
        _config.Ent.FirstName = claims["given_name"]?.GetValue<string>()
            ?? claims["givenName"]?.GetValue<string>() ?? "";
        _config.Save();
    }

    /// <summary>Le jeton d'identité doit porter le nonce envoyé à l'autorisation.</summary>
    private static bool NonceMatches(JsonObject payload, string expectedNonce)
    {
        if (expectedNonce.Length == 0 || payload["id_token"]?.GetValue<string>() is not { Length: > 0 } idToken)
        {
            return false;
        }
        JsonNode? claims = DecodeJwtPayload(idToken);
        string nonce = claims?["nonce"]?.GetValue<string>() ?? "";
        return nonce.Length > 0 && string.Equals(nonce, expectedNonce, StringComparison.Ordinal);
    }

    private JsonNode? Claims() => DecodeJwtPayload(_tokens?["id_token"]?.GetValue<string>() ?? "");

    private static JsonNode? DecodeJwtPayload(string idToken)
    {
        if (string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }
        string[] parts = idToken.Split('.');
        if (parts.Length < 2)
        {
            return null;
        }
        string payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        try
        {
            return JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }

    private static string ExtractQueryParameter(string callbackUrl, string name)
    {
        if (!Uri.TryCreate(callbackUrl, UriKind.Absolute, out Uri? uri))
        {
            return "";
        }

        string? value = null;
        foreach (string parameter in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] pair = parameter.Split('=', 2);
            if (!Uri.UnescapeDataString(pair[0].Replace('+', ' ')).Equals(name, StringComparison.Ordinal))
            {
                continue;
            }
            if (value is not null)
            {
                return "";
            }
            value = pair.Length == 2
                ? Uri.UnescapeDataString(pair[1].Replace('+', ' '))
                : "";
        }
        return value ?? "";
    }
}

/// <summary>Identité de l'élève telle que l'ENT la connaît.</summary>
public sealed class EntProfile
{
    public string Sub { get; init; } = "";
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string ClassName { get; init; } = "";
    public string SchoolName { get; init; } = "";
    public string SchoolId { get; init; } = "";
    public string StudentId { get; init; } = "";

    public string DisplayName => $"{FirstName} {LastName}".Trim();
}
