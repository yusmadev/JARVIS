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
public sealed class Supabase(SecretStore secrets)
{
    public const string AccessSecret = "supabase.access";

    public const string RefreshSecret = "supabase.refresh";

    private const string EmailSecret = "supabase.email";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    /// <summary>Le projet est-il renseigné dans cette version de Jarvis ?</summary>
    public static bool Configured => SupabaseProject.Configured;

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
            await SignOutAsync();
            throw;
        }
    }

    public Task SignOutAsync()
    {
        secrets.Set(AccessSecret, "");
        secrets.Set(RefreshSecret, "");
        secrets.Set(EmailSecret, "");
        return Task.CompletedTask;
    }

    /// <summary>Vérifie que la session enregistrée est encore acceptée.</summary>
    public async Task<string> UserEmailAsync(CancellationToken token = default)
    {
        if (!SignedIn)
        {
            throw new SupabaseException("Aucun compte connecté.");
        }
        string email = await ReadUserAsync(token);
        if (email.Length > 0)
        {
            return email;
        }
        // Jeton d'accès périmé : un renouvellement, puis une seule nouvelle tentative.
        await RefreshAsync(token);
        return await ReadUserAsync(token);
    }

    private string BaseUrl => SupabaseProject.Url.Trim().TrimEnd('/');

    private async Task<string> ReadUserAsync(CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + "/auth/v1/user");
        request.Headers.TryAddWithoutValidation("apikey", SupabaseProject.AnonKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
            secrets.Get(AccessSecret));
        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string text = await response.Content.ReadAsStringAsync(token);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            return "";
        }
        if (!response.IsSuccessStatusCode)
        {
            throw new SupabaseException("Supabase a répondu " + (int)response.StatusCode + ".");
        }
        return JsonNode.Parse(text)?["email"]?.GetValue<string>() ?? "";
    }

    private async Task<JsonObject> TokenAsync(string grant, JsonObject body, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            BaseUrl + "/auth/v1/token?grant_type=" + grant);
        request.Headers.TryAddWithoutValidation("apikey", SupabaseProject.AnonKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SupabaseProject.AnonKey);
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
    private static string Explain(JsonObject? body, System.Net.HttpStatusCode status)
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
}
