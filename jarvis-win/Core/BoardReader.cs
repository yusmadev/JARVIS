using System.Text.Json;

namespace Jarvis.Core;

/// <summary>
/// La construction de la scène du tableau blanc : le modèle décrit des éléments
/// et des étapes, on les lit, on les recadre et on les complète (côtés, aires).
/// Ces fonctions sont séparées des autres outils : elles ne touchent ni l'ENT ni
/// le réseau, et se vérifient seules avec <c>--board-check</c>.
/// Les lecteurs JSON (<c>Text</c>, <c>Double</c>, …) restent dans ToolBox.
/// </summary>
internal static class BoardReader
{
    /// <summary>Vérification de développement : lit les arguments de « tableau » comme le modèle.</summary>
    internal static string BoardForCheck(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return ShowBoard(document.RootElement);
    }

    /// <summary>
    /// Certains modèles dessinent en unités mathématiques (0 à 4) au lieu de la
    /// zone 1000 × 600 : sans remise à l'échelle, la figure tient dans un point
    /// du coin. On l'agrandit et on la centre quand les coordonnées sont petites.
    /// </summary>
    private static void FitCanvas(List<BoardElement> elements)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        void Take(double x, double y)
        {
            if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                return;
            }
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        foreach (BoardElement element in elements)
        {
            // Une courbe a déjà sa zone en pixels.
            if (element.Kind == "courbe")
            {
                continue;
            }
            Take(element.X1, element.Y1);
            // Seuls les types qui utilisent réellement x2/y2 (et x3/y3) comptent :
            // un point a x2 = 0 par défaut, ce qui faussait toute la zone.
            if (element.Kind is "segment" or "droite" or "fleche" or "rectangle" or "note" or "courbe")
            {
                Take(element.X2, element.Y2);
            }
            if (element.Kind == "angle")
            {
                Take(element.X2, element.Y2);
                Take(element.X3, element.Y3);
            }
            if (element.Kind == "cercle")
            {
                Take(element.X1 - element.Radius, element.Y1 - element.Radius);
                Take(element.X1 + element.Radius, element.Y1 + element.Radius);
            }
            foreach (BoardPoint point in element.Points)
            {
                Take(point.X, point.Y);
            }
        }
        if (maxX == double.MinValue || maxY == double.MinValue)
        {
            return;
        }

        bool tiny = maxX <= 24 && maxY <= 24;
        bool outside = minX < 10 || minY < 10 || maxX > 990 || maxY > 590;
        if (!tiny && !outside)
        {
            return;
        }

        double spanX = Math.Max(maxX - minX, 1e-6);
        double spanY = Math.Max(maxY - minY, 1e-6);
        // Petites coordonnées (unités mathématiques) : on agrandit. Figure qui
        // déborde ou part dans le négatif : on la ramène dans la zone.
        double scale = tiny
            ? Math.Min(820 / spanX, 460 / spanY)
            : Math.Min(1, Math.Min(900 / spanX, 540 / spanY));
        if (scale < 0.08 || (tiny && scale < 8))
        {
            return;
        }
        double left = 90 + (820 - spanX * scale) / 2;
        double top = 70 + (460 - spanY * scale) / 2;

        var fitted = new List<BoardElement>(elements.Count);
        foreach (BoardElement element in elements)
        {
            if (element.Kind == "courbe")
            {
                fitted.Add(element);
                continue;
            }
            fitted.Add(element with
            {
                X1 = left + (element.X1 - minX) * scale,
                Y1 = top + (element.Y1 - minY) * scale,
                X2 = left + (element.X2 - minX) * scale,
                Y2 = top + (element.Y2 - minY) * scale,
                X3 = left + (element.X3 - minX) * scale,
                Y3 = top + (element.Y3 - minY) * scale,
                Radius = element.Radius > 0 && element.Radius < 20
                    ? Math.Min(element.Radius * scale, 240)
                    : element.Radius,
                Points = element.Points.Select(point => new BoardPoint(
                    left + (point.X - minX) * scale,
                    top + (point.Y - minY) * scale)).ToList(),
            });
        }
        elements.Clear();
        elements.AddRange(fitted);
    }

    /// <summary>
    /// Le tableau blanc : le modèle décrit une scène (des éléments) et des étapes
    /// (une phrase, ce qui apparaît). Le format « lignes + fonctions » reste lu.
    /// </summary>
    internal static string ShowBoard(JsonElement root)
    {
        if (Board.Show is null)
        {
            return "Le tableau blanc n'est pas disponible.";
        }
        string title = ToolBox.Text(root, "titre");
        if (title.Length == 0)
        {
            title = "Tableau";
        }

        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("elements", out JsonElement elementList) &&
            elementList.ValueKind == JsonValueKind.Array)
        {
            var elements = new List<BoardElement>();
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement item in elementList.EnumerateArray())
            {
                if (elements.Count >= 60)
                {
                    break;
                }
                string id = ToolBox.Text(item, "id").Trim();
                string kind = ToolBox.Text(item, "type").Trim().ToLowerInvariant();
                if (id.Length == 0 || !known.Add(id))
                {
                    continue;
                }
                if (kind.Length == 0)
                {
                    kind = "texte";
                }
                string expression = ToolBox.Text(item, "expression");
                if (kind == "courbe")
                {
                    if (expression.Length == 0)
                    {
                        continue;
                    }
                    try
                    {
                        MathEval.Compile(expression);
                    }
                    catch (FormatException error)
                    {
                        return "Courbe refusée : " + error.Message + " (écrire par exemple x^2 - 3).";
                    }
                }

                var points = new List<BoardPoint>();
                if (item.TryGetProperty("points", out JsonElement vertices) &&
                    vertices.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement pair in vertices.EnumerateArray())
                    {
                        if (pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() >= 2)
                        {
                            points.Add(new BoardPoint(pair[0].GetDouble(), pair[1].GetDouble()));
                        }
                    }
                }

                double size = ToolBox.Double(item, "taille", 0);
                BoardElement element = new BoardElement
                {
                    Id = id,
                    Kind = kind,
                    X1 = ToolBox.Double(item, "x1", 0),
                    Y1 = ToolBox.Double(item, "y1", 0),
                    X2 = ToolBox.Double(item, "x2", 0),
                    Y2 = ToolBox.Double(item, "y2", 0),
                    X3 = ToolBox.Double(item, "x3", 0),
                    Y3 = ToolBox.Double(item, "y3", 0),
                    Radius = ToolBox.Double(item, "r", 60),
                    Points = points,
                    Text = ToolBox.Text(item, "texte"),
                    Label = ToolBox.Text(item, "label"),
                    Source = ToolBox.Text(item, "src"),
                    Credit = ToolBox.Text(item, "credit"),
                    Color = ToolBox.Text(item, "couleur"),
                    Filled = Flag(item, "rempli"),
                    Dashed = Flag(item, "pointille"),
                    Width = ToolBox.Double(item, "epaisseur", size > 0 ? size : 2.6),
                    Expression = expression,
                    From = ToolBox.Double(item, "de", -5),
                    To = ToolBox.Double(item, "a", 5),
                };
                if (kind == "carre")
                {
                    element = SquareOnSegment(element);
                }
                elements.Add(element);
            }
            if (elements.Count == 0)
            {
                return "Tableau refusé : aucun élément lisible (il faut id et type).";
            }
            FitCanvas(elements);
            CenterAreaLabels(elements);
            LabelSquares(elements, title);

            var steps = new List<BoardStep>();
            if (root.TryGetProperty("etapes", out JsonElement stepList) &&
                stepList.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in stepList.EnumerateArray())
                {
                    if (steps.Count >= 24)
                    {
                        break;
                    }
                    steps.Add(new BoardStep(
                        ToolBox.Text(item, "dit"),
                        Ids(item, "montre", known),
                        Ids(item, "efface", known),
                        Ids(item, "focus", known)));
                }
            }
            if (steps.Count == 0)
            {
                steps.Add(new BoardStep("", elements.Select(element => element.Id).ToList(), [], []));
            }

            // Un élément absent de toutes les étapes ne s'afficherait jamais : on
            // le rattache à la dernière, plutôt que de perdre une partie du dessin.
            var shown = steps.SelectMany(step => step.Show)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = elements.Select(element => element.Id)
                .Where(id => !shown.Contains(id))
                .ToList();
            if (missing.Count > 0)
            {
                BoardStep last = steps[^1];
                steps[^1] = last with { Show = last.Show.Concat(missing).ToList() };
            }

            return Board.Show(new BoardScene(title, elements, steps));
        }

        // Ancien format : un titre, des lignes, des courbes.
        var lines = new List<BoardLine>();
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("lignes", out JsonElement items) &&
            items.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    continue;
                }
                string line = (item.GetString() ?? "").Trim();
                if (line.Length > 0)
                {
                    lines.Add(new BoardLine(line));
                }
            }
        }
        var curves = new List<BoardCurve>();
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("fonctions", out JsonElement functions) &&
            functions.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement function in functions.EnumerateArray())
            {
                string expression = ToolBox.Text(function, "expression");
                if (expression.Length == 0)
                {
                    continue;
                }
                try
                {
                    MathEval.Compile(expression);
                }
                catch (FormatException error)
                {
                    return "Fonction refusée : " + error.Message + " (écrire par exemple x^2 - 3).";
                }
                curves.Add(new BoardCurve(expression, ToolBox.Double(function, "de", -5),
                    ToolBox.Double(function, "a", 5)));
            }
        }
        return Board.Show(BoardScene.FromScript(new BoardScript(title, lines, curves)));
    }

    /// <summary>
    /// Les libellés d'aires (a^2, b^2, c^2) sont souvent posés au hasard par le
    /// modèle et se chevauchent. On les recale au centre du carré le plus proche.
    /// </summary>
    private static void CenterAreaLabels(List<BoardElement> elements)
    {
        List<BoardElement> squares = elements
            .Where(element => element.Kind == "carre" && element.Points.Count >= 4)
            .ToList();
        if (squares.Count == 0)
        {
            return;
        }
        for (int index = 0; index < elements.Count; index++)
        {
            BoardElement text = elements[index];
            if (text.Kind != "texte" || !IsAreaLabel(text.Text))
            {
                continue;
            }
            BoardElement square = squares.MinBy(candidate =>
            {
                double cx = candidate.Points.Average(point => point.X);
                double cy = candidate.Points.Average(point => point.Y);
                return (text.X1 - cx) * (text.X1 - cx) + (text.Y1 - cy) * (text.Y1 - cy);
            })!;
            double size = text.Width > 4 ? text.Width : 22;
            elements[index] = text with
            {
                X1 = square.Points.Average(point => point.X) - size * 0.55,
                Y1 = square.Points.Average(point => point.Y) - size * 0.55,
            };
        }
    }

    /// <summary>
    /// Si le modèle oublie les libellés des trois carrés de Pythagore, on les
    /// ajoute nous-mêmes : le plus grand carré est celui de l'hypoténuse (c²),
    /// les deux autres sont a² et b². Le rendu les centre dans chaque carré.
    /// </summary>
    private static void LabelSquares(List<BoardElement> elements, string title)
    {
        bool pythagoras = title.Contains("pythagore", StringComparison.OrdinalIgnoreCase) ||
            elements.Any(element => element.Id.StartsWith("carre_", StringComparison.OrdinalIgnoreCase));
        if (!pythagoras || elements.Any(element =>
                element.Kind == "texte" && IsAreaLabel(element.Text)))
        {
            return;
        }
        var squares = elements
            .Select((element, index) => (element, index))
            .Where(item => item.element.Kind == "carre" && item.element.Points.Count >= 4)
            .ToList();
        if (squares.Count != 3 || squares.Any(item => item.element.Label.Length > 0))
        {
            return;
        }
        // Le nom du carré porte souvent l'intention du modèle (carre_a,
        // carre_ab…). On le suit ; sinon on retombe sur la taille : le plus
        // grand carré est celui de l'hypoténuse.
        string[] labels = ["a^2", "b^2", "c^2"];
        var named = squares
            .Select(item => LabelFor(item.element))
            .ToList();
        if (named.Any(label => label.Length == 0) ||
            named.Distinct(StringComparer.Ordinal).Count() != 3)
        {
            var ordered = squares.OrderBy(item => SideLength(item.element)).ToList();
            for (int rank = 0; rank < ordered.Count; rank++)
            {
                elements[ordered[rank].index] = ordered[rank].element with { Label = labels[rank] };
            }
            return;
        }
        for (int rank = 0; rank < squares.Count; rank++)
        {
            elements[squares[rank].index] = squares[rank].element with { Label = named[rank] };
        }
    }

    /// <summary>a² sur carre_a ou carre_ab, b² sur carre_b ou carre_ac, c² sinon.</summary>
    private static string LabelFor(BoardElement square)
    {
        string id = square.Id.ToLowerInvariant();
        if (id.EndsWith("_a", StringComparison.Ordinal) || id.EndsWith("ab", StringComparison.Ordinal))
        {
            return "a^2";
        }
        if (id.EndsWith("_b", StringComparison.Ordinal) || id.EndsWith("ac", StringComparison.Ordinal))
        {
            return "b^2";
        }
        if (id.EndsWith("_c", StringComparison.Ordinal) || id.EndsWith("bc", StringComparison.Ordinal))
        {
            return "c^2";
        }
        return "";
    }

    private static double SideLength(BoardElement square)
    {
        BoardPoint a = square.Points[0];
        BoardPoint b = square.Points[1];
        return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    /// <summary>« a2 », « a^2 » ou « a² » : un libellé d'aire, pas un mot.</summary>
    private static bool IsAreaLabel(string value)
    {
        string text = value.Replace(" ", "").Replace("²", "2").Replace("^", "");
        return text.Length == 2 && char.IsLetter(text[0]) && text[1] == '2';
    }

    /// <summary>
    /// Construit un carré sur le segment A-B, du côté opposé au point P. C'est
    /// ce qui manquait au carré de l'hypoténuse : le modèle donnait quatre
    /// sommets approximatifs et le carré tombait à côté du côté. Ici le carré
    /// est calculé, donc toujours collé au segment et tourné vers l'extérieur.
    /// </summary>
    private static BoardElement SquareOnSegment(BoardElement source)
    {
        double ax = source.X1, ay = source.Y1;
        double bx = source.X2, by = source.Y2;
        double dx = bx - ax, dy = by - ay;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (!double.IsFinite(length) || length < 1)
        {
            return source;
        }
        // Normale au segment, puis choix du côté : le carré doit s'éloigner de P.
        // Si P est du côté de la normale, on prend l'autre côté (produit scalaire).
        double nx = -dy / length, ny = dx / length;
        double mx = (ax + bx) / 2, my = (ay + by) / 2;
        if ((source.X3 - mx) * nx + (source.Y3 - my) * ny > 0)
        {
            nx = -nx;
            ny = -ny;
        }
        double ox = nx * length, oy = ny * length;
        return source with
        {
            Kind = "carre",
            Points = new List<BoardPoint>
            {
                new(ax, ay),
                new(bx, by),
                new(bx + ox, by + oy),
                new(ax + ox, ay + oy),
            },
        };
    }

    private static bool Flag(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string> Ids(JsonElement item, string name, HashSet<string> known)
    {
        var list = new List<string>();
        if (item.ValueKind != JsonValueKind.Object ||
            !item.TryGetProperty(name, out JsonElement array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            return list;
        }
        foreach (JsonElement value in array.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String)
            {
                continue;
            }
            string id = (value.GetString() ?? "").Trim();
            if (id.Length > 0 && known.Contains(id) &&
                !list.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(id);
            }
        }
        return list;
    }
}
