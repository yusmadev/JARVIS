using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

public class LiveStateTests
{
    [Fact]
    public void L_heure_et_le_fuseau_sont_dans_la_phrase()
    {
        string line = LiveState.NowLine(new DateTime(2026, 11, 30, 19, 42, 0), TimeZoneInfo.Utc);

        Assert.Contains("19:42", line);
        Assert.Contains("UTC+00:00", line);
        Assert.Contains("soirée", line);
    }

    [Fact]
    public void Un_fuseau_negatif_s_affiche_en_negatif()
    {
        TimeZoneInfo west = TimeZoneInfo.CreateCustomTimeZone("ouest", TimeSpan.FromHours(-5), "ouest", "ouest");
        string line = LiveState.NowLine(new DateTime(2026, 11, 30, 9, 5, 0), west);

        Assert.Contains("09:05", line);
        Assert.Contains("UTC−05:00", line);
        Assert.Contains("matin", line);
    }
}
