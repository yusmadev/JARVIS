using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

/// <summary>Une session Supabase : le jeton d'accès et l'identité du compte.</summary>
public sealed record SupabaseSession(string AccessToken, string RefreshToken, string Email, string Name);

public sealed class SupabaseException(string message) : Exception(message);

/// <summary>
/// Le compte Jarvis, sur le projet Supabase de l'application. La connexion
/// passe par Google : le navigateur s'ouvre, l'élève choisit son compte, et
/// Jarvis reçoit une session. Ni mot de passe, ni adresse de projet, ni clé à
/// coller — le projet est déjà dans l'application.
/// </summary>
public sealed class Supabase(SecretStore secrets, string? url = null, string? anonKey = null)
{
    public const string AccessSecret = "supabase.access";

    public const string RefreshSecret = "supabase.refresh";

    private const string EmailSecret = "supabase.email";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    /// <summary>Le projet est-il renseigné pour cette instance ?</summary>
    public bool Configured => BaseUrl.Length > 0 && Key.Length > 0;

    private string Key => anonKey ?? SupabaseProject.AnonKey;

    public bool SignedIn => secrets.Has(AccessSecret) || secrets.Has(RefreshSecret);

    public string Email => secrets.Get(EmailSecret);

    /// <summary>Ouvre Google dans le navigateur, puis garde la session reçue.</summary>
    public async Task<SupabaseSession> SignInWithGoogleAsync(CancellationToken token = default)
    {
        if (!Configured)
        {
            throw new SupabaseException(
                "Le compte n'est pas encore ouvert dans cette version de Jarvis.");
        }
        string verifier = OAuth.NewVerifier();
        string state = OAuth.NewState();
        string challenge = OAuth.Challenge(verifier);
        string code = await OAuth.ReceiveCodeAsync(redirect =>
            BaseUrl + "/auth/v1/authorize?provider=google" +
            "&redirect_to=" + Uri.EscapeDataString(redirect) +
            "&code_challenge=" + challenge + "&code_challenge_method=s256", state, token);
        JsonObject body = await TokenAsync("pkce", new JsonObject
        {
            ["auth_code"] = code,
            ["code_verifier"] = verifier,
        }, token);
        return Store(body);
    }

    /// <summary>Renouvelle la session sans redemander le navigateur.</summary>
    public async Task<SupabaseSession> RefreshAsync(CancellationToken token = default)
    {
        string refresh = secrets.Get(RefreshSecret);
        if (refresh.Length == 0)
        {
            throw new SupabaseException("Aucune session à renouveler : reconnecte-toi.");
        }
        try
        {
            JsonObject body = await TokenAsync("refresh_token", new JsonObject
            {
                ["refresh_token"] = refresh,
            }, token);
            return Store(body);
        }
        catch (SupabaseException)
        {
            await ForgiveAsync();
            throw;
        }
    }

    /// <summary>
    /// Ferme la session côté serveur, puis efface les jetons locaux. Un réseau
    /// coupé ne doit pas empêcher la déconnexion : on efface quand même.
    /// </summary>
    public async Task SignOutAsync(CancellationToken token = default)
    {
        string access = secrets.Get(AccessSecret);
        if (Configured && access.Length > 0)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "/auth/v1/logout");
                request.Headers.TryAddWithoutValidation("apikey", Key);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
                using HttpResponseMessage _ = await Http.SendAsync(request, token);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // Hors ligne : la session expirera d'elle-même côté serveur.
            }
        }
        await ForgiveAsync();
    }

    /// <summary>Vérifie que la session enregistrée est encore acceptée.</summary>
    public async Task<string> UserEmailAsync(CancellationToken token = default) =>
        (await UserAsync(token))["email"]?.GetValue<string>() ?? "";

    /// <summary>L'identifiant du compte, clé de sa ligne de profil.</summary>
    public async Task<string> UserIdAsync(CancellationToken token = default) =>
        (await UserAsync(token))["id"]?.GetValue<string>() ?? "";

    /// <summary>Envoie le profil local dans la ligne du compte.</summary>
    public async Task SaveProfileAsync(AppConfig config, CancellationToken token = default)
    {
        string id = await UserIdAsync(token);
        if (id.Length == 0)
        {
            throw new SupabaseException("Compte sans identifiant : reconnecte-toi.");
        }
        JsonObject row = ProfileRow(config);
        row["id"] = id;
        using HttpResponseMessage response = await SendAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                BaseUrl + "/rest/v1/profiles?on_conflict=id");
            request.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=minimal");
            request.Content = new StringContent(new JsonArray(row).ToJsonString(), Encoding.UTF8,
                "application/json");
            return request;
        }, token);
        if (!response.IsSuccessStatusCode)
        {
            throw new SupabaseException(ExplainRest(response.StatusCode));
        }
    }

    /// <summary>Reprend le profil du compte s'il existe. Faux : rien à reprendre.</summary>
    public async Task<bool> LoadProfileAsync(AppConfig config, CancellationToken token = default)
    {
        string id = await UserIdAsync(token);
        if (id.Length == 0)
        {
            throw new SupabaseException("Compte sans identifiant : reconnecte-toi.");
        }
        using HttpResponseMessage response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get,
            BaseUrl + "/rest/v1/profiles?id=eq." + Uri.EscapeDataString(id) +
            "&select=first_name,class_name,tone,theme&limit=1"), token);
        if (!response.IsSuccessStatusCode)
        {
            throw new SupabaseException(ExplainRest(response.StatusCode));
        }
        string text = await response.Content.ReadAsStringAsync(token);
        if (JsonNode.Parse(text) is not JsonArray rows || rows.Count == 0 ||
            rows[0] is not JsonObject row)
        {
            return false;
        }
        config.StudentName = Text(row, "first_name");
        config.ClassName = Text(row, "class_name");
        config.Persona.Tone = Text(row, "tone");
        config.Ui.Theme = Text(row, "theme");
        config.Persona.Normalize();
        config.Ui.Normalize();
        config.Save();
        return true;
    }

    /// <summary>La ligne envoyée à Supabase : seulement ce qui se retrouve ailleurs.</summary>
    internal static JsonObject ProfileRow(AppConfig config) => new()
    {
        ["first_name"] = (config.StudentName ?? "").Trim(),
        ["class_name"] = (config.ClassName ?? "").Trim(),
        ["tone"] = config.Persona.Tone,
        ["theme"] = config.Ui.Theme,
        ["updated_at"] = DateTimeOffset.UtcNow.ToString("O"),
    };

    private static string Text(JsonObject row, string key) =>
        row[key]?.GetValue<string>() ?? "";

    private string BaseUrl => (url ?? SupabaseProject.Url).Trim().TrimEnd('/');

    /// <summary>Efface les jetons locaux, sans toucher au serveur.</summary>
    private Task ForgiveAsync()
    {
        secrets.Set(AccessSecret, "");
        secrets.Set(RefreshSecret, "");
        secrets.Set(EmailSecret, "");
        return Task.CompletedTask;
    }

    /// <summary>Les informations du compte ; un 401 déclenche un seul renouvellement.</summary>
    private async Task<JsonObject> UserAsync(CancellationToken token)
    {
        if (!SignedIn)
        {
            throw new SupabaseException("Aucun compte connecté.");
        }
        HttpResponseMessage response = await GetUserAsync(token);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            await RefreshAsync(token);
            response = await GetUserAsync(token);
        }
        using (response)
        {
            string text = await response.Content.ReadAsStringAsync(token);
            if (!response.IsSuccessStatusCode)
            {
                throw new SupabaseException(response.StatusCode == HttpStatusCode.Unauthorized
                    ? "Session expirée : reconnecte-toi avec Google."
                    : "Supabase a répondu " + (int)response.StatusCode + ".");
            }
            return JsonNode.Parse(text) as JsonObject
                ?? throw new SupabaseException("Réponse inattendue de Supabase.");
        }
    }

    private async Task<HttpResponseMessage> GetUserAsync(CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + "/auth/v1/user");
        request.Headers.TryAddWithoutValidation("apikey", Key);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
            secrets.Get(AccessSecret));
        return await Http.SendAsync(request, token);
    }

    /// <summary>Une requête REST signée ; un 401 déclenche un seul renouvellement.</summary>
    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> build,
        CancellationToken token)
    {
        HttpResponseMessage response = await SendOnceAsync(build, token);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }
        response.Dispose();
        await RefreshAsync(token);
        return await SendOnceAsync(build, token);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(Func<HttpRequestMessage> build,
        CancellationToken token)
    {
        using HttpRequestMessage request = build();
        request.Headers.TryAddWithoutValidation("apikey", Key);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
            secrets.Get(AccessSecret));
        return await Http.SendAsync(request, token);
    }

    private async Task<JsonObject> TokenAsync(string grant, JsonObject body, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            BaseUrl + "/auth/v1/token?grant_type=" + grant);
        request.Headers.TryAddWithoutValidation("apikey", Key);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string text = await response.Content.ReadAsStringAsync(token);
        JsonObject? parsed = null;
        try
        {
            parsed = JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            // Réponse non JSON (page d'erreur du réseau) : le message ci-dessous suffit.
        }
        if (!response.IsSuccessStatusCode)
        {
            throw new SupabaseException(Explain(parsed, response.StatusCode));
        }
        return parsed ?? throw new SupabaseException("Réponse inattendue de Supabase.");
    }

    private SupabaseSession Store(JsonObject body)
    {
        string access = body["access_token"]?.GetValue<string>() ?? "";
        string refresh = body["refresh_token"]?.GetValue<string>() ?? "";
        JsonNode? user = body["user"];
        string email = user?["email"]?.GetValue<string>() ?? "";
        string name = user?["user_metadata"]?["full_name"]?.GetValue<string>()
            ?? user?["user_metadata"]?["name"]?.GetValue<string>()
            ?? "";
        secrets.Set(AccessSecret, access);
        secrets.Set(RefreshSecret, refresh);
        secrets.Set(EmailSecret, email);
        return new SupabaseSession(access, refresh, email, name.Trim());
    }

    /// <summary>Les messages de GoTrue sont en anglais technique : on les traduit.</summary>
    private static string Explain(JsonObject? body, HttpStatusCode status)
    {
        string raw = body?["error_description"]?.GetValue<string>()
            ?? body?["msg"]?.GetValue<string>()
            ?? body?["message"]?.GetValue<string>()
            ?? body?["error"]?.GetValue<string>()
            ?? $"Erreur {(int)status}.";
        string lower = raw.ToLowerInvariant();
        return lower switch
        {
            _ when lower.Contains("invalid grant") || lower.Contains("invalid refresh token") =>
                "Session expirée : reconnecte-toi avec Google.",
            _ when lower.Contains("provider is not enabled") =>
                "La connexion Google n'est pas activée sur le projet Supabase.",
            _ when lower.Contains("rate limit") =>
                "Trop d'essais en peu de temps : attends une minute.",
            _ when lower.Contains("redirect") && lower.Contains("not allowed") =>
                "Adresse de retour non autorisée dans le projet Supabase.",
            _ => raw,
        };
    }

    /// <summary>Les refus de PostgREST parlent de politique ou de table absente.</summary>
    private static string ExplainRest(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => "Session expirée : reconnecte-toi avec Google.",
        HttpStatusCode.NotFound => "La table « profiles » n'existe pas encore dans le projet Supabase.",
        HttpStatusCode.Forbidden => "Le projet Supabase refuse l'accès à cette ligne (politique RLS).",
        _ => "Supabase a répondu " + (int)status + ".",
    };
}
