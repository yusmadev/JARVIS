using System.IO;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Les fiches reviennent à J+1, J+3, J+7, J+14 puis J+30. Le magasin écrit dans
/// le dossier de données : on le déplace dans un dossier temporaire le temps
/// des tests, pour ne jamais toucher aux vraies fiches de l'élève.
/// </summary>
[Collection(DataFolderCollection.Name)]
public class RevisionStoreTests : IDisposable
{
    private readonly string _folder;
    private readonly string? _previous;

    public RevisionStoreTests()
    {
        _folder = Path.Combine(Path.GetTempPath(), "jarvis-tests-" + Guid.NewGuid().ToString("N"));
        _previous = Environment.GetEnvironmentVariable("JARVIS_DATA_DIR");
        Environment.SetEnvironmentVariable("JARVIS_DATA_DIR", _folder);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("JARVIS_DATA_DIR", _previous);
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Une_fiche_neuve_est_a_revoir_le_jour_meme()
    {
        var store = new RevisionStore();
        RevisionCard card = store.Add("Qu'est-ce qu'une fraction ?", "Un partage en parts égales", "Maths");

        Assert.Equal(DateTime.Today, card.Due.Date);
        Assert.Single(store.Due());
        Assert.Equal("J+1", store.NextDelay(card));
    }

    [Fact]
    public void Un_compris_suit_l_echelle_des_delais()
    {
        var store = new RevisionStore();
        RevisionCard card = store.Add("Question", "Réponse");

        store.Grade(card, known: true);
        Assert.Equal(DateTime.Today.AddDays(1), card.Due.Date);
        Assert.Equal("J+3", store.NextDelay(card));

        store.Grade(card, known: true);
        Assert.Equal(DateTime.Today.AddDays(3), card.Due.Date);
        Assert.Equal("J+7", store.NextDelay(card));

        store.Grade(card, known: true);
        Assert.Equal(DateTime.Today.AddDays(7), card.Due.Date);
        Assert.Empty(store.Due());
    }

    [Fact]
    public void Un_a_revoir_ramene_a_demain()
    {
        var store = new RevisionStore();
        RevisionCard card = store.Add("Question", "Réponse");
        store.Grade(card, known: true);
        store.Grade(card, known: true);

        store.Grade(card, known: false);

        Assert.Equal(DateTime.Today.AddDays(1), card.Due.Date);
        Assert.Equal(0, card.Step);
        Assert.Equal(1, card.Lapses);
    }

    [Fact]
    public void L_echelle_s_arrete_au_dernier_palier()
    {
        var store = new RevisionStore();
        RevisionCard card = store.Add("Question", "Réponse");

        for (int turn = 0; turn < 10; turn++)
        {
            store.Grade(card, known: true);
        }

        Assert.Equal(DateTime.Today.AddDays(60), card.Due.Date);
        Assert.Equal("J+60", store.NextDelay(card));
    }

    [Fact]
    public void Les_fiches_survivent_a_un_redemarrage()
    {
        var first = new RevisionStore();
        first.Add("Question gardée", "Réponse");

        var second = new RevisionStore();

        Assert.Contains(second.Cards, card => card.Question == "Question gardée");
    }

    [Fact]
    public void Une_fiche_supprimee_ne_revient_pas()
    {
        var store = new RevisionStore();
        RevisionCard card = store.Add("Question", "Réponse");

        store.Remove(card);

        Assert.Empty(store.Cards);
        Assert.Empty(new RevisionStore().Cards);
    }
}
