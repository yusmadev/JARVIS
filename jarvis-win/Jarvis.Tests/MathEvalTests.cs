using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le petit calculateur qui évalue une expression f(x) pour tracer une courbe
/// et vérifier un résultat. Les cas viennent de <c>MathCheck</c>, qui les
/// vérifiait à la main dans l'application.
/// </summary>
public class MathEvalTests
{
    [Theory]
    [InlineData("2^3^2", 0, 512)]
    [InlineData("3 - 2 * 4", 0, -5)]
    [InlineData("x^2", 3, 9)]
    [InlineData("-x^2", 3, -9)]
    [InlineData("(-x)^2", 3, 9)]
    [InlineData("2^-2", 0, 0.25)]
    [InlineData("2x^2", 3, 18)]
    [InlineData("x^2/4 - 1", 2, 0)]
    [InlineData("1/2x", 2, 1)]
    [InlineData("1 - -x", 4, 5)]
    [InlineData("-(x + 1)^2", 2, -9)]
    [InlineData("sin(0)^2 + cos(0)^2", 0, 1)]
    [InlineData("abs(-3) + sqrt(16)", 0, 7)]
    [InlineData("ln(e)", 0, 1)]
    public void Compile_evalue_les_expressions(string expression, double x, double expected)
    {
        Assert.Equal(expected, MathEval.Compile(expression)(x), 9);
    }

    [Fact]
    public void Compile_refuse_une_expression_vide()
    {
        Assert.ThrowsAny<Exception>(() => MathEval.Compile(""));
    }

    [Fact]
    public void Run_verifie_toute_la_serie_sans_erreur()
    {
        string report = MathCheck.Run();
        Assert.DoesNotContain("ÉCHEC", report);
        Assert.DoesNotContain("ERREUR", report);
    }
}
