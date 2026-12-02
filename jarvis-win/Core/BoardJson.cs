using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>
/// La lecture et l'écriture du format tableau. Un seul lecteur pour les deux
/// usages : le JSON que le modèle produit pour l'outil « tableau », et les
/// fichiers <c>.board</c> enregistrés. Sans ce partage, les deux formats
/// divergeaient au premier type ajouté.
/// </summary>
public static class BoardJson
{
    /// <summary>Écrit le document en JSON lisible, avec un champ « kind » par forme.</summary>
    public static string Write(BoardDocument document)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", document.Version);
            writer.WriteString("title", document.Title);
            writer.WriteString("subject", document.Subject);
            writer.WriteString("updated", document.Updated);

            writer.WriteStartArray("shapes");
            foreach (BoardShape shape in document.Shapes)
            {
                writer.WriteStartObject();
                writer.WriteString("kind", shape.Kind);
                writer.WriteString("id", shape.Id);
                WriteStyle(writer, shape.Style);
                WriteShape(writer, shape);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("steps");
            foreach (BoardStep step in document.Steps)
            {
                writer.WriteStartObject();
                writer.WriteString("say", step.Say);
                WriteStrings(writer, "show", step.Show);
                WriteStrings(writer, "erase", step.Erase);
                WriteStrings(writer, "focus", step.Focus);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("ink");
            foreach (BoardStroke stroke in document.Ink)
            {
                writer.WriteStartObject();
                writer.WriteString("color", stroke.Color);
                writer.WriteNumber("width", stroke.Width);
                writer.WriteBoolean("highlight", stroke.Highlight);
                writer.WriteStartArray("points");
                foreach (BoardPoint point in stroke.Points)
                {
                    writer.WriteStartArray();
                    writer.WriteNumberValue(point.X);
                    writer.WriteNumberValue(point.Y);
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteStyle(Utf8JsonWriter writer, BoardStyle style)
    {
        writer.WriteString("color", style.Color);
        writer.WriteNumber("width", style.Width);
        if (style.Dashed)
        {
            writer.WriteBoolean("dashed", true);
        }
        if (style.Filled)
        {
            writer.WriteBoolean("filled", true);
        }
    }

    private static void WriteStrings(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        writer.WriteStartArray(name);
        foreach (string value in values)
        {
            writer.WriteStringValue(value);
        }
        writer.WriteEndArray();
    }

    private static void WriteShape(Utf8JsonWriter writer, BoardShape shape)
    {
        switch (shape)
        {
            case BoardDot dot:
                WriteXY(writer, "x1", dot.At.X, "y1", dot.At.Y);
                break;
            case BoardLine line:
                WriteXY(writer, "x1", line.From.X, "y1", line.From.Y);
                WriteXY(writer, "x2", line.To.X, "y2", line.To.Y);
                break;
            case BoardCircle circle:
                WriteXY(writer, "x1", circle.Center.X, "y1", circle.Center.Y);
                writer.WriteNumber("r", circle.Radius);
                break;
            case BoardRect rect:
                WriteXY(writer, "x1", rect.Area.X, "y1", rect.Area.Y);
                WriteXY(writer, "x2", rect.Area.Right, "y2", rect.Area.Bottom);
                if (rect.Radius > 0)
                {
                    writer.WriteNumber("radius", rect.Radius);
                }
                if (rect.Label.Length > 0)
                {
                    writer.WriteString("label", rect.Label);
                }
                break;
            case BoardPolygon polygon:
                writer.WriteStartArray("points");
                foreach (BoardPoint point in polygon.Points)
                {
                    writer.WriteStartArray();
                    writer.WriteNumberValue(point.X);
                    writer.WriteNumberValue(point.Y);
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();
                if (polygon.Label.Length > 0)
                {
                    writer.WriteString("label", polygon.Label);
                }
                break;
            case BoardText text:
                WriteXY(writer, "x1", text.At.X, "y1", text.At.Y);
                writer.WriteString("text", text.Text);
                writer.WriteNumber("size", text.Size);
                writer.WriteString("align", text.Align);
                break;
            case BoardNote note:
                WriteXY(writer, "x1", note.Area.X, "y1", note.Area.Y);
                WriteXY(writer, "x2", note.Area.Right, "y2", note.Area.Bottom);
                writer.WriteString("text", note.Text);
                break;
            case BoardImage image:
                WriteXY(writer, "x1", image.Area.X, "y1", image.Area.Y);
                WriteXY(writer, "x2", image.Area.Right, "y2", image.Area.Bottom);
                writer.WriteString("src", image.Source);
                if (image.Credit.Length > 0)
                {
                    writer.WriteString("credit", image.Credit);
                }
                break;
            case BoardPlot plot:
                WriteXY(writer, "x1", plot.Area.X, "y1", plot.Area.Y);
                WriteXY(writer, "x2", plot.Area.Right, "y2", plot.Area.Bottom);
                writer.WriteString("expression", plot.Expression);
                writer.WriteNumber("from", plot.From);
                writer.WriteNumber("to", plot.To);
                break;
            case BoardAngle angle:
                WriteXY(writer, "x1", angle.Vertex.X, "y1", angle.Vertex.Y);
                WriteXY(writer, "x2", angle.ArmA.X, "y2", angle.ArmA.Y);
                WriteXY(writer, "x3", angle.ArmB.X, "y3", angle.ArmB.Y);
                break;
        }
    }

    private static void WriteXY(Utf8JsonWriter writer, string xName, double x, string yName, double y)
    {
        writer.WriteNumber(xName, Math.Round(x, 2));
        writer.WriteNumber(yName, Math.Round(y, 2));
    }

    /// <summary>Relit un fichier <c>.board</c>. Renvoie null si le JSON est illisible.</summary>
    public static BoardDocument? Read(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return Read(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Relit un objet qui porte <c>shapes</c>, <c>steps</c> et <c>ink</c>.</summary>
    public static BoardDocument Read(JsonElement root)
    {
        var shapes = new List<BoardShape>();
        if (root.TryGetProperty("shapes", out JsonElement shapeList) &&
            shapeList.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement item in shapeList.EnumerateArray())
            {
                BoardShape? shape = ReadShape(item, index++);
                if (shape is not null)
                {
                    shapes.Add(shape);
                }
            }
        }

        var steps = new List<BoardStep>();
        if (root.TryGetProperty("steps", out JsonElement stepList) &&
            stepList.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in stepList.EnumerateArray())
            {
                steps.Add(new BoardStep(
                    Text(item, "say") ?? Text(item, "dit") ?? "",
                    Strings(item, "show") ?? Strings(item, "montre") ?? [],
                    Strings(item, "erase") ?? Strings(item, "efface") ?? [],
                    Strings(item, "focus") ?? Strings(item, "focus") ?? []));
            }
        }
        if (steps.Count == 0 && shapes.Count > 0)
        {
            steps.Add(new BoardStep("", shapes.Select(shape => shape.Id).ToList(), [], []));
        }

        var ink = new List<BoardStroke>();
        if (root.TryGetProperty("ink", out JsonElement inkList) && inkList.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in inkList.EnumerateArray())
            {
                List<BoardPoint>? points = Points(item, "points");
                if (points is { Count: > 1 })
                {
                    ink.Add(new BoardStroke(points, Text(item, "color") ?? "encre",
                        Number(item, "width") ?? 3, Bool(item, "highlight")));
                }
            }
        }

        return new BoardDocument
        {
            Title = Text(root, "title") ?? Text(root, "titre") ?? "Tableau",
            Subject = Text(root, "subject") ?? "",
            Shapes = shapes,
            Steps = steps,
            Ink = ink,
            Updated = DateTimeOffset.TryParse(Text(root, "updated"), CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTimeOffset updated) ? updated : DateTimeOffset.Now,
        };
    }

    /// <summary>
    /// Une forme depuis son JSON. C'est le seul lecteur de formes du
    /// programme : le fichier <c>.board</c> et le JSON de l'outil y passent
    /// tous les deux (voir <see cref="BoardBuilder"/>).
    /// </summary>
    internal static BoardShape? ReadShape(JsonElement item, int index)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        string kind = (Text(item, "kind") ?? Text(item, "type") ?? "texte").Trim().ToLowerInvariant();
        string id = Text(item, "id") ?? "";
        if (id.Length == 0)
        {
            id = kind + index.ToString(CultureInfo.InvariantCulture);
        }
        var style = new BoardStyle(
            Text(item, "color") ?? Text(item, "couleur") ?? "encre",
            Number(item, "width") ?? Number(item, "largeur") ?? 2.6,
            Bool(item, "dashed"),
            Bool(item, "filled"));

        double x1 = Number(item, "x1") ?? 0;
        double y1 = Number(item, "y1") ?? 0;
        double x2 = Number(item, "x2") ?? 0;
        double y2 = Number(item, "y2") ?? 0;
        double x3 = Number(item, "x3") ?? 0;
        double y3 = Number(item, "y3") ?? 0;

        BoardShape shape;
        switch (kind)
        {
            case "point":
                shape = new BoardDot { At = new BoardPoint(x1, y1) };
                break;
            case "segment":
            case "droite":
            case "fleche":
            case "flèche":
                shape = new BoardLine
                {
                    From = new BoardPoint(x1, y1),
                    To = new BoardPoint(x2, y2),
                    Arrow = kind is "fleche" or "flèche",
                    Infinite = kind == "droite",
                };
                break;
            case "cercle":
                shape = new BoardCircle
                {
                    Center = new BoardPoint(x1, y1),
                    Radius = Math.Max(4, Number(item, "r") ?? Number(item, "radius") ?? 60),
                };
                break;
            case "rectangle":
                shape = new BoardRect
                {
                    Area = Box(x1, y1, x2, y2, item),
                    Radius = Number(item, "radius") ?? 0,
                    Label = Text(item, "label") ?? "",
                };
                break;
            case "polygone":
            case "aire":
                shape = new BoardPolygon
                {
                    Points = Points(item, "points") ?? [],
                    Label = Text(item, "label") ?? "",
                };
                break;
            case "note":
                shape = new BoardNote { Area = Box(x1, y1, x2, y2, item), Text = Text(item, "text") ?? Text(item, "texte") ?? "" };
                break;
            case "image":
                shape = new BoardImage
                {
                    Area = Box(x1, y1, x2, y2, item),
                    Source = Text(item, "src") ?? Text(item, "source") ?? "",
                    Credit = Text(item, "credit") ?? "",
                };
                break;
            case "courbe":
                shape = new BoardPlot
                {
                    Area = Box(x1, y1, x2, y2, item),
                    Expression = Text(item, "expression") ?? "",
                    From = Number(item, "from") ?? -5,
                    To = Number(item, "to") ?? 5,
                };
                break;
            case "angle":
                shape = new BoardAngle
                {
                    Vertex = new BoardPoint(x1, y1),
                    ArmA = new BoardPoint(x2, y2),
                    ArmB = new BoardPoint(x3, y3),
                };
                break;
            default:
                shape = new BoardText
                {
                    At = new BoardPoint(x1, y1),
                    Text = Text(item, "text") ?? Text(item, "texte") ?? "",
                    Size = Math.Clamp(Number(item, "size") ?? Number(item, "taille") ?? 22, 9, 96),
                    Align = Text(item, "align") ?? "gauche",
                };
                break;
        }

        return shape with { Id = id, Style = style };
    }

    /// <summary>Une boîte depuis deux coins ; une taille explicite est acceptée en secours.</summary>
    private static BoardBox Box(double x1, double y1, double x2, double y2, JsonElement item)
    {
        double width = Math.Abs(x2 - x1);
        double height = Math.Abs(y2 - y1);
        if (width < 1 && Number(item, "w") is { } w)
        {
            width = w;
        }
        if (height < 1 && Number(item, "h") is { } h)
        {
            height = h;
        }
        if (width < 1)
        {
            width = 200;
        }
        if (height < 1)
        {
            height = 90;
        }
        return new BoardBox(Math.Min(x1, x1 + width), Math.Min(y1, y1 + height), width, height);
    }

    private static List<BoardPoint>? Points(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        var points = new List<BoardPoint>();
        foreach (JsonElement entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Array)
            {
                continue;
            }
            JsonElement.ArrayEnumerator values = entry.EnumerateArray();
            if (!values.MoveNext())
            {
                continue;
            }
            double x = values.Current.ValueKind == JsonValueKind.Number ? values.Current.GetDouble() : 0;
            if (!values.MoveNext())
            {
                continue;
            }
            double y = values.Current.ValueKind == JsonValueKind.Number ? values.Current.GetDouble() : 0;
            points.Add(new BoardPoint(x, y));
        }
        return points;
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    private static bool Bool(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    private static List<string>? Strings(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        var values = new List<string>();
        foreach (JsonElement entry in list.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String && entry.GetString() is { Length: > 0 } text)
            {
                values.Add(text);
            }
        }
        return values;
    }
}
