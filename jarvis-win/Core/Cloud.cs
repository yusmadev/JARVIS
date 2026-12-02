using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>
/// Où vit la sauvegarde en ligne. L'URL et la clé publique (« anon ») sont
/// celles du projet Supabase ; le jeton est propre à ce PC et n'est jamais
/// affiché ailleurs. Sans jeton, la base ne rend rien : les politiques RLS
/// comparent l'en-tête « x-jarvis-token » à la colonne.
/// </summary>
public sealed class CloudSettings
{
    public string Url { get; set; } = "https://lrmnovhhxgfjbjcocyxe.supabase.co";

    public string Key { get; set; } =
        "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6ImxybW5vdmhoeGdmamJqY29jeXhlIiwicm9sZSI6ImFub24iLCJpYXQiOjE3OTU4ODIzNDksImV4cCI6MjExMTQ1ODM0OX0.Lja98ZgK4ILOumI8I3Hw7ERcZqxBuglHuLGTxvdEZVc";

    /// <summary>Le secret de la ligne ; créé au premier envoi.</summary>
    public string Token { get; set; } = "";

    /// <summary>La ligne de ce PC dans la table.</summary>
    public string Row { get; set; } = "principal";

    public bool Ready => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(Key);
}

/// <summary>
/// La sauvegarde en ligne, par PostgREST : un instantané des réglages et du
/// profil, une ligne par PC. Aucun secret (clés d'API, mots de passe) n'y
/// entre : ils restent dans le coffre local.
/// </summary>
internal static class Cloud
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<string> PushAsync(AppConfig config)
    {
        CloudSettings cloud = config.Cloud;
        if (!cloud.Ready)
        {
            return "Adresse ou clé Supabase manquante.";
        }

        if (string.IsNullOrWhiteSpace(cloud.Token))
        {
            cloud.Token = Guid.NewGuid().ToString("N");
            config.Save();
        }

        var snapshot = new
        {
            name = config.StudentName,
            className = config.ClassName,
            persona = config.Persona,
            themeMode = config.Ui.ThemeMode,
            orbSize = config.Ui.OrbSize,
            textScale = config.Ui.TextScale,
            reduceMotion = config.Ui.ReduceMotion,
            savedAt = DateTimeOffset.UtcNow,
            version = typeof(Cloud).Assembly.GetName().Version?.ToString(3) ?? "",
        };

        string body = JsonSerializer.Serialize(new[]
        {
            new { id = cloud.Row, token = cloud.Token, payload = snapshot },
        }, Json);

        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{cloud.Url.TrimEnd('/')}/rest/v1/jarvis_snapshots?on_conflict=id")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        Headers(request, cloud);
        request.Headers.TryAddWithoutValidation("Prefer", "resolution=merge-duplicates,return=minimal");

        try
        {
            using HttpResponseMessage response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                return "Supabase a refusé l'envoi (" + (int)response.StatusCode + "). " +
                       Short(await response.Content.ReadAsStringAsync());
            }
            return "Envoyé à " + DateTime.Now.ToString("HH:mm", CultureInfo.CurrentCulture) + ".";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Envoi impossible : " + ex.Message;
        }
    }

    /// <summary>Relit la ligne et réapplique profil, persona et apparence.</summary>
    public static async Task<(bool Ok, string Message)> PullAsync(AppConfig config)
    {
        CloudSettings cloud = config.Cloud;
        if (!cloud.Ready || string.IsNullOrWhiteSpace(cloud.Token))
        {
            return (false, "Aucune sauvegarde : envoie d'abord ce PC.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{cloud.Url.TrimEnd('/')}/rest/v1/jarvis_snapshots?id=eq.{Uri.EscapeDataString(cloud.Row)}&select=payload");
        Headers(request, cloud);

        try
        {
            using HttpResponseMessage response = await Http.SendAsync(request);
            string text = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                return (false, "Supabase a refusé la lecture (" + (int)response.StatusCode + "). " + Short(text));
            }

            using JsonDocument document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() == 0)
            {
                return (false, "La ligne existe mais son contenu est vide.");
            }

            JsonElement payload = document.RootElement[0].GetProperty("payload");
            if (payload.TryGetProperty("name", out JsonElement name))
            {
                config.StudentName = name.GetString() ?? config.StudentName;
            }
            if (payload.TryGetProperty("className", out JsonElement className))
            {
                config.ClassName = className.GetString() ?? config.ClassName;
            }
            if (payload.TryGetProperty("persona", out JsonElement persona))
            {
                config.Persona = persona.Deserialize<PersonaSettings>(Json) ?? config.Persona;
            }
            if (payload.TryGetProperty("themeMode", out JsonElement theme))
            {
                config.Ui.ThemeMode = theme.GetString() ?? config.Ui.ThemeMode;
            }
            if (payload.TryGetProperty("orbSize", out JsonElement orb) && orb.TryGetDouble(out double size))
            {
                config.Ui.OrbSize = size;
            }
            if (payload.TryGetProperty("textScale", out JsonElement scale) && scale.TryGetDouble(out double textSize))
            {
                config.Ui.TextScale = textSize;
            }
            if (payload.TryGetProperty("reduceMotion", out JsonElement motion))
            {
                config.Ui.ReduceMotion = motion.ValueKind == JsonValueKind.True;
            }
            if (payload.TryGetProperty("savedAt", out JsonElement saved))
            {
                string? when = saved.GetString();
                if (DateTimeOffset.TryParse(when, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out DateTimeOffset stamp))
                {
                    config.Ui.Normalize();
                    config.Save();
                    return (true, "Restauré : sauvegarde du " + stamp.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture) + ".");
                }
            }

            config.Ui.Normalize();
            config.Save();
            return (true, "Réglages restaurés.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return (false, "Lecture impossible : " + ex.Message);
        }
    }

    private static void Headers(HttpRequestMessage request, CloudSettings cloud)
    {
        request.Headers.TryAddWithoutValidation("apikey", cloud.Key);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + cloud.Key);
        request.Headers.TryAddWithoutValidation("x-jarvis-token", cloud.Token);
    }

    private static string Short(string text) =>
        text.Length <= 160 ? text : text[..160] + "…";
}
