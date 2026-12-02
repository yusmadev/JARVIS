using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le rapport de panne se colle dans un message : rien d'identifiant ne doit
/// pouvoir en sortir.
/// </summary>
public class DiagnosticsTests
{
    private const string Profile = @"C:\Users\marie";

    [Fact]
    public void Le_chemin_et_le_nom_de_session_disparaissent()
    {
        string clean = Diagnostics.Redact(
            @"Données : C:\Users\marie\AppData\Roaming\Jarvis — session marie", Profile, "marie");

        Assert.Contains("%USERPROFILE%", clean);
        Assert.DoesNotContain("marie", clean, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Un_courriel_ne_sort_pas()
    {
        string clean = Diagnostics.Redact("Dernière erreur ENT : eleve@lycee.fr refusé", Profile, "marie");

        Assert.Contains("<courriel>", clean);
        Assert.DoesNotContain("eleve@lycee.fr", clean);
    }

    [Fact]
    public void Une_cle_d_api_ne_sort_pas()
    {
        string clean = Diagnostics.Redact("clé sk-abcdefghijklmnopqrstuv", Profile, "marie");

        Assert.Contains("<clé>", clean);
        Assert.DoesNotContain("abcdefghijklmnop", clean);
    }

    [Fact]
    public void Un_jeton_bearer_ne_sort_pas()
    {
        string clean = Diagnostics.Redact("Authorization: Bearer abcdefghijklmnop", Profile, "marie");

        Assert.Contains("Bearer <clé>", clean);
        Assert.DoesNotContain("abcdefghijklmnop", clean);
    }

    [Fact]
    public void Un_texte_ordinaire_reste_lisible()
    {
        Assert.Equal("flèche cassée", Diagnostics.Redact("flèche cassée", Profile, "marie"));
    }
}
