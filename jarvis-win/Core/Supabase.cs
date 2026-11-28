using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

/// <summary>
/// Le projet Supabase de l'élève : un compte facultatif, utile pour retrouver
/// son profil sur un autre ordinateur. Seul le jeton anonyme (public) est
/// enregistré dans le coffre ; le mot de passe ne quitte jamais la machine.
/// </summary>
public sealed class SupabaseSettings
{
    /// <summary>L'adresse du projet, par exemple https://abcdefgh.supabase.co</summary>
    public string Url { get; set; } = "";

    /// <summary>Le dernier compte utilisé, gardé pour l'afficher dans les réglages.</summary>
    public string Email { get; set; } = "";
}

/// <summary>Une session Supabase : le jeton d'accès et l'identité du compte.</summary>
public sealed record SupabaseSession(string AccessToken, string RefreshToken, string Email, string Name);

public sealed class SupabaseException(string message) : Exception(message);

/// <summary>
/// Le client d'authentification Supabase (GoTrue), en REST : pas de SDK, donc
/// pas de dépendance à embarquer dans l'installeur. L'inscription et la
/// connexion par mot de passe suffisent pour retrouver son profil.
/// </summary>
public sealed class Supabase(AppConfig config, SecretStore secrets)
{
    /// <summary>Jeton anonyme du projet (clé « anon public »).</summary>
    public const string AnonSecret = "supabase";

    public const string AccessSecret = "supabase.access";

    public const string RefreshSecret = "supabase.refresh";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    public string Url => (config.Supabase.Url ?? "").Trim().TrimEnd('/');

    public bool Configured => Url.Length > 0 && secrets.Has(AnonSecret);

    public bool SignedIn => secrets.Has(AccessSecret);

    public string Email => secrets.Get(AccessSecret).Length > 0
        ? secrets.Get("supabase.email")
        : "";

    public async Task<SupabaseSession> SignUpAsync(string email, string password,
        CancellationToken token = default)
    {
        JsonObject body = await PostAsync("signup", new JsonObject
        {
            ["email"] = email.Trim(),
            ["password"] = password,
        }, token);
        if (body["access_token"]?.GetValue<string>() is not { Length: > 0 })
        {
            // Supabase peut demander une confirmation par courriel : le compte
            // existe, mais aucune session n'est encore ouverte.
            throw new SupabaseException(
                "Compte créé. Ouvre le courriel de confirmation, puis reviens te connecter.");
        }
        return Store(body);
    }

    public async Task<SupabaseSession> SignInAsync(string email, string password,
        CancellationToken token = default)
    {
        JsonObject body = await PostAsync("token?grant_type=password", new JsonObject
        {
            ["email"] = email.Trim(),
            ["password"] = password,
        }, token);
        return Store(body);
    }

    public Task SignOutAsync(CancellationToken token = default)
    {
        secrets.Set(AccessSecret, "");
        secrets.Set(RefreshSecret, "");
        secrets.Set("supabase.email", "");
        return Task.CompletedTask;
    }

    /// <summary>Vérifie que la session enregistrée est encore acceptée.</summary>
    public async Task<string> UserEmailAsync(CancellationToken token = default)
    {
        if (!SignedIn)
        {
            throw new SupabaseException("Aucun compte connecté.");
        }
        if (Url.Length == 0)
        {
            throw new SupabaseException("Adresse du projet manquante.");
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Url}/auth/v1/user");
        request.Headers.TryAddWithoutValidation("apikey", secrets.Get(AnonSecret));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secrets.Get(AccessSecret));
        using HttpResponseMessage response = await Http.SendAsync(request, token);
        string text = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            throw new SupabaseException(response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                ? "Session expirée : reconnecte-toi."
                : "Supabase a répondu " + (int)response.StatusCode + ".");
        }
        return JsonNode.Parse(text)?["email"]?.GetValue<string>() ?? "";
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
        secrets.Set("supabase.email", email);
        return new SupabaseSession(access, refresh, email, name.Trim());
    }

    private async Task<JsonObject> PostAsync(string path, JsonObject body, CancellationToken token)
    {
        if (Url.Length == 0 || !secrets.Has(AnonSecret))
        {
            throw new SupabaseException("Adresse du projet ou clé publique manquante (Réglages → Compte).");
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Url}/auth/v1/{path}");
        request.Headers.TryAddWithoutValidation("apikey", secrets.Get(AnonSecret));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secrets.Get(AnonSecret));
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
            _ when lower.Contains("invalid login credentials") =>
                "Courriel ou mot de passe incorrect.",
            _ when lower.Contains("user already registered") =>
                "Ce courriel a déjà un compte : connecte-toi.",
            _ when lower.Contains("password should be at least") =>
                "Mot de passe trop court (six caractères au minimum).",
            _ when lower.Contains("unable to validate email") || lower.Contains("invalid email") =>
                "Adresse de courriel invalide.",
            _ when lower.Contains("email not confirmed") =>
                "Confirme d'abord ton courriel, puis connecte-toi.",
            _ when lower.Contains("rate limit") =>
                "Trop d'essais en peu de temps : attends une minute.",
            _ => raw,
        };
    }
}
