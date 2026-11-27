using System.Globalization;
using System.Text;

namespace Jarvis.Core;

/// <summary>
/// Vérifie l'évaluateur sur les expressions où la priorité se joue mal :
/// signe contre puissance, puissances enchaînées, multiplications implicites.
/// </summary>
public static class MathCheck
{
    private static readonly (string Expression, double X, double Expected)[] Cases =
    [
        ("-x^2", 3, -9),          // -(x²), pas (-x)²
        ("(-x)^2", 3, 9),         // parenthèses : le signe est dans la base
        ("-2^2", 0, -4),
        ("2^-2", 0, 0.25),        // exposant négatif
        ("2^3^2", 0, 512),        // enchaînement à droite : 2^(3²)
        ("3 - 2 * 4", 0, -5),     // multiplication avant soustraction
        ("2x^2", 3, 18),          // 2·(x²)
        ("x^2/4 - 1", 2, 0),
        ("1/2x", 2, 1),           // (1/2)·x, évalué de gauche à droite
        ("1 - -x", 4, 5),
        ("-(x + 1)^2", 2, -9),
        ("sin(0)^2 + cos(0)^2", 0, 1),
        ("sqrt(9)^2", 0, 9),
        ("2^(1/2)", 0, Math.Sqrt(2)),
    ];

    public static string Run()
    {
        var report = new StringBuilder();
        int passed = 0;
        foreach ((string expression, double x, double expected) in Cases)
        {
            try
            {
                double actual = MathEval.Compile(expression)(x);
                bool ok = Math.Abs(actual - expected) < 1e-9;
                passed += ok ? 1 : 0;
                report.AppendLine((ok ? "OK   " : "FAUX ") +
                                  $"{expression} (x = {Format(x)}) = {Format(actual)}, " +
                                  $"attendu {Format(expected)}");
            }
            catch (Exception error)
            {
                report.AppendLine("ERREUR " + expression + " : " + error.Message);
            }
        }

        // Ce qui doit être refusé l'est vraiment, sans planter l'application.
        string[] wrongs = ["x^", "2**3", "foo(2)", "(x+1", "x $"];
        foreach (string wrong in wrongs)
        {
            try
            {
                MathEval.Compile(wrong);
                report.AppendLine("FAUX  « " + wrong + " » aurait dû être refusée.");
            }
            catch (FormatException error)
            {
                report.AppendLine("OK    « " + wrong + " » refusée : " + error.Message);
                passed++;
            }
        }

        report.AppendLine($"{passed}/{Cases.Length + 5} cas corrects.");
        return report.ToString();
    }

    private static string Format(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);
}
