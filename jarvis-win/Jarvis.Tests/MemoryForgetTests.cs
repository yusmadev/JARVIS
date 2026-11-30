using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// « Oublie ça » : la purge du journal ne doit emporter que ce qui est visé.
/// </summary>
public class MemoryForgetTests
{
    private const string Journal =
        "## lundi 23 novembre 2026 — 18:12\n\n" +
        "**Moi :** explique-moi le contrôle de maths\n\n" +
        "**Jarvis :** révise les dérivées.\n\n" +
        "## mardi 24 novembre 2026 — 19:40\n\n" +
        "**Moi :** la poésie de Verlaine\n\n" +
        "**Jarvis :** travaille les rimes.\n\n";

    [Fact]
    public void Oublier_une_precision_retire_les_echanges_concernes()
    {
        string kept = Brain.FilterJournal(Journal, "oublie le contrôle de maths");

        Assert.DoesNotContain("contrôle de maths", kept);
        Assert.Contains("poésie de Verlaine", kept);
    }

    [Fact]
    public void Oublier_sans_precision_retire_le_dernier_echange()
    {
        string kept = Brain.FilterJournal(Journal, "oublie ça");

        Assert.Contains("contrôle de maths", kept);
        Assert.DoesNotContain("poésie de Verlaine", kept);
    }

    [Fact]
    public void Oublier_tout_vide_le_journal()
    {
        Assert.Equal("", Brain.FilterJournal(Journal, null));
    }

    [Fact]
    public void Une_purge_ciblee_ne_touche_pas_un_journal_sans_rapport()
    {
        string kept = Brain.FilterJournal(Journal, "oublie la physique");

        Assert.Equal(Journal, kept);
    }
}
