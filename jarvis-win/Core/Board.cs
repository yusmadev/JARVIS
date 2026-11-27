namespace Jarvis.Core;

/// <summary>Une ligne écrite sur le tableau (ancien format, encore accepté).</summary>
public sealed record BoardLine(string Text);

/// <summary>Une courbe à tracer, sur un intervalle de x (ancien format).</summary>
public sealed record BoardCurve(string Expression, double From, double To);

/// <summary>
/// Un point du tableau, dans la zone de dessin 1000 × 600 : x vers la droite,
/// y vers le bas. Le rendu met cette zone à l'échelle de la fenêtre.
/// </summary>
public readonly record struct BoardPoint(double X, double Y);

/// <summary>
/// Un élément dessiné : un point, un trait, une flèche, un cercle, un polygone,
/// du texte ou une courbe. Rien n'est « du texte dans une carte » : ce sont les
/// pièces mêmes de la figure que Jarvis construit.
/// </summary>
public sealed record BoardElement
{
    public string Id { get; init; } = "";

    /// <summary>point, segment, droite, fleche, cercle, rectangle, carre, polygone, angle, texte, note, image, courbe, aire.</summary>
    public string Kind { get; init; } = "texte";

    public double X1 { get; init; }
    public double Y1 { get; init; }
    public double X2 { get; init; }
    public double Y2 { get; init; }
    public double X3 { get; init; }
    public double Y3 { get; init; }
    public double Radius { get; init; } = 60;

    /// <summary>Sommets d'un polygone ou d'un chemin libre.</summary>
    public IReadOnlyList<BoardPoint> Points { get; init; } = [];

    public string Text { get; init; } = "";

    /// <summary>Libellé dessiné au centre de la forme (aires d'un carré).</summary>
    public string Label { get; init; } = "";

    /// <summary>Image : chemin local ou URL http(s).</summary>
    public string Source { get; init; } = "";

    /// <summary>Crédit ou licence affiché sous une image.</summary>
    public string Credit { get; init; } = "";

    public string Color { get; init; } = "";
    public bool Filled { get; init; }
    public bool Dashed { get; init; }
    public double Width { get; init; } = 2.6;

    /// <summary>Expression de f(x) pour une courbe.</summary>
    public string Expression { get; init; } = "";
    public double From { get; init; } = -5;
    public double To { get; init; } = 5;
}

/// <summary>
/// Une étape de l'explication : une phrase dite, et ce qui apparaît (ou
/// s'efface) sur le tableau à ce moment-là. C'est l'unité qui synchronise la
/// voix et le dessin.
/// </summary>
public sealed record BoardStep(
    string Say,
    IReadOnlyList<string> Show,
    IReadOnlyList<string> Erase,
    IReadOnlyList<string> Focus);

/// <summary>Ce que Jarvis dessine et raconte sur le tableau blanc.</summary>
public sealed record BoardScene(
    string Title,
    IReadOnlyList<BoardElement> Elements,
    IReadOnlyList<BoardStep> Steps)
{
    public static BoardScene Empty { get; } = new("Tableau", [], []);

    /// <summary>Ancien format « lignes + fonctions » : converti en scène, sans le perdre.</summary>
    public static BoardScene FromScript(BoardScript script)
    {
        var elements = new List<BoardElement>();
        var steps = new List<BoardStep>();
        if (script.Title.Length > 0)
        {
            elements.Add(new BoardElement
            {
                Id = "titre",
                Kind = "texte",
                X1 = 60,
                Y1 = 40,
                Text = script.Title,
                Width = 30,
                Color = "encre",
            });
            steps.Add(new BoardStep(script.Title, ["titre"], [], ["titre"]));
        }

        int count = Math.Min(script.Lines.Count, 8);
        for (int index = 0; index < count; index++)
        {
            string id = "ligne" + index;
            elements.Add(new BoardElement
            {
                Id = id,
                Kind = "texte",
                X1 = 60,
                Y1 = 140 + index * 52,
                Text = script.Lines[index].Text,
                Width = 22,
                Color = "encre",
            });
            steps.Add(new BoardStep(script.Lines[index].Text, [id], [], [id]));
        }

        for (int index = 0; index < script.Curves.Count && index < 2; index++)
        {
            BoardCurve curve = script.Curves[index];
            string id = "courbe" + index;
            elements.Add(new BoardElement
            {
                Id = id,
                Kind = "courbe",
                X1 = 520,
                Y1 = 150,
                X2 = 900,
                Y2 = 470,
                Expression = curve.Expression,
                From = curve.From,
                To = curve.To,
                Color = index == 0 ? "bleu" : "vert",
            });
            steps.Add(new BoardStep("Voici la courbe.", [id], [], [id]));
        }

        if (steps.Count == 0)
        {
            steps.Add(new BoardStep("", [], [], []));
        }
        return new BoardScene(script.Title, elements, steps);
    }
}

/// <summary>
/// Le tableau blanc, dans l'interface. Un outil du modèle le remplit : la couche
/// Core ne connaît pas la fenêtre, elle passe par ce point d'entrée.
/// </summary>
public static class Board
{
    /// <summary>Ouvre (ou met à jour) le tableau et renvoie un texte court pour le modèle.</summary>
    public static Func<BoardScene, string>? Show { get; set; }
}

/// <summary>Ancien format conservé pour les appels déjà enregistrés.</summary>
public sealed record BoardScript(
    string Title,
    IReadOnlyList<BoardLine> Lines,
    IReadOnlyList<BoardCurve> Curves)
{
    public static BoardScript Empty { get; } = new("Tableau", [], []);
}
