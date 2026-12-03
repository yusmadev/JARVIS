using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// La carte de réflexion d'une réponse : son raisonnement, ses étapes et son
/// état replié vivent avec elle. Replier une carte ne touche aucune autre.
/// </summary>
public sealed class ThinkingStateTests
{
    [Fact]
    public void ChaqueReponseGardeSaCarteEtSonEtatReplie()
    {
        var first = new ThinkingState();
        first.Append("La photosynthèse de la semaine dernière.");
        first.Finish();

        var second = new ThinkingState();
        second.Append("Le théorème de Pythagore d'aujourd'hui.");

        // La carte d'hier reste repliée avec son raisonnement, même quand la
        // réponse suivante a commencé.
        Assert.False(first.Expanded);
        Assert.Equal("Réflexion", first.Title);
        Assert.Equal("La photosynthèse de la semaine dernière.", first.Reasoning);
        Assert.False(first.ReasoningShown);
        // La carte du jour est ouverte, sans toucher à celle d'hier.
        Assert.True(second.Expanded);
        Assert.True(second.ReasoningShown);
    }

    [Fact]
    public void ReplierPuisRouvrirGardeLeRaisonnementEtLesEtapes()
    {
        var state = new ThinkingState();
        state.Append("Je relis la question.");
        state.AddStep("cahier_de_textes → 2 devoirs");
        state.Finish();

        Assert.False(state.ReasoningShown);
        Assert.False(state.StepsShown);
        Assert.Equal("Déplier le raisonnement", state.HeaderName);

        state.Toggle();

        Assert.True(state.Expanded);
        Assert.True(state.ReasoningShown);
        Assert.True(state.StepsShown);
        Assert.Equal("Replier le raisonnement", state.HeaderName);
        Assert.Equal("Je relis la question.", state.Reasoning);
        Assert.Contains("cahier_de_textes", state.Steps);
    }

    [Fact]
    public void LEnTeteCompteLeTempsPendantPuisGardeLeTotalApres()
    {
        var state = new ThinkingState();
        state.Append("Je cherche.");
        state.Tick();
        state.Tick();

        Assert.Equal("Réflexion… 2 s", state.Title);

        state.Finish();

        Assert.Equal("Réflexion · 2 s", state.Title);
        Assert.Equal("\uE70D", state.Chevron);
    }

    [Fact]
    public void LesEtapesGardentLesDouzeDernieres()
    {
        var state = new ThinkingState();
        for (int i = 1; i <= 15; i++)
        {
            state.AddStep("outil" + i);
        }

        string[] lines = state.Steps.Split('\n');

        Assert.Equal(12, lines.Length);
        Assert.Equal("• outil4", lines[0]);
        Assert.Equal("• outil15", lines[^1]);
    }

    [Fact]
    public void UneCarteSansRaisonnementNeMontreRien()
    {
        var state = new ThinkingState();

        Assert.False(state.Visible);
        Assert.False(state.ReasoningShown);
        Assert.False(state.StepsShown);
    }
}
