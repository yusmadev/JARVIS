using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Jarvis.Ui;

/// <summary>
/// Mesure ce que coûte un bloc Markdown pendant qu'une réponse grandit — arbre
/// construit puis mis en page, comme dans le fil — pour décider si le rendu doit
/// être espacé au lieu de suivre chaque morceau.
/// </summary>
public static class MarkdownBench
{
    private const string Answer = """
        ## Les fractions

        Une fraction, c'est **un partage en parts égales** : le nombre du bas dit
        en combien de parts on coupe, celui du haut combien on en prend.

        ### Un exemple

        Dans 3/4, on coupe une pizza en **4 parts** et on en mange **3**.

        - le bas (4) : le nombre total de parts ;
        - le haut (3) : les parts prises.

        | Fraction | Décimal |
        | --- | --- |
        | 1/2 | 0,5 |
        | 3/4 | 0,75 |
        | 5/8 | 0,625 |

        > Astuce : 2/4 et 1/2 donnent la même quantité.

        Pour t'entraîner, prends une feuille, trace un rectangle, coupe-le en huit,
        colorie trois cases et compte : trois huitièmes, c'est 0,375.
        """;

    public static string Run()
    {
        var report = new StringBuilder();
        string longAnswer = Answer + "\n\n" + Answer;
        double worstShare = 0;

        foreach (string sample in new[] { Answer, longAnswer })
        {
            worstShare = Math.Max(worstShare, Measure(sample, report));
        }

        report.AppendLine(worstShare >= 10
            ? "Verdict : espacer les rendus (un toutes les ~100 ms) se justifie."
            : "Verdict : le rendu à chaque morceau reste bon marché, pas besoin de l'espacer.");
        return report.ToString();
    }

    /// <summary>Un rendu comme dans le fil : un bloc neuf, puis mesure et mise en page.</summary>
    private static double Draw(string text)
    {
        var host = new Border
        {
            Width = 900,
            Child = new MarkdownBlock { Markdown = text },
        };
        var size = new Size(900, double.PositiveInfinity);
        host.Measure(size);
        host.Arrange(new Rect(host.DesiredSize));
        return host.DesiredSize.Height;
    }

    /// <summary>Mesure une réponse ; renvoie la part de l'interface mangée au débit le plus vif.</summary>
    private static double Measure(string answer, StringBuilder report)
    {
        int length = answer.Length;
        int step = Math.Max(1, length / 60);
        int renders = 0;

        // Échauffement : le premier rendu paie la compilation JIT et les polices.
        for (int i = 0; i < 3; i++)
        {
            Draw(answer);
        }

        var total = Stopwatch.StartNew();
        double worst = 0;
        for (int cut = step; cut < length; cut += step)
        {
            string partial = answer[..cut];
            var one = Stopwatch.StartNew();
            Draw(partial);
            one.Stop();
            worst = Math.Max(worst, one.Elapsed.TotalMilliseconds);
            renders++;
        }
        total.Stop();

        double sum = total.Elapsed.TotalMilliseconds;
        double average = renders == 0 ? 0 : sum / renders;

        const int full = 10;
        var whole = Stopwatch.StartNew();
        for (int i = 0; i < full; i++)
        {
            Draw(answer);
        }
        whole.Stop();
        double perWhole = whole.Elapsed.TotalMilliseconds / full;

        // Un flux de modèle arrive entre 30 et 60 morceaux par seconde.
        double slowShare = average * 30 / 10;  // % du temps du fil d'interface
        double fastShare = average * 60 / 10;

        report.AppendLine($"Réponse de {length} caractères, {renders} rendus (un par morceau) :");
        report.AppendLine($"  pendant le flux {sum:F1} ms au total, moyenne {average:F2} ms, pire {worst:F2} ms ;");
        report.AppendLine($"  réponse complète : {perWhole:F2} ms par rendu et mise en page ;");
        report.AppendLine($"  à 30 puis 60 morceaux/s : {slowShare:F1} % puis {fastShare:F1} % de l'interface ;");
        // Le bloc limite maintenant à un rendu toutes les 100 ms, soit 10 par seconde.
        report.AppendLine($"  avec un rendu toutes les 100 ms : {average * 10 / 10:F1} % de l'interface.");
        return fastShare;
    }
}
