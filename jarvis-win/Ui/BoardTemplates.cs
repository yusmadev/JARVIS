using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Les tableaux de départ : une frise, une carte mentale, un organigramme.
/// Chacun est un document complet, avec ses étapes, pour que l'élève puisse
/// les rejouer et les modifier comme un tableau dessiné par Jarvis.
/// </summary>
public static class BoardTemplates
{
    /// <summary>Les trois modèles proposés dans la barre d'outils.</summary>
    public static IReadOnlyList<(string Name, Func<BoardDocument> Build)> All { get; } =
    [
        ("Frise chronologique", Frise),
        ("Carte mentale", MindMap),
        ("Organigramme", Flowchart),
    ];

    public static BoardDocument Frise() => Build("Frise chronologique",
    [
        ("titre", Title("Frise chronologique")),
        ("axe", new BoardLine
        {
            Id = "axe",
            From = new BoardPoint(90, 330),
            To = new BoardPoint(910, 330),
            Style = new BoardStyle("encre", 3, false, false),
        }),
    ], [
        ("titre", "Une frise, ça se lit de gauche à droite."),
        ("axe", "Je trace l'axe du temps."),
    ], node: (index, x) =>
    [
        ("n" + index, new BoardDot { Id = "n" + index, At = new BoardPoint(x, 330), Style = new BoardStyle("bleu") }),
        ("d" + index, new BoardText
        {
            Id = "d" + index,
            At = new BoardPoint(x, 372),
            Text = "date " + (index + 1),
            Size = 18,
            Align = "centre",
            Style = new BoardStyle("bleu"),
        }),
        ("e" + index, new BoardNote
        {
            Id = "e" + index,
            Area = new BoardBox(x - 85, 190, 170, 100),
            Text = "événement " + (index + 1),
            Style = new BoardStyle("bleu"),
        }),
    ], nodeCount: 5);

    public static BoardDocument MindMap() => BuildMindMap();

    public static BoardDocument Flowchart() => BuildFlowchart();

    /// <summary>Le titre d'un tableau, centré en haut.</summary>
    private static BoardText Title(string text) => new()
    {
        Id = "titre",
        At = new BoardPoint(BoardRenderer.CanvasWidth / 2, 54),
        Text = text,
        Size = 28,
        Align = "centre",
        Style = new BoardStyle("encre", 2),
    };

    private static BoardDocument Build(string title,
        IReadOnlyList<(string Id, BoardShape Shape)> fixedShapes,
        IReadOnlyList<(string Id, string Say)> opening,
        Func<int, double, IReadOnlyList<(string Id, BoardShape Shape)>> node,
        int nodeCount)
    {
        var shapes = fixedShapes.Select(pair => pair.Shape).ToList();
        var steps = new List<BoardStep>();
        foreach ((string id, string say) in opening)
        {
            steps.Add(new BoardStep(say, [id], [], [id]));
        }

        for (int index = 0; index < nodeCount; index++)
        {
            double x = 90 + (BoardRenderer.CanvasWidth - 180) * index / Math.Max(1, nodeCount - 1);
            var parts = node(index, x);
            shapes.AddRange(parts.Select(part => part.Shape));
            steps.Add(new BoardStep(
                "Étape " + (index + 1) + ".",
                parts.Select(part => part.Id).ToList(),
                [],
                [parts[0].Id]));
        }

        return new BoardDocument
        {
            Title = title,
            Shapes = shapes,
            Steps = steps,
        };
    }

    private static BoardDocument BuildMindMap()
    {
        string[] branches = ["idée 1", "idée 2", "idée 3", "idée 4", "idée 5", "idée 6"];
        var shapes = new List<BoardShape>
        {
            Title("Carte mentale"),
            new BoardNote
            {
                Id = "centre",
                Area = new BoardBox(400, 250, 200, 100),
                Text = "sujet",
                Style = new BoardStyle("bleu"),
            },
        };
        var steps = new List<BoardStep>
        {
            new("Le sujet au centre.", ["titre", "centre"], ["titre"], ["centre"]),
        };

        // Le titre occupe le haut : les branches restent sous lui.
        double cx = 500;
        double cy = 320;
        double radiusX = 330;
        double radiusY = 190;
        var center = new BoardBox(cx - 100, cy - 50, 200, 100);
        for (int index = 0; index < branches.Length; index++)
        {
            double angle = -Math.PI / 2 + index * 2 * Math.PI / branches.Length;
            double x = cx + Math.Cos(angle) * radiusX;
            double y = cy + Math.Sin(angle) * radiusY;
            string id = "b" + index;
            var note = new BoardBox(x - 85, y - 38, 170, 76);
            shapes.Add(new BoardLine
            {
                Id = "l" + index,
                From = Edge(center, angle),
                To = Edge(note, angle + Math.PI),
                Style = new BoardStyle("gris", 2, true),
            });
            shapes.Add(new BoardNote
            {
                Id = id,
                Area = note,
                Text = branches[index],
                Style = new BoardStyle(index % 2 == 0 ? "vert" : "orange"),
            });
            steps.Add(new BoardStep("Une branche de plus.", ["l" + index, id], [], [id]));
        }

        return new BoardDocument { Title = "Carte mentale", Shapes = shapes, Steps = steps };
    }

    /// <summary>Le point où un rayon parti du centre d'une boîte touche son bord.</summary>
    private static BoardPoint Edge(BoardBox box, double angle)
    {
        double dx = Math.Cos(angle);
        double dy = Math.Sin(angle);
        double reach = Math.Min(
            box.Width / 2 / Math.Max(1e-6, Math.Abs(dx)),
            box.Height / 2 / Math.Max(1e-6, Math.Abs(dy)));
        return new BoardPoint(box.CenterX + dx * reach, box.CenterY + dy * reach);
    }

    private static BoardDocument BuildFlowchart()
    {
        var shapes = new List<BoardShape>
        {
            Title("Organigramme"),
            new BoardNote { Id = "a", Area = new BoardBox(390, 110, 220, 80), Text = "départ", Style = new BoardStyle("bleu") },
            new BoardNote { Id = "b", Area = new BoardBox(160, 280, 220, 80), Text = "cas 1", Style = new BoardStyle("vert") },
            new BoardNote { Id = "c", Area = new BoardBox(620, 280, 220, 80), Text = "cas 2", Style = new BoardStyle("orange") },
            new BoardNote { Id = "d", Area = new BoardBox(390, 450, 220, 80), Text = "fin", Style = new BoardStyle("violet") },
            new BoardLine { Id = "ab", From = new BoardPoint(455, 190), To = new BoardPoint(300, 280), Arrow = true },
            new BoardLine { Id = "ac", From = new BoardPoint(545, 190), To = new BoardPoint(700, 280), Arrow = true },
            new BoardLine { Id = "bd", From = new BoardPoint(300, 360), To = new BoardPoint(455, 450), Arrow = true },
            new BoardLine { Id = "cd", From = new BoardPoint(700, 360), To = new BoardPoint(545, 450), Arrow = true },
        };

        return new BoardDocument
        {
            Title = "Organigramme",
            Shapes = shapes,
            Steps =
            [
                new("On part d'en haut.", ["titre", "a"], ["titre"], ["a"]),
                new("Deux possibilités.", ["ab", "b", "ac", "c"], [], ["b"]),
                new("Les deux mènent à la fin.", ["bd", "cd", "d"], [], ["d"]),
            ],
        };
    }
}
