using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le routage par mots-clés : il ne doit déclencher un outil que sur une
/// demande réelle, jamais sur un mot de cours qui ressemble à une commande.
/// </summary>
public class ChatServiceRoutingTests
{
    [Theory]
    [InlineData("Explique-moi pourquoi le ciel est bleu")]
    [InlineData("Comment fonctionne une fraction ?")]
    [InlineData("Quel est le volume d'une sphère ?")]
    [InlineData("Cherche la définition de la photosynthèse")]
    public void Une_question_de_cours_ne_declenche_pas_les_outils_windows(string text)
    {
        Assert.False(ChatService.WantsComputer(text));
    }

    [Theory]
    [InlineData("Ouvre le dossier de mes cours")]
    [InlineData("Prends une capture d'écran")]
    [InlineData("Lance le Bloc-notes")]
    [InlineData("Éteins l'ordinateur")]
    [InlineData("Ferme la fenêtre")]
    [InlineData("Désinstalle cette application")]
    [InlineData("Exécute la commande")]
    public void Une_action_demandee_reste_reconnue(string text)
    {
        Assert.True(ChatService.WantsComputer(text));
    }

    [Theory]
    [InlineData("Explique-moi pourquoi le ciel est bleu")]
    [InlineData("Comment fonctionne une fraction ?")]
    public void Une_explication_simple_ne_force_pas_le_tableau(string text)
    {
        Assert.False(ChatService.WantsBoard(text));
    }

    [Theory]
    [InlineData("Dessine un triangle rectangle")]
    [InlineData("Fais-moi une frise chronologique")]
    public void Une_demande_visuelle_ouvre_le_tableau(string text)
    {
        Assert.True(ChatService.WantsBoard(text));
    }

    [Fact]
    public void Le_mot_note_ne_declenche_pas_la_memoire_dans_notebook()
    {
        Assert.False(ChatService.WantsNotes("Mon notebook de cours"));
        Assert.True(ChatService.WantsNotes("Rappelle-moi mes notes de maths"));
    }

    [Theory]
    [InlineData("ma mémoire de maths")]
    [InlineData("MÉMOIRE")]
    [InlineData("mes souvenirs de cours")]
    public void La_memoire_est_reconnue_avec_ou_sans_accent(string text)
    {
        Assert.True(ChatService.WantsNotes(text));
    }

    [Theory]
    [InlineData("l'actualité du jour")]
    [InlineData("ACTUALITÉ")]
    [InlineData("les dernières nouvelles")]
    public void Le_web_est_reconnu_avec_ou_sans_accent(string text)
    {
        Assert.True(ChatService.WantsWeb(text));
    }

    [Theory]
    [InlineData("mes devoirs")]
    [InlineData("mes notes")]
    [InlineData("emploi du temps")]
    [InlineData("mon contrôle")]
    [InlineData("moodle")]
    [InlineData("sur internet")]
    [InlineData("devoir de maths")]
    public void Une_question_courte_de_donnees_declenche_le_tour_d_outil(string text)
    {
        // Le « ? » et « plus de 30 caractères » ne sont plus des
        // déclencheurs : une question courte doit quand même lire les vraies
        // données au lieu de laisser le modèle les inventer.
        Assert.True(ChatService.NeedsTools(text));
    }

    [Theory]
    [InlineData("Bonjour")]
    [InlineData("ça va ?")]
    [InlineData("Explique-moi Pythagore")]
    [InlineData("Quelle est la capitale de la France ?")]
    public void Une_question_de_cours_ne_declenche_pas_le_tour_d_outil(string text)
    {
        // Sans cela, chaque question ordinaire repaierait un appel de modèle
        // supplémentaire, et la réponse prendrait une minute de plus.
        Assert.False(ChatService.NeedsTools(text));
    }

    [Theory]
    [InlineData("Oublie ça")]
    [InlineData("Efface la mémoire")]
    [InlineData("Oublie le contrôle de maths")]
    public void Une_demande_d_oubli_est_reconnue(string text)
    {
        Assert.True(ChatService.WantsForget(text));
    }

    [Fact]
    public void Un_rappel_de_ne_pas_oublier_n_efface_rien()
    {
        Assert.False(ChatService.WantsForget("N'oublie pas de réviser Thalès"));
    }

    [Fact]
    public void Une_commande_supprimer_ne_vide_pas_la_memoire()
    {
        Assert.False(ChatService.WantsForget("Supprime tout le texte sélectionné"));
    }
}
