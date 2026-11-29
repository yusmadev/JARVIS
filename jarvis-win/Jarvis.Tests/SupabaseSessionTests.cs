using System.IO;
using System.Text.Json.Nodes;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Les appels Supabase que rien n'avait jamais exécutés : connexion PKCE,
/// renouvellement sur un 401, révocation à la déconnexion, envoi et relecture
/// du profil. Tout passe par un faux projet local, jamais par le réseau.
/// </summary>
[Collection("oauth-browser")]
public sealed class SupabaseSessionTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "jarvis-supabase-" + Guid.NewGuid() + ".dat");

    [Fact]
    public async Task LaConnexionGooglePoseLesJetonsEtLEmail()
    {
        using var server = new FakeSupabaseServer();
        string path = TempPath();
        try
        {
            var secrets = new SecretStore(path);
            var supabase = new Supabase(secrets, server.Base, "anon-test");
            OAuth.BrowserOverride = server.BrowseAsync;

            SupabaseSession session = await supabase.SignInWithGoogleAsync();

            Assert.Equal("acces-1", session.AccessToken);
            Assert.Equal(server.Email, supabase.Email);
            Assert.True(supabase.SignedIn);
            Assert.Equal("acces-1", secrets.Get(Supabase.AccessSecret));
            // L'échange doit prouver le vérificateur PKCE, pas seulement le code.
            JsonObject exchanged = (JsonObject)JsonNode.Parse(server.LastPkceBody)!;
            Assert.Equal("code-pkce", exchanged["auth_code"]!.GetValue<string>());
            Assert.True(exchanged["code_verifier"]!.GetValue<string>().Length >= 43);
        }
        finally
        {
            OAuth.BrowserOverride = null;
            File.Delete(path);
        }
    }

    [Fact]
    public async Task UnJetonRefuseEstRenouvelePuisLaRequeteEstRejouee()
    {
        using var server = new FakeSupabaseServer();
        string path = TempPath();
        try
        {
            var secrets = new SecretStore(path);
            var supabase = new Supabase(secrets, server.Base, "anon-test");
            OAuth.BrowserOverride = server.BrowseAsync;
            await supabase.SignInWithGoogleAsync();

            server.InvalidateSession();
            string email = await supabase.UserEmailAsync();

            Assert.Equal(server.Email, email);
            Assert.Equal(1, server.RefreshCalls);
            Assert.Equal("acces-2", secrets.Get(Supabase.AccessSecret));
            Assert.True(supabase.SignedIn);
        }
        finally
        {
            OAuth.BrowserOverride = null;
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LaDeconnexionRevoqueCoteServeurPuisEffaceLesJetons()
    {
        using var server = new FakeSupabaseServer();
        string path = TempPath();
        try
        {
            var secrets = new SecretStore(path);
            var supabase = new Supabase(secrets, server.Base, "anon-test");
            OAuth.BrowserOverride = server.BrowseAsync;
            await supabase.SignInWithGoogleAsync();

            await supabase.SignOutAsync();

            Assert.Equal(1, server.LogoutCalls);
            Assert.Equal("Bearer acces-1", server.LastLogoutAuthorization);
            Assert.False(supabase.SignedIn);
            Assert.Equal("", secrets.Get(Supabase.AccessSecret));
            Assert.Equal("", secrets.Get(Supabase.RefreshSecret));
        }
        finally
        {
            OAuth.BrowserOverride = null;
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LEnvoiDuProfilPosteUneLigneMinimale()
    {
        using var server = new FakeSupabaseServer();
        string path = TempPath();
        try
        {
            var secrets = new SecretStore(path);
            var supabase = new Supabase(secrets, server.Base, "anon-test");
            OAuth.BrowserOverride = server.BrowseAsync;
            await supabase.SignInWithGoogleAsync();
            var config = new AppConfig { StudentName = " Léa ", ClassName = "3B" };
            config.Persona.Tone = "prof";
            config.Ui.Theme = "nuit";

            await supabase.SaveProfileAsync(config);

            Assert.Equal(1, server.ProfilePosts);
            JsonArray rows = (JsonArray)JsonNode.Parse(server.LastProfileBody)!;
            JsonObject row = (JsonObject)rows[0]!;
            Assert.Equal(server.UserId, row["id"]!.GetValue<string>());
            Assert.Equal("Léa", row["first_name"]!.GetValue<string>());
            Assert.Equal("3B", row["class_name"]!.GetValue<string>());
            Assert.Equal("prof", row["tone"]!.GetValue<string>());
            Assert.Equal("nuit", row["theme"]!.GetValue<string>());
        }
        finally
        {
            OAuth.BrowserOverride = null;
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LaRelectureDuProfilAppliqueLesValeursDuCompte()
    {
        using var server = new FakeSupabaseServer();
        string path = TempPath();
        try
        {
            var secrets = new SecretStore(path);
            var supabase = new Supabase(secrets, server.Base, "anon-test");
            OAuth.BrowserOverride = server.BrowseAsync;
            await supabase.SignInWithGoogleAsync();

            server.ProfileJson = "[{\"first_name\":\"Léa\",\"class_name\":\"3B\"," +
                                 "\"tone\":\"prof\",\"theme\":\"nuit\"}]";
            var config = new AppConfig();
            bool found = await supabase.LoadProfileAsync(config);

            Assert.True(found);
            Assert.Equal("Léa", config.StudentName);
            Assert.Equal("3B", config.ClassName);
            Assert.Equal("prof", config.Persona.Tone);
            Assert.Equal("nuit", config.Ui.Theme);

            // Un compte sans profil ne doit rien écraser.
            server.ProfileJson = "[]";
            Assert.False(await supabase.LoadProfileAsync(config));
            Assert.Equal("Léa", config.StudentName);
        }
        finally
        {
            OAuth.BrowserOverride = null;
            File.Delete(path);
        }
    }

    [Fact]
    public async Task UneValeurInconnueRelueRevientAuDefaut()
    {
        using var server = new FakeSupabaseServer();
        string path = TempPath();
        try
        {
            var secrets = new SecretStore(path);
            var supabase = new Supabase(secrets, server.Base, "anon-test");
            OAuth.BrowserOverride = server.BrowseAsync;
            await supabase.SignInWithGoogleAsync();

            server.ProfileJson = "[{\"first_name\":\"Léa\",\"class_name\":\"3B\"," +
                                 "\"tone\":\"pirate\",\"theme\":\"neon\"}]";
            var config = new AppConfig();
            Assert.True(await supabase.LoadProfileAsync(config));

            Assert.Equal("frere", config.Persona.Tone);
            Assert.Equal("craie", config.Ui.Theme);
        }
        finally
        {
            OAuth.BrowserOverride = null;
            File.Delete(path);
        }
    }
}
