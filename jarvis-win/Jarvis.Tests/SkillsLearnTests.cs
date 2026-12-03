using System.IO;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Les compétences apprises : une tâche qui a demandé au moins deux outils
/// laisse une méthode dans le dossier des compétences. Les tests nettoient
/// derrière eux : aucun fichier ne doit rester dans le dossier de l'élève.
/// </summary>
[Collection(DataFolderCollection.Name)]
public class SkillsLearnTests : IDisposable
{
    private readonly Skills _skills = new();
    private readonly List<string> _created = [];

    public void Dispose()
    {
        foreach (string name in _created)
        {
            string path = Path.Combine(Skills.Folder, name + ".md");
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Une_tache_a_deux_outils_devient_une_competence()
    {
        string? name = _skills.Learn(
            "Quel est mon emploi du temps et mes devoirs de la semaine ?",
            [
                "emploi_du_temps → lundi 8h maths, mardi 10h français",
                "devoirs → DM de maths pour jeudi",
            ]);

        Assert.NotNull(name);
        _created.Add(name!);
        string path = Path.Combine(Skills.Folder, name + ".md");
        Assert.True(File.Exists(path));
        string text = File.ReadAllText(path);
        Assert.Contains("source: apprise", text);
        Assert.Contains("## Étapes", text);
        Assert.Contains("emploi_du_temps", text);
        Assert.Contains(_skills.All, skill => skill.Name == name);
    }

    [Fact]
    public void Une_lecon_trop_mince_n_est_pas_enregistree()
    {
        Assert.Null(_skills.Learn("Comment réviser le contrôle de maths de jeudi ?", ["un seul outil"]));
        Assert.Null(_skills.Learn("notes ?", ["a → b", "c → d"]));
    }

    [Fact]
    public void Une_methode_deja_connue_n_est_pas_dupliquee()
    {
        string question = "Quel est mon emploi du temps de la semaine ?";
        string[] steps = ["emploi_du_temps → lundi 8h maths", "devoirs → DM de maths pour jeudi"];

        string? first = _skills.Learn(question, steps);
        Assert.NotNull(first);
        _created.Add(first!);

        Assert.Null(_skills.Learn(question, steps));
    }
}
