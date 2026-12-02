using System.IO;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le flux OAuth se vérifie sans navigateur : le défi PKCE a un vecteur
/// officiel, et l'URL d'autorisation doit contenir tout ce que le service
/// exigera au retour.
/// </summary>
public sealed class OAuthTests
{
    [Fact]
    public void ChallengeMatchesTheRfc7636Vector()
    {
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
            OAuth.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    }

    [Fact]
    public void AuthorizeUrlCarriesPkceStateAndScopes()
    {
        string url = OAuth.BuildAuthorizeUrl(OAuthApps.Todoist, "client-123", "state-abc",
            "verifier-def", "http://127.0.0.1:43117/callback");

        Assert.StartsWith("https://app.todoist.com/oauth/authorize?", url, StringComparison.Ordinal);
        Assert.Contains("client_id=client-123", url, StringComparison.Ordinal);
        Assert.Contains("state=state-abc", url, StringComparison.Ordinal);
        Assert.Contains("code_challenge_method=S256", url, StringComparison.Ordinal);
        Assert.Contains("response_type=code", url, StringComparison.Ordinal);
        // Todoist refuse plusieurs permissions à l'enregistrement : une seule
        // portée, celle qui couvre la lecture et l'ajout de tâches.
        Assert.Contains("scope=data%3Aread_write", url, StringComparison.Ordinal);
        Assert.Contains("redirect_uri=http%3A%2F%2F127.0.0.1%3A43117%2Fcallback", url,
            StringComparison.Ordinal);
    }

    [Fact]
    public void CallbackQueryIsReadBackWithEscapesAndPlus()
    {
        string target = "/callback?code=abc%2Bdef&error=&state=s+t";
        Assert.Equal("abc+def", OAuth.QueryValue(target, "code"));
        Assert.Equal("s t", OAuth.QueryValue(target, "state"));
        Assert.Equal("", OAuth.QueryValue(target, "error"));
        Assert.Equal("", OAuth.QueryValue("/callback", "code"));
    }

    [Fact]
    public void RedirectUriStaysOnLoopback()
    {
        Assert.Equal("http://127.0.0.1:43117/callback", OAuth.RedirectUri(43117));
        // Supabase reçoit l'état dans le chemin : ses propres paramètres de
        // retour ne peuvent donc pas l'écraser.
        Assert.Equal("http://127.0.0.1:43117/callback/state-1",
            OAuth.RedirectUri(43117, "state-1"));
    }

    [Fact]
    public async Task LeCompteRefuseProprementTantQueLeProjetNEstPasRenseigne()
    {
        string path = Path.Combine(Path.GetTempPath(), "jarvis-oauth-" + Guid.NewGuid() + ".dat");
        try
        {
            // Le projet livré est renseigné : ce test vise l'état « vide », donc
            // il l'impose au lieu de dépendre de SupabaseProject.
            var supabase = new Supabase(new SecretStore(path), "", "");
            Assert.False(supabase.Configured);
            // Aucun navigateur ne doit s'ouvrir : l'erreur est immédiate et lisible.
            await Assert.ThrowsAsync<SupabaseException>(() => supabase.SignInWithGoogleAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void NotionIsDeclaredWithoutAShippedClientId()
    {
        // Tant que l'application Notion n'est pas enregistrée, la connexion doit
        // refuser proprement au lieu d'ouvrir une page d'erreur.
        Assert.Equal("", OAuthApps.Notion.ClientId);
        Assert.Equal("https://api.notion.com/v1/oauth/token", OAuthApps.Notion.TokenUrl);
    }
}
