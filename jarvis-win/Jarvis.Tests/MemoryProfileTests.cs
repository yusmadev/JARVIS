using System.IO;
using Jarvis.Core;
using Jarvis.Core.Ent;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le profil Obsidian : les faits de l'élève vont dans les sections de
/// <c>Mémoire/Profil.md</c>. Les tests tournent dans le coffre jetable
/// préparé par <see cref="TestData"/>, jamais dans le vrai dossier de l'élève.
/// </summary>
[Collection(DataFolderCollection.Name)]
public class MemoryProfileTests
{
    private readonly Brain _brain;

    public MemoryProfileTests()
    {
        AppConfig config = new AppConfig();
        SecretStore secrets = new SecretStore();
        _brain = new Brain(new EntService(config, secrets), new MoodleClient(config, secrets));
        string folder = Path.Combine(_brain.Root, "Mémoire");
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { "Profil.md", "Profil (Jarvis).md", "Journal.md" })
        {
            string path = Path.Combine(folder, name);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private string Profile => File.ReadAllText(Path.Combine(_brain.Root, "Mémoire", "Profil.md"));

    private static int Count(string text, string word)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(word, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += word.Length;
        }
        return count;
    }

    [Fact]
    public async Task Les_faits_de_l_eleve_vont_dans_les_sections_du_profil()
    {
        await _brain.RememberAsync("Je m'appelle Camille et je suis en 2nde. J'aime les maths.", "D'accord.");

        string profile = Profile;

        Assert.Contains("## Identité", profile);
        Assert.Contains("## Préférences", profile);
        Assert.Contains("Je m'appelle Camille", profile);
        Assert.Contains("J'aime les maths", profile);
        Assert.Contains("#identite", profile);
        Assert.Contains("source: Jarvis", profile);
        Assert.Contains("**Profil :**", File.ReadAllText(Path.Combine(_brain.Root, "Mémoire", "Journal.md")));
    }

    [Fact]
    public async Task Une_question_n_est_pas_un_fait_et_un_fait_repete_n_est_pas_ecrit_deux_fois()
    {
        await _brain.RememberAsync("Est-ce que tu peux m'aider ? Je suis en 1re.", "Oui.");
        await _brain.RememberAsync("Je suis en 1re.", "D'accord.");

        string profile = Profile;

        Assert.DoesNotContain("Est-ce que", profile);
        Assert.Equal(1, Count(profile, "Je suis en 1re"));
    }

    [Fact]
    public async Task Le_profil_ecrit_par_l_eleve_n_est_jamais_reecrit()
    {
        string folder = Path.Combine(_brain.Root, "Mémoire");
        string mine = Path.Combine(folder, "Profil.md");
        File.WriteAllText(mine, "# Mon profil\n\nCe que j'ai écrit moi-même.\n");

        await _brain.RememberAsync("Je m'appelle Camille.", "D'accord.");

        Assert.Equal("# Mon profil\n\nCe que j'ai écrit moi-même.\n", File.ReadAllText(mine));
        string ours = Path.Combine(folder, "Profil (Jarvis).md");
        Assert.True(File.Exists(ours));
        Assert.Contains("Je m'appelle Camille", File.ReadAllText(ours));
    }
}
