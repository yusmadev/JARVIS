using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>
/// « Se connecter avec OpenRouter » : le flux OAuth PKCE officiel. L'élève se
/// connecte dans son navigateur, autorise Jarvis, et le service renvoie une clé
/// API propre à son compte — sans copier-coller, sans mot de passe confié à
/// l'application.
/// </summary>
public static class OpenRouterAuth
{
    /// <summary>Le défi PKCE S256 d'un vérificateur (RFC 7636).</summary>
    public static string Challenge(string verifier) => OAuth.Challenge(verifier);

    public static string AuthorizationUrl(string callback, string challenge) =>
        "https://openrouter.ai/auth?callback_url=" + Uri.EscapeDataString(callback) +
        "&code_challenge=" + challenge + "&code_challenge_method=S256";

    /// <summary>Ouvre la connexion, attend le retour et renvoie la clé reçue.</summary>
    public static async Task<string> SignInAsync(CancellationToken token = default)
    {
        // Un petit serveur TCP local plutôt que HttpListener : aucune réservation
        // d'URL Windows n'est nécessaire, donc aucun droit administrateur.
        string verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string callback = $"http://127.0.0.1:{port}/callback";

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            Process.Start(new ProcessStartInfo(AuthorizationUrl(callback, Challenge(verifier)))
            {
                UseShellExecute = true,
            });

            using TcpClient client = await listener.AcceptTcpClientAsync(timeout.Token);
            using NetworkStream stream = client.GetStream();
            var buffer = new byte[8192];
            int read = await stream.ReadAsync(buffer, timeout.Token);
            string request = Encoding.ASCII.GetString(buffer, 0, read);
            string firstLine = request.Split("\r\n", StringSplitOptions.None)[0];
            string target = firstLine.Split(' ').ElementAtOrDefault(1) ?? "/";
            string code = QueryValue(target, "code");
            string error = QueryValue(target, "error");

            bool refused = error.Length > 0 || code.Length == 0;
            byte[] page = Encoding.UTF8.GetBytes(OAuthPage.Render(
                refused ? "Connexion interrompue" : "Connexion terminée",
                refused
                    ? "La connexion a été refusée. Tu peux fermer cet onglet et revenir à Jarvis."
                    : "Tu peux fermer cet onglet et revenir à Jarvis.",
                !refused));
            string head = "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\n" +
                          "Cache-Control: no-store\r\n" +
                          $"Content-Length: {page.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), timeout.Token);
            await stream.WriteAsync(page, timeout.Token);

            if (error.Length > 0)
            {
                throw new LlmException("OpenRouter a refusé la connexion (" + error + ").");
            }
            if (code.Length == 0)
            {
                throw new LlmException("OpenRouter n'a pas renvoyé de code d'autorisation.");
            }

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            string payload = JsonSerializer.Serialize(new
            {
                code,
                code_verifier = verifier,
                code_challenge_method = "S256",
            });
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using HttpResponseMessage response =
                await http.PostAsync("https://openrouter.ai/api/v1/auth/keys", content, token);
            string body = await response.Content.ReadAsStringAsync(token);
            if (!response.IsSuccessStatusCode)
            {
                throw new LlmException("OpenRouter a refusé l'échange : " + body);
            }
            using JsonDocument document = JsonDocument.Parse(body);
            string key = document.RootElement.TryGetProperty("key", out JsonElement value)
                ? value.GetString() ?? ""
                : "";
            if (key.Length == 0)
            {
                throw new LlmException("OpenRouter n'a pas renvoyé de clé.");
            }
            return key;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new LlmException("Connexion OpenRouter expirée (5 minutes).");
        }
        finally
        {
            listener.Stop();
        }
    }

    private static string QueryValue(string target, string name) => OAuth.QueryValue(target, name);
}
