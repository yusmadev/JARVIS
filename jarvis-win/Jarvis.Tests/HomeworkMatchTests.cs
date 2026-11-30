using Jarvis.Core;
using Jarvis.Core.Ent;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// « j'ai fait le DM de maths » doit retrouver le bon devoir : le rapprochement
/// compare des racines de mots et reconnaît les sigles des matières.
/// </summary>
public class HomeworkMatchTests
{
    private static EntHomework Item(string id, string subject, string title) =>
        new(id, subject, title, DateTimeOffset.Now.AddDays(2), false, "");

    private static readonly EntHomework[] Items =
    [
        Item("1", "Mathématiques", "Exercices 12 à 15"),
        Item("2", "Histoire-Géographie", "Fiche de révision sur la Révolution"),
        Item("3", "Sciences Vie & Terre", "Contrôle chapitre 3"),
        Item("4", "Physique-Chimie", "Compte rendu de TP"),
    ];

    [Fact]
    public void Un_identifiant_retrouve_le_devoir()
    {
        Assert.Equal("3", ToolBox.MatchHomework(Items, "3")?.Id);
    }

    [Fact]
    public void Un_titre_exact_retrouve_le_devoir()
    {
        Assert.Equal("2", ToolBox.MatchHomework(Items, "fiche de révision sur la Révolution")?.Id);
    }

    [Fact]
    public void Le_nom_de_la_matiere_suffit()
    {
        Assert.Equal("1", ToolBox.MatchHomework(Items, "maths")?.Id);
        Assert.Equal("2", ToolBox.MatchHomework(Items, "histoire geo")?.Id);
    }

    [Fact]
    public void Les_sigles_designent_la_matiere()
    {
        Assert.Equal("3", ToolBox.MatchHomework(Items, "svt")?.Id);
        Assert.Equal("4", ToolBox.MatchHomework(Items, "pc")?.Id);
    }

    [Fact]
    public void Une_question_sans_rapport_ne_retourne_rien()
    {
        Assert.Null(ToolBox.MatchHomework(Items, "préparer mon sac de sport"));
        Assert.Null(ToolBox.MatchHomework([], "maths"));
        Assert.Null(ToolBox.MatchHomework(Items, "   "));
    }

    // ---- « J'ai fait mes devoirs » ou « je n'ai pas fait » ---------------------

    [Theory]
    [InlineData("j'ai fait le DM de maths")]
    [InlineData("Le DM de maths est terminé")]
    [InlineData("J'ai fini mes exercices d'histoire")]
    public void Une_annonce_de_travail_fait_est_reconnue(string phrase) =>
        Assert.True(ChatService.WantsHomeworkDone(phrase));

    [Theory]
    [InlineData("je n'ai pas fait le DM de maths")]
    [InlineData("je n'ai pas encore fini mes exercices")]
    [InlineData("je n'ai jamais rendu ce devoir")]
    [InlineData("c'est parfait, ce devoir est intéressant")]
    [InlineData("explique-moi ce devoir")]
    public void Une_negation_ou_un_mot_proche_ne_coche_rien(string phrase) =>
        Assert.False(ChatService.WantsHomeworkDone(phrase));

    [Fact]
    public void Une_matiere_nommee_en_entier_l_emporte_sur_un_titre_proche()
    {
        // « histoire geo » désigne la matière : le devoir d'histoire passe devant
        // un titre de français qui parle de géographie.
        EntHomework french = Item("7", "Français", "Décrire un paysage géographique");

        Assert.Equal("2", ToolBox.MatchHomework([french, .. Items], "histoire geo")?.Id);
    }
}
