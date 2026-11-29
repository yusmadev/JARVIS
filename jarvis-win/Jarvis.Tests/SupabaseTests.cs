using System.Text.Json.Nodes;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

public sealed class SupabaseTests
{
    [Fact]
    public void LaLigneDeProfilNeGardeQueCeQuiSeRetrouveAilleurs()
    {
        var config = new AppConfig { StudentName = "  Léa ", ClassName = " 3B " };
        config.Persona.Tone = "prof";
        config.Ui.Theme = "nuit";

        JsonObject row = Supabase.ProfileRow(config);

        Assert.Equal("Léa", row["first_name"]!.GetValue<string>());
        Assert.Equal("3B", row["class_name"]!.GetValue<string>());
        Assert.Equal("prof", row["tone"]!.GetValue<string>());
        Assert.Equal("nuit", row["theme"]!.GetValue<string>());
        // id et updated_at mis à part : aucune donnée scolaire ni clé ne part.
        Assert.Equal(5, row.Count);
        Assert.DoesNotContain("secrets", row.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }
}
