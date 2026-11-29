using System.IO;
using System.Windows;
using System.Windows.Controls;
using Jarvis.Core;
using Jarvis.Ui;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le quiz oral : sélection des fiches, correction locale, reprogrammation,
/// et l'écran qui l'exécute — sans micro, sans voix et sans service externe.
/// </summary>
public sealed class OralQuizTests : IDisposable
{
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(), "jarvis-quiz-" + Guid.NewGuid().ToString("N"));

    public OralQuizTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Une_reponse_juste_est_acceptee_meme_reformulee()
    {
        var store = new RevisionStore(_folder);
        RevisionCard card = store.Add(
            "Que produit la photosynthèse ?",
            "La photosynthèse produit du dioxygène grâce aux chloroplastes.");

        var quiz = new OralQuiz(store);
        QuizFeedback feedback = quiz.Answer(
            "grâce aux chloroplastes, la photosynthèse produit du dioxygène");

        Assert.Equal(QuizVerdict.Correct, feedback.Verdict);
        Assert.True(feedback.Known);
        Assert.Equal("C'est ça.", feedback.Message);
        // Premier « compris » : la fiche revient demain, elle n'est plus due.
        Assert.Equal(DateTime.Today.AddDays(1), card.Due);
        Assert.Empty(store.Due());
    }

    [Fact]
    public void Une_reponse_incomplete_est_presque_juste_et_revient_demain()
    {
        var store = new RevisionStore(_folder);
        RevisionCard card = store.Add(
            "Que produit la photosynthèse ?",
            "La photosynthèse produit du dioxygène grâce aux chloroplastes.");

        var quiz = new OralQuiz(store);
        QuizFeedback feedback = quiz.Answer("la photosynthèse produit du dioxygène");

        Assert.Equal(QuizVerdict.Partial, feedback.Verdict);
        Assert.False(feedback.Known);
        Assert.Contains("Presque", feedback.Message);
        Assert.Contains("chloroplastes", feedback.Message);
        Assert.Equal(DateTime.Today.AddDays(1), card.Due);
    }

    [Fact]
    public void Une_reponse_fausse_donne_la_bonne_reponse()
    {
        var store = new RevisionStore(_folder);
        store.Add("En quelle année a eu lieu la Révolution française ?", "1789");

        var quiz = new OralQuiz(store);
        QuizFeedback feedback = quiz.Answer("1799");

        Assert.Equal(QuizVerdict.Wrong, feedback.Verdict);
        Assert.Contains("1789", feedback.Message);
    }

    [Fact]
    public void Un_nombre_doit_etre_exact()
    {
        Assert.Equal(QuizVerdict.Correct, OralQuiz.Judge("1789", "en 1789"));
        Assert.Equal(QuizVerdict.Wrong, OralQuiz.Judge("1789", "1799"));
    }

    [Fact]
    public void Je_ne_sais_pas_compte_comme_une_erreur()
    {
        var store = new RevisionStore(_folder);
        store.Add("Quelle est la capitale de l'Australie ?", "Canberra");

        var quiz = new OralQuiz(store);
        QuizFeedback feedback = quiz.Skip();

        Assert.Equal(QuizVerdict.Skipped, feedback.Verdict);
        Assert.Contains("Pas de réponse", feedback.Message);
        Assert.Equal(1, quiz.Wrong);
    }

    [Fact]
    public void La_correction_ignore_casse_et_accents()
    {
        Assert.Equal(QuizVerdict.Correct, OralQuiz.Judge("Théorème de Pythagore", "THEOREME DE PYTHAGORE"));
        Assert.Equal(QuizVerdict.Correct, OralQuiz.Judge("Le dioxygène", "dioxygene"));
    }

    [Fact]
    public void Les_petits_mots_ne_comptent_pas_dans_la_correction()
    {
        List<string> terms = OralQuiz.Terms("La photosynthèse est un mécanisme de la cellule");

        Assert.Contains("photosynthese", terms);
        Assert.Contains("mecanisme", terms);
        Assert.Contains("cellule", terms);
        Assert.DoesNotContain("est", terms);
        Assert.DoesNotContain("de", terms);
    }

    [Fact]
    public void La_session_compte_les_resultats_et_donne_un_bilan()
    {
        var store = new RevisionStore(_folder);
        store.Add("Capitale de l'Italie ?", "Rome");
        store.Add("Capitale de l'Espagne ?", "Madrid");
        store.Add("Capitale du Portugal ?", "Lisbonne");

        var quiz = new OralQuiz(store);
        quiz.Answer("Rome");
        quiz.Answer("je ne sais pas");
        quiz.Answer("Lisbonne");

        Assert.True(quiz.Finished);
        Assert.Equal(2, quiz.Correct);
        Assert.Equal(1, quiz.Wrong);
        string summary = quiz.Summary();
        Assert.Contains("2 bonnes réponses", summary);
        Assert.Contains("1 à revoir", summary);
        Assert.Contains("sur 3 fiches", summary);
    }

    [Fact]
    public void Le_quiz_peut_se_limiter_a_une_matiere()
    {
        var store = new RevisionStore(_folder);
        store.Add("Les chloroplastes ?", "Ils captent la lumière.", "SVT");
        store.Add("1789 ?", "La Révolution.", "Histoire");

        var quiz = new OralQuiz(store, "svt");

        Assert.Single(quiz.Cards);
        Assert.Equal("Les chloroplastes ?", quiz.Current!.Question);
    }

    [Fact]
    public void Sans_fiche_due_le_quiz_est_vide_et_le_dit()
    {
        var quiz = new OralQuiz(new RevisionStore(_folder));

        Assert.False(quiz.HasCards);
        Assert.True(quiz.Finished);
        Assert.Null(quiz.Current);
        Assert.Contains("Aucune fiche", quiz.Summary());
        Assert.Throws<InvalidOperationException>(() => quiz.Answer("quelque chose"));
    }

    [Fact]
    public void Lecran_joue_une_question_au_clavier_sans_micro()
    {
        var store = new RevisionStore(_folder);
        store.Add("Capitale de la France ?", "Paris");

        WpfHost.Run(() =>
        {
            var page = new RevisionPage(store, voice: null, listen: null);

            Click(page, "QuizButton");
            Assert.Equal("Capitale de la France ?", Text(page, "QuizQuestion"));
            Assert.Equal(Visibility.Visible, Find<Border>(page, "QuizPanel").Visibility);

            Find<TextBox>(page, "QuizAnswer").Text = "Paris";
            Click(page, "QuizSubmit");

            Assert.Contains("C'est ça", Text(page, "QuizFeedback"));
            Assert.Equal(Visibility.Visible, Find<Button>(page, "QuizNext").Visibility);
            Assert.Equal(Visibility.Collapsed, Find<Button>(page, "QuizVoice").Visibility);

            Click(page, "QuizNext");
            Assert.Equal("Quiz terminé", Text(page, "QuizQuestion"));
            Assert.Contains("1 bonne réponse", Text(page, "QuizFeedback"));
        });
    }

    private static void Click(RevisionPage page, string name) =>
        Find<Button>(page, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static string Text(RevisionPage page, string name) =>
        Find<TextBlock>(page, name).Text;

    private static T Find<T>(RevisionPage page, string name) where T : FrameworkElement =>
        page.FindName(name) as T
        ?? throw new InvalidOperationException($"Contrôle « {name} » introuvable dans la révision.");
}
