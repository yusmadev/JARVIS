using System.IO;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le serveur local de Jarvis, exercé pour de vrai : un faux service redirige
/// vers lui, il rend le code, Jarvis l'échange et garde les jetons. Aucun
/// navigateur, aucun compte, aucun réseau.
/// </summary>
[Collection("oauth-browser")]
public sealed class OAuthLoopbackTests
{
    private static OAuthApp App(FakeOAuthServer server) => new(
        "faux",
        "Faux",
        server.Base + "/authorize",
        server.Base + "/token",
        ["read"],
        ClientId: "client-test");

    [Fact]
    public async Task LeFluxCompletEchangeLeCodeEtGardeLesJetons()
    {
        using var server = new FakeOAuthServer();
        string path = Path.Combine(Path.GetTempPath(), "jarvis-oauth-" + Guid.NewGuid() + ".dat");
        try
        {
            var secrets = new SecretStore(path);
            OAuth.BrowserOverride = server.BrowseAsync;

            OAuthTokens tokens = await OAuth.SignInAsync(App(server), secrets);

            Assert.Equal("acces-1", tokens.AccessToken);
            Assert.True(OAuth.IsConnected(secrets, "faux"));
            Assert.Equal(1, server.TokenCalls);
            // L'échange doit prouver le vérificateur PKCE, pas seulement le code.
            Assert.Contains("grant_type=authorization_code", server.LastTokenBody, StringComparison.Ordinal);
            Assert.Contains("code_verifier=", server.LastTokenBody, StringComparison.Ordinal);
            Assert.Contains("client_id=client-test", server.LastTokenBody, StringComparison.Ordinal);
        }
        finally
        {
            OAuth.BrowserOverride = null;
            File.Delete(path);
        }
    }

    [Fact]
    public async Task UnEtatQuiNeCorrespondPasEstRefuseSansEchangerLeCode()
    {
        using var server = new FakeOAuthServer { EchoState = false };
        string path = Path.Combine(Path.GetTempPath(), "jarvis-oauth-" + Guid.NewGuid() + ".dat");
        try
        {
            var secrets = new SecretStore(path);
            OAuth.BrowserOverride = server.BrowseAsync;

            await Assert.ThrowsAsync<OAuthException>(() => OAuth.SignInAsync(App(server), secrets));

            Assert.Equal(0, server.TokenCalls);
            Assert.False(OAuth.IsConnected(secrets, "faux"));
        }
        finally
        {
            OAuth.BrowserOverride = null;
            File.Delete(path);
        }
    }
}
