using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le texte du modèle est affiché en Markdown mais lu à voix haute : la version
/// parlée ne doit contenir aucun symbole, et les unités doivent se dire.
/// </summary>
public class TextCleanTests
{
    [Theory]
    [InlineData("3 m³", "m au cube")]
    [InlineData("30 °C", "30 degrés Celsius")]
    [InlineData("n° 12", "numéro 12")]
    [InlineData("2 × 3", "2 fois 3")]
    [InlineData("A → B", "A vers B")]
    public void ToSpeech_dit_les_unites_et_les_symboles(string input, string expected)
    {
        Assert.Contains(expected, TextClean.ToSpeech(input));
    }

    [Fact]
    public void ToSpeech_retire_la_syntaxe_markdown()
    {
        string spoken = TextClean.ToSpeech("**Attention** : ceci est *important*.");

        Assert.DoesNotContain("*", spoken);
        Assert.Contains("Attention", spoken);
        Assert.Contains("important", spoken);
    }

    [Fact]
    public void ToSpeech_remplace_une_adresse_par_sa_description()
    {
        string spoken = TextClean.ToSpeech("Voir https://exemple.fr/page pour la suite.");

        Assert.DoesNotContain("http", spoken);
        Assert.Contains("le lien affiché à l'écran", spoken);
    }

    [Fact]
    public void ToSpeech_ne_lit_pas_les_numeros_de_liste()
    {
        string spoken = TextClean.ToSpeech("1. Tracer la droite\n2. Placer le point");

        Assert.DoesNotContain("un.", spoken);
        Assert.Contains("Tracer la droite", spoken);
        Assert.Contains("Placer le point", spoken);
    }

    [Fact]
    public void Plain_retire_les_titres_et_les_puces()
    {
        Assert.Equal("Titre", TextClean.Plain("# Titre"));
        Assert.Equal("a\nb", TextClean.Plain("- a\n- b"));
    }

    [Fact]
    public void Plain_garde_le_texte_des_liens()
    {
        Assert.Equal("voir la page", TextClean.Plain("voir [la page](https://exemple.fr)"));
    }

    [Fact]
    public void Normalize_remplace_les_espaces_insecables()
    {
        string cleaned = TextClean.Normalize("1\u00a0heure\u202fet\u200bplus");

        // Comparaison ordinale : une comparaison culturelle ignore les
        // caractères de largeur nulle et trouverait toujours « vrai ».
        Assert.False(cleaned.Contains('\u00a0', StringComparison.Ordinal));
        Assert.False(cleaned.Contains('\u200b', StringComparison.Ordinal));
        Assert.False(cleaned.Contains('\u202f', StringComparison.Ordinal));
    }

    [Fact]
    public void Les_fonctions_supportent_un_texte_vide()
    {
        Assert.Equal("", TextClean.Plain(""));
        Assert.Equal("", TextClean.ToSpeech(""));
    }
}
