using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jarvis.Core;

/// <summary>
/// Traduit le JSON de l'outil « tableau » en document typé. Le vocabulaire de
/// l'outil est celui du modèle (type, taille, pointille…) : cette couche le
/// ramène au format du fichier <c>.board</c>, puis laisse <see cref="BoardJson"/>
/// construire les formes. Il n'y a donc qu'un seul lecteur de formes pour tout
/// le programme.
/// </summary>
public static class BoardBuilder
{
    private const int MaxShapes = 60;

    private const int MaxSteps = 30;

    private static readonly HashSet<string> KnownKinds = new(StringComparer.Ordinal)
    {
        "point", "segment", "droite", "fleche", "flèche", "cercle", "rectangle",
        "carre", "carré", "polygone", "aire", "angle", "note", "image", "courbe", "texte",
    };

    /// <summary>Construit le document, l'ouvre, et renvoie un texte court pour le modèle.</summary>
    public static string Show(JsonElement root)
    {
        if (Board.Show is null)
        {
            return "Le tableau blanc est fermé : dis à l'élève de rouvrir la fenêtre du tableau.";
        }

        (BoardDocument? document, string? error) = Build(root);
        if (document is null)
        {
            return error ?? "Tableau refusé.";
        }
        return Board.Show(document);
    }

    /// <summary>Le document, ou la raison du refus.</summary>
    public static (BoardDocument? Document, string? Error) Build(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return (null, "Tableau refusé : il faut un objet JSON.");
        }
        string title = Text(root, "titre");
        if (title.Length == 0)
        {
            title = Text(root, "title");
        }
        if (title.Length == 0)
        {
            title = "Tableau";
        }

        if (!root.TryGetProperty("elements", out JsonElement elements) ||
            elements.ValueKind != JsonValueKind.Array)
        {
            return (null, "Tableau refusé : il manque la liste « elements ».");
        }

        var shapes = new List<BoardShape>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement item in elements.EnumerateArray())
        {
            if (shapes.Count >= MaxShapes)
            {
                break;
            }
            BoardShape? shape = Read(item, known);
            if (shape is null)
            {
                continue;
            }
            shapes.Add(shape);
            known.Add(shape.Id);
        }

        if (shapes.Count == 0)
        {
            return (null, "Tableau refusé : aucune forme lisible (chaque élément a besoin d'un « id » et d'un « type »).");
        }

        var steps = ReadSteps(root, known, shapes);
        BoardDocument document = BoardLayout.Normalize(new BoardDocument
        {
            Title = title,
            Subject = Text(root, "matiere"),
            Shapes = shapes,
            Steps = steps,
        });

        if (!BoardValidator.IsSound(document))
        {
            return (null, "Tableau refusé :\n" + BoardValidator.Describe(document) +
                          "\nCorrige ces formes puis rappelle l'outil.");
        }
        return (document, null);
    }

    /// <summary>
    /// Une forme depuis un élément du modèle ; null si elle est inutilisable.
    /// Les contrôles propres à l'outil (expression d'une courbe, source d'une
    /// image, texte d'un titre) se font avant la lecture commune.
    /// </summary>
    private static BoardShape? Read(JsonElement item, HashSet<string> known)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        string id = Text(item, "id").Trim();
        if (id.Length == 0 || known.Contains(id))
        {
            return null;
        }
        string kind = Text(item, "type").Trim().ToLowerInvariant();
        if (!KnownKinds.Contains(kind))
        {
            kind = "texte";
        }
        if (kind == "courbe" && !IsPlot(item))
        {
            return null;
        }
        if (kind == "image" && Text(item, "src").Length == 0)
        {
            return null;
        }
        if (kind == "texte" && Text(item, "texte").Length == 0)
        {
            return null;
        }

        return BoardJson.ReadShape(Canonical(item, id, kind), 0);
    }

    /// <summary>
    /// Le même élément, écrit avec les noms du format <c>.board</c> : c'est la
    /// seule traduction que fait ce fichier.
    /// </summary>
    private static JsonElement Canonical(JsonElement item, string id, string kind)
    {
        var box = new JsonObject
        {
            ["kind"] = kind switch
            {
                "carre" or "carré" => "polygone",
                "flèche" => "fleche",
                _ => kind,
            },
            ["id"] = id,
            ["x1"] = Number(item, "x1"),
            ["y1"] = Number(item, "y1"),
            ["x2"] = Number(item, "x2"),
            ["y2"] = Number(item, "y2"),
            ["x3"] = Number(item, "x3"),
            ["y3"] = Number(item, "y3"),
            ["color"] = Color(item),
            ["width"] = Number(item, "epaisseur") is > 0 and var width ? width : 2.6,
            ["dashed"] = Flag(item, "pointille"),
            ["filled"] = Flag(item, "rempli") || kind == "aire",
        };

        switch (kind)
        {
            case "carre":
            case "carré":
                (List<BoardPoint> square, string label) = Square(item);
                box["points"] = Array(square);
                box["label"] = label;
                break;

            case "polygone":
            case "aire":
                box["points"] = Array(Points(item));
                box["label"] = Text(item, "label");
                break;

            case "cercle":
                box["r"] = Number(item, "r") is > 0 and var radius ? radius : 60;
                break;

            case "rectangle":
                box["label"] = Text(item, "label");
                break;

            case "texte":
                box["text"] = Text(item, "texte");
                box["size"] = Number(item, "taille") is > 0 and var size ? size : 22;
                box["align"] = Text(item, "align");
                break;

            case "note":
                box["text"] = Text(item, "texte");
                break;

            case "image":
                box["src"] = Text(item, "src");
                box["credit"] = Text(item, "credit");
                break;

            case "courbe":
                box["expression"] = Text(item, "expression");
                box["from"] = Number(item, "de", -5);
                box["to"] = Number(item, "a", 5);
                break;
        }

        return JsonSerializer.SerializeToElement(box);
    }

    /// <summary>
    /// Un carré construit sur le segment A-B, du côté opposé au point C. Le
    /// modèle donne souvent quatre sommets approximatifs : ici le carré est
    /// calculé, donc toujours collé au côté et tourné vers l'extérieur.
    /// </summary>
    private static (List<BoardPoint> Points, string Label) Square(JsonElement item)
    {
        double ax = Number(item, "x1");
        double ay = Number(item, "y1");
        double bx = Number(item, "x2");
        double by = Number(item, "y2");
        double cx = Number(item, "x3");
        double cy = Number(item, "y3");

        string label = Text(item, "label");
        if (label.Length == 0)
        {
            label = SquareLabel(Text(item, "id"));
        }

        double dx = bx - ax;
        double dy = by - ay;
        if (Math.Abs(dx) < 1 && Math.Abs(dy) < 1)
        {
            return ([new BoardPoint(ax, ay), new BoardPoint(ax + 120, ay),
                new BoardPoint(ax + 120, ay + 120), new BoardPoint(ax, ay + 120)], label);
        }

        // La normale au segment, orientée à l'opposé du sommet C.
        double nx = -dy;
        double ny = dx;
        if ((cx - ax) * nx + (cy - ay) * ny > 0)
        {
            nx = -nx;
            ny = -ny;
        }
        return ([new BoardPoint(ax, ay), new BoardPoint(bx, by),
            new BoardPoint(bx + nx, by + ny), new BoardPoint(ax + nx, ay + ny)], label);
    }

    /// <summary>a² sur carre_a, b² sur carre_b, c² sur carre_c, sinon rien.</summary>
    private static string SquareLabel(string id)
    {
        string name = id.ToLowerInvariant();
        if (name.EndsWith("_a", StringComparison.Ordinal) || name.EndsWith("ab", StringComparison.Ordinal))
        {
            return "a^2";
        }
        if (name.EndsWith("_b", StringComparison.Ordinal) || name.EndsWith("ac", StringComparison.Ordinal))
        {
            return "b^2";
        }
        if (name.EndsWith("_c", StringComparison.Ordinal) || name.EndsWith("bc", StringComparison.Ordinal))
        {
            return "c^2";
        }
        return "";
    }

    private static bool IsPlot(JsonElement item)
    {
        string expression = Text(item, "expression");
        if (expression.Length == 0)
        {
            return false;
        }
        try
        {
            MathEval.Compile(expression);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static List<BoardStep> ReadSteps(JsonElement root, HashSet<string> known,
        List<BoardShape> shapes)
    {
        var steps = new List<BoardStep>();
        if (root.TryGetProperty("etapes", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in list.EnumerateArray())
            {
                if (steps.Count >= MaxSteps)
                {
                    break;
                }
                steps.Add(new BoardStep(
                    Text(item, "dit"),
                    Ids(item, "montre", known),
                    Ids(item, "efface", known),
                    Ids(item, "focus", known)));
            }
        }
        if (steps.Count == 0)
        {
            steps.Add(new BoardStep("", shapes.Select(shape => shape.Id).ToList(), [], []));
        }

        // Une forme absente de toutes les étapes ne s'afficherait jamais : on la
        // rattache à la dernière plutôt que de perdre une partie du dessin.
        var shown = steps.SelectMany(step => step.Show).ToHashSet(StringComparer.Ordinal);
        List<string> missing = shapes.Select(shape => shape.Id)
            .Where(id => !shown.Contains(id))
            .ToList();
        if (missing.Count > 0)
        {
            BoardStep last = steps[^1];
            steps[^1] = last with { Show = last.Show.Concat(missing).ToList() };
        }
        return steps;
    }

    private static List<string> Ids(JsonElement item, string name, HashSet<string> known)
    {
        var ids = new List<string>();
        if (!item.TryGetProperty(name, out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }
        foreach (JsonElement entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String)
            {
                continue;
            }
            string id = (entry.GetString() ?? "").Trim();
            if (known.Contains(id) && !ids.Contains(id))
            {
                ids.Add(id);
            }
        }
        return ids;
    }

    private static List<BoardPoint> Points(JsonElement item)
    {
        var points = new List<BoardPoint>();
        if (!item.TryGetProperty("points", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return points;
        }
        foreach (JsonElement pair in list.EnumerateArray())
        {
            if (pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() >= 2 &&
                pair[0].ValueKind == JsonValueKind.Number && pair[1].ValueKind == JsonValueKind.Number)
            {
                points.Add(new BoardPoint(pair[0].GetDouble(), pair[1].GetDouble()));
            }
        }
        return points;
    }

    private static JsonArray Array(IEnumerable<BoardPoint> points)
    {
        var array = new JsonArray();
        foreach (BoardPoint point in points)
        {
            array.Add(new JsonArray(point.X, point.Y));
        }
        return array;
    }

    private static string Color(JsonElement item)
    {
        string color = Text(item, "couleur");
        return color.Length == 0 ? "encre" : color;
    }

    private static string Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? (value.GetString() ?? "").Trim()
            : "";

    private static double Number(JsonElement item, string name) => Number(item, name, 0);

    private static double Number(JsonElement item, string name, double fallback) =>
        item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : fallback;

    private static bool Flag(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty(name, out JsonElement value) &&
        (value.ValueKind == JsonValueKind.True ||
         (value.ValueKind == JsonValueKind.Number && value.GetDouble() != 0));
}
