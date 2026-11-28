using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;

namespace Jarvis.Core;

/// <summary>Une voix neuronale gratuite du service de lecture d'Edge.</summary>
public sealed record EdgeVoice(string ShortName, string Label)
{
    public override string ToString() => Label;

    public string Locale => ShortName[..ShortName.IndexOf('-', 3)];

    public string VoiceName => ShortName[(ShortName.IndexOf('-', 3) + 1)..];

    public string Note => "Voix neuronale gratuite, lue en ligne (aucune clé).";
}

/// <summary>
/// Les voix naturelles de Microsoft Edge : gratuites, sans clé, bien plus
/// vivantes que les voix installées de Windows. Le texte part chez Microsoft
/// le temps de la synthèse, comme pour ElevenLabs.
/// </summary>
public static class EdgeTts
{
    private const string TrustedToken = "6A5AA1D4EAFF4E9FB37E23D68491D6F4";
    private const string GecVersion = "2-143.0.3650.75";

    private const string AudioFormat = "audio-24khz-48kbitrate-mono-mp3";

    /// <summary>Dernière requête envoyée : sert au diagnostic des refus du service.</summary>
    public static string LastRequest { get; private set; } = "";

    public static IReadOnlyList<EdgeVoice> Voices { get; } =
    [
        new EdgeVoice("fr-FR-DeniseNeural", "Denise — naturelle, féminine"),
        new EdgeVoice("fr-FR-HenriNeural", "Henri — naturelle, masculine"),
        new EdgeVoice("fr-FR-EloiseNeural", "Éloïse — jeune, féminine"),
        new EdgeVoice("fr-FR-RemyMultilingualNeural", "Rémy — posée, masculine"),
        new EdgeVoice("fr-FR-VivienneMultilingualNeural", "Vivienne — posée, féminine"),
    ];

    public static EdgeVoice Pick(string id)
    {
        EdgeVoice? chosen = Voices.FirstOrDefault(voice =>
            string.Equals(voice.ShortName, id, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(voice.Label, id, StringComparison.OrdinalIgnoreCase));
        return chosen ?? Voices[0];
    }

    public static async Task<byte[]> RenderAsync(string text, string voiceId, int rate,
        CancellationToken token = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(25));
        token = limit.Token;
        EdgeVoice voice = Pick(voiceId);
        // 5 % par cran : à 8 %, un cran au-dessus du neutre sonnait précipité
        // et mécanique.
        int percent = Math.Clamp(rate, -4, 4) * 5;
        string rateText = percent == 0 ? "+0%" : percent > 0 ? $"+{percent}%" : $"{percent}%";
        string requestId = Guid.NewGuid().ToString("N");

        string url = "wss://speech.platform.bing.com/consumer/speech/synthesize/readaloud/edge/v1" +
                     $"?TrustedClientToken={TrustedToken}" +
                     $"&Sec-MS-GEC={EdgeToken.Generate()}" +
                     $"&Sec-MS-GEC-Version={GecVersion}" +
                     $"&ConnectionId={requestId}";

        ClientWebSocket socket = await ConnectAsync(url, token);
        try
        {

        string speechConfig = System.Text.Json.JsonSerializer.Serialize(new
        {
            context = new
            {
                synthesis = new
                {
                    audio = new
                    {
                        metadataoptions = new
                        {
                            sentenceBoundaryEnabled = "false",
                            wordBoundaryEnabled = "false",
                        },
                        outputFormat = AudioFormat,
                    },
                },
            },
        }) + "\r\n";
        string configFrame = $"X-Timestamp:{Stamp()}\r\nContent-Type:application/json; charset=utf-8\r\n" +
            "Path:speech.config\r\n\r\n" + speechConfig;
        LastRequest = configFrame;
        await SendAsync(socket, configFrame, token);

        // La langue de la voix, pas « en-US » en dur : avec une balise anglaise
        // sur une voix française, le service applique une prosodie anglaise aux
        // mots français — c'est l'un des grains « robot » qu'on entendait.
        string ssml = "<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' " +
                      $"xml:lang='{voice.Locale}'>" +
            $"<voice name='{voice.ShortName}'>" +
            $"<prosody pitch='+0Hz' rate='{rateText}' volume='+0%'>" +
            System.Security.SecurityElement.Escape(text) +
            "</prosody></voice></speak>";
        string ssmlFrame = $"X-RequestId:{requestId}\r\nContent-Type:application/ssml+xml\r\n" +
            $"X-Timestamp:{Stamp()}\r\nPath:ssml\r\n\r\n" + ssml;
        LastRequest += "\n---\n" + ssmlFrame;
        await SendAsync(socket, ssmlFrame, token);

        using var audio = new MemoryStream();
        byte[] buffer = new byte[64 * 1024];
        while (true)
        {
            WebSocketReceiveResult result;
            using var message = new MemoryStream();
            do
            {
                result = await socket.ReceiveAsync(buffer, token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    throw new InvalidOperationException(
                        "le service a fermé la connexion : " + result.CloseStatus + " " +
                        result.CloseStatusDescription);
                }
                message.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (result.MessageType == WebSocketMessageType.Text)
            {
                string frame = Encoding.UTF8.GetString(message.ToArray());
                if (frame.Contains("Path:turn.end", StringComparison.Ordinal))
                {
                    break;
                }
                continue;
            }

            byte[] raw = message.ToArray();
            if (raw.Length < 2)
            {
                continue;
            }
            int headerLength = (raw[0] << 8) | raw[1];
            if (raw.Length < 2 + headerLength)
            {
                continue;
            }
            string headers = Encoding.UTF8.GetString(raw, 2, headerLength);
            if (headers.Contains("Path:audio", StringComparison.Ordinal))
            {
                audio.Write(raw, 2 + headerLength, raw.Length - 2 - headerLength);
            }
        }

        if (audio.Length == 0)
        {
            throw new InvalidOperationException("aucun audio renvoyé par le service");
        }
        return audio.ToArray();
        }
        finally
        {
            socket.Dispose();
        }
    }

    /// <summary>Ouvre la connexion, en réessayant quand le service limite le débit (429).</summary>
    private static async Task<ClientWebSocket> ConnectAsync(string url, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            var socket = new ClientWebSocket();
            socket.Options.SetRequestHeader("Pragma", "no-cache");
            socket.Options.SetRequestHeader("Cache-Control", "no-cache");
            socket.Options.SetRequestHeader("Origin", "chrome-extension://jdiccldimpdaibmpdkjnbmckianbfold");
            socket.Options.SetRequestHeader("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                "(KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36 Edg/143.0.0.0");
            socket.Options.SetRequestHeader("Accept-Language", "fr-FR,fr;q=0.9,en;q=0.8");
            socket.Options.SetRequestHeader("Cookie", "muid=" + Guid.NewGuid().ToString("N").ToUpperInvariant() + ";");
            try
            {
                await socket.ConnectAsync(new Uri(url), token);
                return socket;
            }
            catch (Exception ex) when (attempt < 3 && ex.Message.Contains("429"))
            {
                socket.Dispose();
                await Task.Delay(TimeSpan.FromSeconds(2 * Math.Pow(2, attempt)), token);
            }
            catch (Exception ex)
            {
                socket.Dispose();
                throw new InvalidOperationException("connexion au service impossible : " + ex.Message, ex);
            }
        }
    }

    /// <summary>Horodatage au format attendu par le service (style JavaScript, GMT).</summary>
    private static string Stamp() =>
        DateTime.UtcNow.ToString("ddd MMM dd yyyy HH:mm:ss 'GMT+0000 (Coordinated Universal Time)'Z",
            System.Globalization.CultureInfo.InvariantCulture);

    private static async Task SendAsync(ClientWebSocket socket, string payload, CancellationToken token)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(payload);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, token);
    }

}
