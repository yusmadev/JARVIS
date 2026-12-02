using System.Net;
using System.Net.Sockets;
using System.Text;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Partage du tableau : rien ne part avant que le code ait été présenté, un
/// code faux ne donne rien, et le bon code transmet le document entier. Ces
/// tests tiennent sur la boucle locale.
/// </summary>
public class BoardShareTests
{
    [Fact]
    public async Task UnInconnuSansLeCodeNeRecoitRien()
    {
        int port = FreePort();
        using BoardShare host = BoardShare.StartHost(port);
        host.Publish(Document());

        using var raw = new TcpClient();
        await raw.ConnectAsync(IPAddress.Loopback, port);

        // Avant la correction, le tableau partait dès la connexion : n'importe
        // qui sur le réseau le lisait sans connaître les six chiffres.
        Assert.Null(await ReadLineAsync(raw, TimeSpan.FromMilliseconds(700)));
    }

    [Fact]
    public async Task UnCodeFauxNeDonnePasLeTableau()
    {
        int port = FreePort();
        using BoardShare host = BoardShare.StartHost(port);
        string wrong = host.Code == "111111" ? "222222" : "111111";

        using BoardShare guest = BoardShare.StartGuest("127.0.0.1", wrong, port);
        bool received = false;
        guest.DocumentReceived += _ => received = true;

        host.Publish(Document());
        await Task.Delay(1200);

        Assert.False(received);
    }

    [Fact]
    public async Task LeBonCodeTransmetLeTableau()
    {
        int port = FreePort();
        using BoardShare host = BoardShare.StartHost(port);
        using BoardShare guest = BoardShare.StartGuest("127.0.0.1", host.Code, port);
        var received = new TaskCompletionSource<BoardDocument>(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.DocumentReceived += document => received.TrySetResult(document);

        await Task.Delay(400);
        host.Publish(Document());

        BoardDocument document = await received.Task.WaitAsync(TimeSpan.FromSeconds(6));
        Assert.Equal("Test partage", document.Title);
        BoardDot dot = Assert.IsType<BoardDot>(Assert.Single(document.Shapes));
        Assert.Equal("Sommet", dot.Id);
        Assert.Equal(120, dot.At.X, 3);
        Assert.Single(document.Steps);
    }

    private static BoardDocument Document() => new()
    {
        Title = "Test partage",
        Shapes = [new BoardDot { Id = "Sommet", At = new BoardPoint(120, 80) }],
        Steps = [new BoardStep("test", ["Sommet"], [], [])],
    };

    /// <summary>Port libre sur la boucle locale, pour ne pas dépendre d'un 47811 occupé.</summary>
    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    /// <summary>Lit une ligne, ou rend null si rien n'arrive avant le délai.</summary>
    private static async Task<string?> ReadLineAsync(TcpClient client, TimeSpan timeout)
    {
        var buffer = new byte[4096];
        var text = new StringBuilder();
        try
        {
            while (true)
            {
                int read = await client.GetStream()
                    .ReadAsync(buffer, 0, buffer.Length)
                    .WaitAsync(timeout);
                if (read == 0)
                {
                    return text.Length == 0 ? null : text.ToString();
                }
                for (int index = 0; index < read; index++)
                {
                    if (buffer[index] == (byte)'\n')
                    {
                        return text.ToString();
                    }
                    text.Append((char)buffer[index]);
                }
            }
        }
        catch (TimeoutException)
        {
            return null;
        }
    }
}
