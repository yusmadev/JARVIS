using System.Linq;
using System.Windows;
using System.Windows.Media;
using Jarvis.Core.Ent;
using Jarvis.Ui;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Deux points du brief qui doivent rester vrais : chaque état de la boule a
/// sa palette mesurée, et un cours annulé dit « Annulé » même sur une carte
/// courte.
/// </summary>
public sealed class ScreenTests
{
    [Fact]
    public void ChaqueEtatDeLaBouleAUnePalettePropre()
    {
        var palettes = Enum.GetValues<OrbState>()
            .Select(OrbView.ColorsFor)
            .ToList();

        Assert.Equal(palettes.Count, palettes.Distinct().Count());

        (Color Light, Color Mid, Color Deep) idle = OrbView.ColorsFor(OrbState.Idle);
        (Color Light, Color Mid, Color Deep) listening = OrbView.ColorsFor(OrbState.Listening);
        (Color Light, Color Mid, Color Deep) talking = OrbView.ColorsFor(OrbState.Talking);
        (Color Light, Color Mid, Color Deep) thinking = OrbView.ColorsFor(OrbState.Thinking);
        (Color Light, Color Mid, Color Deep) alert = OrbView.ColorsFor(OrbState.Alert);

        // Repos : bleu.
        Assert.True(idle.Deep.B > idle.Deep.R && idle.Deep.B > idle.Deep.G);
        // Écoute : bleu plus clair que le repos.
        Assert.True(listening.Light.B > idle.Deep.B);
        // Parole : vert.
        Assert.True(talking.Deep.G > talking.Deep.R && talking.Deep.G > talking.Deep.B);
        // Réflexion : ambre.
        Assert.True(thinking.Light.R > thinking.Light.B && thinking.Light.G > thinking.Light.B);
        // Panne : rouge.
        Assert.True(alert.Deep.R > alert.Deep.G && alert.Deep.R > alert.Deep.B);
    }

    [Fact]
    public void UnCoursAnnuleMontreAnnule()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            var page = new SchedulePage(probe.Ent, () => { });
            EntLesson lesson = new(
                "cours-1",
                "Mathématiques",
                "Fractions et partages",
                new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.FromHours(1)),
                new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(1)),
                "B 204",
                Canceled: true,
                Teachers: "",
                HasContent: false);

            page.Preview([new EntDay(new DateOnly(2026, 12, 2), [lesson])]);

            Assert.Contains("Annulé", Texts(page));
        });
    }

    [Fact]
    public void SansAnimationLaFicheSeRetourneQuandMeme()
    {
        WpfHost.Run(() =>
        {
            bool wasReduced = Motion.ForceReduce;
            try
            {
                // Animations coupées : le contenu doit changer tout de suite,
                // sinon « Afficher la réponse » ne montrerait jamais la réponse.
                Motion.ForceReduce = true;
                bool swapped = false;
                Motion.Flip(new System.Windows.Controls.Border(), () => swapped = true);
                Assert.True(swapped);
            }
            finally
            {
                Motion.ForceReduce = wasReduced;
            }
        });
    }

    /// <summary>
    /// Les cartes sont posées dans l'arbre logique : la page n'est pas dans une
    /// fenêtre, donc son gabarit visuel n'est pas encore appliqué.
    /// </summary>
    private static IEnumerable<string> Texts(DependencyObject root)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is System.Windows.Controls.TextBlock text)
            {
                yield return text.Text;
            }
            if (child is DependencyObject node)
            {
                foreach (string inner in Texts(node))
                {
                    yield return inner;
                }
            }
        }
    }
}
