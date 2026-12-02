using System.IO;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// La connexion Moodle de bout en bout, contre un faux Moodle local : launch.php
/// redirige vers la page de connexion, celle-ci rend le jeton au schéma de
/// Jarvis, et le web service valide ce jeton. C'est exactement la suite que la
/// fenêtre de connexion déclenche.
/// </summary>
public sealed class MoodleSsoServerTests
{
    [Fact]
    public async Task LeJetonRenduParLaunchPhpEstEnregistre()
    {
        using var server = new FakeMoodleServer();
        string path = Path.Combine(Path.GetTempPath(),
            "jarvis-moodle-" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            var config = new AppConfig();
            config.Moodle.Url = server.Base + "/my/";
            var secrets = new SecretStore(path);
            var moodle = new MoodleClient(config, secrets);
            Assert.Equal(server.Base, moodle.BaseUrl());

            // 1. La fenêtre ouvre launch.php avec le service mobile et son schéma.
            (int launchStatus, string loginPage) = await server.GetAsync(moodle.SsoLaunchUrl());
            Assert.Equal(303, launchStatus);
            Assert.Equal("moodle_mobile_app", server.LaunchQuery["service"]);
            Assert.Equal("jarvismoodle", server.LaunchQuery["urlscheme"]);
            Assert.NotEqual("", server.LaunchQuery["passport"]);

            // 2. La page de connexion rend l'adresse de retour que WebView2 capte.
            (int loginStatus, string callback) = await server.GetAsync(loginPage);
            Assert.Equal(303, loginStatus);
            Assert.True(MoodleClient.IsSsoCallback(callback));

            // 3. Jarvis garde le jeton et vérifie qu'il est accepté.
            string site = await moodle.CompleteSsoAsync(callback);

            Assert.Equal("Lycée Test", site);
            Assert.Equal(server.Token, secrets.Get(MoodleClient.TokenSecret));
            Assert.True(moodle.Configured);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task UnJetonRefuseNEstPasConserve()
    {
        using var server = new FakeMoodleServer { RejectToken = true };
        string path = Path.Combine(Path.GetTempPath(),
            "jarvis-moodle-" + Guid.NewGuid().ToString("N") + ".dat");
        try
        {
            var config = new AppConfig();
            config.Moodle.Url = server.Base;
            var secrets = new SecretStore(path);
            var moodle = new MoodleClient(config, secrets);

            await Assert.ThrowsAsync<MoodleException>(() => moodle.CompleteSsoAsync(server.Callback));

            Assert.Equal("", secrets.Get(MoodleClient.TokenSecret));
            Assert.False(moodle.Configured);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
