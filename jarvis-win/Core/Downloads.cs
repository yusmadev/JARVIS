using System.IO;
using System.Net.Http;

namespace Jarvis.Core;

/// <summary>Téléchargements avec écriture temporaire puis renommage.</summary>
public static class Downloads
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    public static async Task DownloadAsync(string url, string target, IProgress<string>? progress,
        CancellationToken token = default, string label = "")
    {
        string? folder = Path.GetDirectoryName(target);
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
        }

        using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? -1;
        await using Stream source = await response.Content.ReadAsStreamAsync(token);
        string temp = target + ".part";
        await using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            byte[] buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), token);
                done += read;
                if (total > 0)
                {
                    progress?.Report($"{label} {done * 100 / total} %");
                }
            }
        }
        File.Move(temp, target, overwrite: true);
    }
}
