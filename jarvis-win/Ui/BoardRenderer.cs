using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le dessin du tableau : une fonction pure qui peint un document à un instant
/// donné. Aucun état, aucun minuteur, aucune souris — la fenêtre décide de ce
/// qui est affiché, le renderer ne fait que le peindre.
/// </summary>
public static class BoardRenderer
{
    public const double CanvasWidth = BoardValidator.CanvasWidth;

    public const double CanvasHeight = BoardValidator.CanvasHeight;

    /// <summary>Inter, la police du texte de l'application (embarquée, OFL).</summary>
    private static readonly FontFamily UiFamily =
        new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Inter");

    // Les formules gardent Cambria Math : Inter n'a pas les glyphes
    // mathématiques (racines, fractions, lettres grecques) qu'elles utilisent.
    private static readonly Typeface MathType =
        new(new FontFamily("Cambria Math"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static readonly Typeface UiType =
        new(UiFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static readonly Typeface NoteType =
        new(UiFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static readonly Dictionary<string, Color> Palette = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bleu"] = Color.FromRgb(0x2A, 0x6B, 0xFF),
        ["vert"] = Color.FromRgb(0x1F, 0xA8, 0x8C),
        ["orange"] = Color.FromRgb(0xE0, 0x8A, 0x2E),
        ["violet"] = Color.FromRgb(0x8A, 0x5C, 0xE8),
        ["rouge"] = Color.FromRgb(0xD6, 0x45, 0x45),
        ["gris"] = Color.FromRgb(0x6B, 0x72, 0x80),
        ["encre"] = BoardTheme.Ink,
    };

    /// <summary>La couleur d'un nom de la palette, « encre » par défaut.</summary>
    private static Color ColorOf(string name) =>
        Palette.TryGetValue(name ?? "", out Color color) ? color : Palette["encre"];

    /// <summary>
    /// Peint l'état du tableau. <paramref name="shown"/> contient les
    /// identifiants visibles ; ceux de l'étape en cours reçoivent
    /// <paramref name="reveal"/> en opacité, ce qui donne l'apparition
    /// progressive sans rejouer la géométrie.
    /// </summary>
    public static void Paint(DrawingContext dc, BoardDocument document, IEnumerable<string> shown,
        double reveal, string? focus, double pulse, BoardStroke? liveStroke, string? selected)
    {
        var visible = new HashSet<string>(shown, StringComparer.Ordinal);
        var fading = new HashSet<string>(StringComparer.Ordinal);

        foreach (BoardShape shape in document.Shapes)
        {
            if (!visible.Contains(shape.Id))
            {
                continue;
            }
            double alpha = 1;
            if (pulse > 0 && shape.Id == focus)
            {
                alpha = 1;
            }
            dc.PushOpacity(alpha);
            DrawShape(dc, shape, highlight: shape.Id == selected);
            dc.Pop();
        }

        // Le halo de l'élément dont Jarvis parle.
        if (pulse > 0 && focus is { Length: > 0 } && document.Find(focus) is { } spot)
        {
            double radius = Math.Max(spot.Bounds.Width, spot.Bounds.Height) / 2 + 18;
            var center = new Point(spot.Bounds.CenterX, spot.Bounds.CenterY);
            var halo = new SolidColorBrush(Color.FromRgb(0x2A, 0x6B, 0xFF))
            {
                Opacity = 0.10 + 0.10 * pulse,
            };
            Freeze(halo);
            dc.DrawEllipse(halo, null, center, radius * (0.9 + 0.1 * pulse), radius * (0.9 + 0.1 * pulse));
        }

        foreach (BoardStroke stroke in document.Ink)
        {
            DrawStroke(dc, stroke);
        }
        if (liveStroke is not null)
        {
            DrawStroke(dc, liveStroke);
        }
    }

    private static void DrawStroke(DrawingContext dc, BoardStroke stroke)
    {
        if (stroke.Points.Count < 2)
        {
            return;
        }
        var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(ToPoint(stroke.Points[0]), false, false);
            for (int index = 1; index < stroke.Points.Count; index++)
            {
                context.LineTo(ToPoint(stroke.Points[index]), true, false);
            }
        }
        geometry.Freeze();
        var color = ColorOf(stroke.Color);
        var brush = new SolidColorBrush(stroke.Highlight
            ? Color.FromArgb(0x66, color.R, color.G, color.B)
            : color);
        Freeze(brush);
        var pen = new Pen(brush, Math.Max(1, stroke.Width))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        Freeze(pen);
        dc.DrawGeometry(null, pen, geometry);
    }

    private static void DrawShape(DrawingContext dc, BoardShape shape, bool highlight)
    {
        var color = ColorOf(shape.Style.Color);
        double width = Math.Max(0.8, shape.Style.Width);
        var pen = new Pen(new SolidColorBrush(color), width);
        if (shape.Style.Dashed)
        {
            pen.DashStyle = new DashStyle([5, 3], 0);
        }
        Freeze(pen);

        switch (shape)
        {
            case BoardDot dot:
                dc.DrawEllipse(new SolidColorBrush(color), null, ToPoint(dot.At), 4, 4);
                break;

            case BoardLine line:
                DrawLine(dc, line, pen);
                break;

            case BoardCircle circle:
                dc.DrawEllipse(shape.Style.Filled ? Wash(color, 40) : null, pen,
                    ToPoint(circle.Center), circle.Radius, circle.Radius);
                break;

            case BoardRect rect:
                DrawRect(dc, rect, pen, color);
                break;

            case BoardPolygon polygon:
                DrawPolygon(dc, polygon, pen, color);
                break;

            case BoardText text:
                DrawText(dc, text.Text, text.At, text.Size, ColorOf(text.Style.Color),
                    text.Align, maxWidth: 0, bold: true);
                break;

            case BoardNote note:
                DrawNote(dc, note, pen, color);
                break;

            case BoardImage image:
                DrawImage(dc, image, pen);
                break;

            case BoardPlot plot:
                DrawPlot(dc, plot, pen, color);
                break;

            case BoardAngle angle:
                DrawAngle(dc, angle, pen, color);
                break;
        }

        if (highlight)
        {
            BoardBox box = shape.Bounds.Grow(6);
            var marker = new Pen(new SolidColorBrush(Color.FromRgb(0x2A, 0x6B, 0xFF)), 1) { DashStyle = DashStyles.Dot };
            Freeze(marker);
            dc.DrawRoundedRectangle(null, marker,
                new Rect(box.X, box.Y, box.Width, box.Height), 6, 6);
        }
    }

    private static void DrawLine(DrawingContext dc, BoardLine line, Pen pen)
    {
        Point from = ToPoint(line.From);
        Point to = ToPoint(line.To);

        if (line.Infinite)
        {
            (from, to) = Extend(from, to);
        }
        dc.DrawLine(pen, from, to);

        if (line.Arrow)
        {
            Vector direction = from - to;
            if (direction.Length < 0.1)
            {
                return;
            }
            direction.Normalize();
            double size = 12 + pen.Thickness * 2;
            Vector side = new(-direction.Y, direction.X);
            var head = new StreamGeometry();
            using (StreamGeometryContext context = head.Open())
            {
                context.BeginFigure(to, true, true);
                context.LineTo(to + direction * size + side * size * 0.45, true, false);
                context.LineTo(to + direction * size - side * size * 0.45, true, false);
            }
            head.Freeze();
            dc.DrawGeometry(pen.Brush, null, head);
        }
    }

    /// <summary>Prolonge un segment jusqu'aux bords de la zone de dessin.</summary>
    private static (Point From, Point To) Extend(Point from, Point to)
    {
        Vector direction = to - from;
        if (direction.Length < 0.1)
        {
            return (from, to);
        }
        direction.Normalize();
        double scale = 4000;
        return (from - direction * scale, to + direction * scale);
    }

    private static void DrawRect(DrawingContext dc, BoardRect rect, Pen pen, Color color)
    {
        var area = new Rect(rect.Area.X, rect.Area.Y, rect.Area.Width, rect.Area.Height);
        dc.DrawRoundedRectangle(rect.Style.Filled ? Wash(color, 40) : null, pen, area,
            rect.Radius, rect.Radius);
        if (rect.Label.Length > 0)
        {
            DrawCentered(dc, rect.Label, rect.Area, 22, color);
        }
    }

    private static void DrawPolygon(DrawingContext dc, BoardPolygon polygon, Pen pen, Color color)
    {
        if (polygon.Points.Count < 2)
        {
            return;
        }
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(ToPoint(polygon.Points[0]), polygon.Style.Filled, true);
            for (int index = 1; index < polygon.Points.Count; index++)
            {
                context.LineTo(ToPoint(polygon.Points[index]), true, false);
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(polygon.Style.Filled ? Wash(color, 46) : null, pen, geometry);
        if (polygon.Label.Length > 0)
        {
            DrawCentered(dc, polygon.Label, polygon.Bounds, 22, color);
        }
    }

    private static void DrawNote(DrawingContext dc, BoardNote note, Pen pen, Color color)
    {
        var area = new Rect(note.Area.X, note.Area.Y, note.Area.Width, note.Area.Height);
        var wash = new SolidColorBrush(color) { Opacity = 0.10 };
        Freeze(wash);
        var border = new Pen(new SolidColorBrush(color) { Opacity = 0.45 }, 1.4);
        Freeze(border);
        dc.DrawRoundedRectangle(wash, border, area, 8, 8);

        double padding = 12;
        double size = 17;
        List<string> lines = [];
        while (size > 11 && Lines(note.Text, size, area.Width - padding * 2, out lines) > area.Height - padding * 2)
        {
            size -= 1;
        }
        double y = area.Y + padding;
        foreach (string line in lines)
        {
            var text = Text(line, size, color, NoteType);
            dc.DrawText(text, new Point(area.X + padding, y));
            y += text.Height * 0.95;
            if (y > area.Bottom - padding)
            {
                break;
            }
        }
    }

    private static void DrawImage(DrawingContext dc, BoardImage image, Pen pen)
    {
        var area = new Rect(image.Area.X, image.Area.Y, image.Area.Width, image.Area.Height);
        BitmapSource? bitmap = BoardImages.Get(image.Source);
        if (bitmap is not null)
        {
            dc.DrawImage(bitmap, area);
        }
        else
        {
            var wash = new SolidColorBrush(Color.FromRgb(0xF2, 0xF4, 0xF8));
            Freeze(wash);
            dc.DrawRectangle(wash, pen, area);
            DrawCentered(dc, "image", image.Area, 14, Color.FromRgb(0x6B, 0x72, 0x80));
        }
        if (image.Credit.Length > 0)
        {
            FormattedText credit = Text(image.Credit, 10, Color.FromRgb(0x6B, 0x72, 0x80), NoteType);
            dc.DrawText(credit, new Point(area.Right - credit.Width - 4, area.Bottom - credit.Height - 2));
        }
    }

    private static void DrawPlot(DrawingContext dc, BoardPlot plot, Pen pen, Color color)
    {
        var area = new Rect(plot.Area.X, plot.Area.Y, plot.Area.Width, plot.Area.Height);
        var grid = new Pen(new SolidColorBrush(BoardTheme.Line), 1);
        Freeze(grid);

        // Les valeurs de la fonction sur tout l'intervalle, pour l'échelle verticale.
        Func<double, double> function;
        try
        {
            function = MathEval.Compile(plot.Expression);
        }
        catch (FormatException)
        {
            DrawCentered(dc, plot.Expression, plot.Area, 14, color);
            return;
        }

        int samples = 240;
        var values = new double[samples + 1];
        double min = double.MaxValue;
        double max = double.MinValue;
        for (int index = 0; index <= samples; index++)
        {
            double x = plot.From + (plot.To - plot.From) * index / samples;
            double y = function(x);
            values[index] = y;
            if (double.IsFinite(y) && Math.Abs(y) < 1e6)
            {
                min = Math.Min(min, y);
                max = Math.Max(max, y);
            }
        }
        if (min > max)
        {
            return;
        }
        double span = Math.Max(0.5, max - min);
        min -= span * 0.1;
        max += span * 0.1;
        span = max - min;

        Point Map(double x, double y) => new(
            area.X + (x - plot.From) / Math.Max(1e-9, plot.To - plot.From) * area.Width,
            area.Bottom - (y - min) / span * area.Height);

        // Axes et repères.
        if (min <= 0 && max >= 0)
        {
            double axis = Map(plot.From, 0).Y;
            dc.DrawLine(grid, new Point(area.X, axis), new Point(area.Right, axis));
        }
        if (plot.From <= 0 && plot.To >= 0)
        {
            double axis = Map(0, min).X;
            dc.DrawLine(grid, new Point(axis, area.Y), new Point(axis, area.Bottom));
        }

        var curve = new StreamGeometry();
        using (StreamGeometryContext context = curve.Open())
        {
            bool started = false;
            for (int index = 0; index <= samples; index++)
            {
                double y = values[index];
                Point point = Map(plot.From + (plot.To - plot.From) * index / samples, y);
                if (!double.IsFinite(y) || point.Y < area.Y - area.Height || point.Y > area.Bottom + area.Height)
                {
                    started = false;
                    continue;
                }
                if (!started)
                {
                    context.BeginFigure(point, false, false);
                    started = true;
                }
                else
                {
                    context.LineTo(point, true, false);
                }
            }
        }
        curve.Freeze();
        dc.PushClip(new RectangleGeometry(area));
        dc.DrawGeometry(null, pen, curve);
        dc.Pop();
    }

    private static void DrawAngle(DrawingContext dc, BoardAngle angle, Pen pen, Color color)
    {
        Point vertex = ToPoint(angle.Vertex);
        Point armA = ToPoint(angle.ArmA);
        Point armB = ToPoint(angle.ArmB);
        double radius = Math.Min((armA - vertex).Length, (armB - vertex).Length) * 0.35;
        if (radius < 8)
        {
            radius = Math.Max(10, radius);
        }

        double start = Math.Atan2(armA.Y - vertex.Y, armA.X - vertex.X) * 180 / Math.PI;
        double end = Math.Atan2(armB.Y - vertex.Y, armB.X - vertex.X) * 180 / Math.PI;
        double sweep = end - start;
        while (sweep <= -180) sweep += 360;
        while (sweep > 180) sweep -= 360;

        var arc = new StreamGeometry();
        using (StreamGeometryContext context = arc.Open())
        {
            Point from = new(vertex.X + radius * Math.Cos(start * Math.PI / 180),
                vertex.Y + radius * Math.Sin(start * Math.PI / 180));
            Point to = new(vertex.X + radius * Math.Cos((start + sweep) * Math.PI / 180),
                vertex.Y + radius * Math.Sin((start + sweep) * Math.PI / 180));
            context.BeginFigure(from, false, false);
            context.ArcTo(to, new Size(radius, radius), 0, Math.Abs(sweep) > 180,
                sweep >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, pen, arc);
    }

    private static void DrawCentered(DrawingContext dc, string value, BoardBox box, double size, Color color)
    {
        FormattedText text = Text(Pretty(value), size, color, MathType);
        dc.DrawText(text, new Point(box.CenterX - text.Width / 2, box.CenterY - text.Height / 2));
    }

    private static void DrawText(DrawingContext dc, string value, BoardPoint at, double size,
        Color color, string align, double maxWidth, bool bold)
    {
        FormattedText text = Text(Pretty(value), size, color, bold ? UiType : NoteType);
        double x = align switch
        {
            "centre" or "center" => at.X - text.Width / 2,
            "droite" or "right" => at.X - text.Width,
            _ => at.X,
        };
        if (maxWidth > 0)
        {
            text.MaxTextWidth = maxWidth;
            text.MaxTextHeight = size * 8;
        }
        dc.DrawText(text, new Point(x, at.Y - text.Height * 0.78));
    }

    /// <summary>« a^2 » devient « a² » : plus lisible sur un tableau.</summary>
    private static string Pretty(string value) => value
        .Replace("^2", "²", StringComparison.Ordinal)
        .Replace("^3", "³", StringComparison.Ordinal);

    /// <summary>Coupe un texte en lignes qui tiennent dans la largeur donnée.</summary>
    private static double Lines(string value, double size, double width, out List<string> lines)
    {
        lines = [];
        var current = new System.Text.StringBuilder();
        double total = 0;
        foreach (string word in (value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string attempt = current.Length == 0 ? word : current + " " + word;
            if (Measure(attempt, size) > width && current.Length > 0)
            {
                lines.Add(current.ToString());
                total += 1;
                current.Clear();
                current.Append(word);
            }
            else
            {
                current.Clear();
                current.Append(attempt);
            }
        }
        if (current.Length > 0)
        {
            lines.Add(current.ToString());
            total += 1;
        }
        return total * size * 1.32;
    }

    private static double Measure(string value, double size) =>
        Text(value, size, Colors.Black, NoteType).WidthIncludingTrailingWhitespace;

    private static FormattedText Text(string value, double size, Color color, Typeface type) =>
        new(value ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, type, size,
            new SolidColorBrush(color), 1.0);

    private static Point ToPoint(BoardPoint point) => new(point.X, point.Y);

    private static SolidColorBrush Wash(Color color, byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        Freeze(brush);
        return brush;
    }

    private static void Freeze(Freezable value)
    {
        if (value.CanFreeze)
        {
            value.Freeze();
        }
    }
}

/// <summary>
/// Le cache des images du tableau : un téléchargement par adresse, en tâche de
/// fond, et l'image apparaît quand elle est prête. Un échec n'est jamais retenté.
/// </summary>
public static class BoardImages
{
    private static readonly Dictionary<string, BitmapSource> Ready = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Failed = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Loading = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Redemande un rendu dès qu'une nouvelle image arrive.</summary>
    public static event Action? Loaded;

    /// <summary>L'image, si elle est déjà en mémoire ; sinon elle se charge.</summary>
    public static BitmapSource? Get(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }
        if (Ready.TryGetValue(source, out BitmapSource? cached))
        {
            return cached;
        }
        if (Failed.Contains(source) || !Loading.Add(source))
        {
            return null;
        }
        _ = Fetch(source);
        return null;
    }

    private static async Task Fetch(string source)
    {
        try
        {
            byte[] bytes;
            if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                bytes = await Http.GetByteArrayAsync(source);
            }
            else if (File.Exists(source))
            {
                bytes = await File.ReadAllBytesAsync(source);
            }
            else
            {
                Failed.Add(source);
                return;
            }
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.DecodePixelWidth = 900;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            Ready[source] = bitmap;
            Loaded?.Invoke();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or NotSupportedException or ArgumentException)
        {
            Failed.Add(source);
        }
        finally
        {
            Loading.Remove(source);
        }
    }
}
