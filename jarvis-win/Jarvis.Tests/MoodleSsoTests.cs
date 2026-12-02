using System.IO;
using System.Text;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le retour de connexion Moodle : le site rend le jeton dans une adresse
/// « jarvismoodle://token=… », encodée en base64. Ces tests couvrent le
/// décodage, les « + » que Moodle n'encode pas, et les refus lisibles.
/// </summary>
public sealed class MoodleSsoTests
{
    [Fact]
    public void LeRetourSsoDonneLeJetonDuMilieu()
    {
        string payload = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("signature:::jeton-du-lycee:::jeton-prive"));

        Assert.Equal("jeton-du-lycee",
            MoodleClient.ParseSsoToken("jarvismoodle://token=" + payload));
    }

    [Fact]
    public void UnBase64EncodeParLeNavigateurEstDecode()
    {
        // Le navigateur encode parfois le base64 (« = » devient « %3D »).
        string payload = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("signature:::jeton-du-lycee:::jeton-prive"));

        Assert.Equal("jeton-du-lycee", MoodleClient.ParseSsoToken(
            "jarvismoodle://token=" + Uri.EscapeDataString(payload)));
    }

    [Fact]
    public void UnRetourSansJetonEstRefuse()
    {
        Assert.Throws<MoodleException>(() => MoodleClient.ParseSsoToken("jarvismoodle://token="));
        Assert.Throws<MoodleException>(() => MoodleClient.ParseSsoToken("https://exemple.fr/?code=1"));
    }

    [Fact]
    public void SeulLeSchemaDeJarvisEstUnRetour()
    {
        Assert.True(MoodleClient.IsSsoCallback("jarvismoodle://token=abc"));
        Assert.False(MoodleClient.IsSsoCallback(
            "https://moodle.exemple.fr/admin/tool/mobile/launch.php"));
        Assert.False(MoodleClient.IsSsoCallback("moodlemobile://token=abc"));
    }

    [Fact]
    public void LAdresseDeLancementPasseParLaunchPhp()
    {
        string root = Path.Combine(Path.GetTempPath(), "jarvis-moodle-" + Guid.NewGuid().ToString("N"));
        var config = new AppConfig();
        config.Moodle.Url = "https://moodle.exemple.fr/my/course/view.php?id=2";
        var moodle = new MoodleClient(config, new SecretStore(Path.Combine(root, "secrets.dat")));

        string url = moodle.SsoLaunchUrl();

        Assert.StartsWith("https://moodle.exemple.fr/admin/tool/mobile/launch.php?", url);
        Assert.Contains("service=moodle_mobile_app", url);
        Assert.Contains("urlscheme=jarvismoodle", url);
        Assert.Contains("passport=", url);
    }

    [Fact]
    public void UnCompteSsoEstDirigeVersLaConnexionDuLycee()
    {
        string text = MoodleClient.ExplainLogin(
            "La connexion a échoué, veuillez réessayer", "invalidlogin", 200);

        Assert.Contains("ÉduConnect", text);
    }

    [Fact]
    public void UnServiceMobileFermeEstDitClairement()
    {
        string text = MoodleClient.ExplainLogin("", "servicenotavailable", 200);

        Assert.Contains("application mobile", text);
    }
}
