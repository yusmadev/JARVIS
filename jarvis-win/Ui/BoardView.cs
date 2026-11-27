using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le tableau : une surface blanche sur laquelle Jarvis construit une figure
/// élément par élément, au rythme de ce qu'il dit. Chaque étape de la scène
/// apparaît quand sa phrase est prononcée ; le crayon suit le trait en cours.
/// </summary>
public sealed class BoardView : FrameworkElement
{
    private const double CanvasWidth = 1000;
    private const double CanvasHeight = 600;

    private static readonly FontFamily MathFace = new("Cambria Math");
    private static readonly Typeface MathType =
        new(MathFace, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static readonly Typeface UiType =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static readonly Typeface NoteType =
        new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0x1B, 0x23, 0x33));

    private static readonly Dictionary<string, Color> Palette = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bleu"] = Color.FromRgb(0x2A, 0x6B, 0xFF),
        ["vert"] = Color.FromRgb(0x1F, 0xA8, 0x8C),
        ["orange"] = Color.FromRgb(0xE0, 0x8A, 0x2E),
        ["violet"] = Color.FromRgb(0x8A, 0x5C, 0xE8),
        ["rouge"] = Color.FromRgb(0xD6, 0x45, 0x45),
        ["gris"] = Color.FromRgb(0x6B, 0x72, 0x80),
        ["encre"] = Color.FromRgb(0x1B, 0x23, 0x33),
    };

    private BoardScene? _scene;
    private int _step;
    private double _reveal = 1;
    private double _pulse;
    private Point? _pen;
    private string _penId = "";
    private readonly Dictionary<string, Vector> _moves = new(StringComparer.Ordinal);
    private BoardElement? _drag;
    private Point _dragStart;
    private Vector _dragOrigin;
    private bool _moveMode;
    private double _scale = 1;
    private double _left;
    private double _top;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly Dictionary<string, Task<BitmapSource?>> ImageTasks =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>En mode déplacement, l'élève peut faire glisser notes, textes et formes.</summary>
    public event Action<string, Vector>? ElementMoved;

    internal IReadOnlyDictionary<string, Vector> Moves => _moves;

    public bool MoveMode
    {
        get => _moveMode;
        set
        {
            _moveMode = value;
            Cursor = value ? Cursors.SizeAll : Cursors.Arrow;
            if (!value)
            {
                _drag = null;
            }
        }
    }

    public BoardScene? Scene
    {
        get => _scene;
        set
        {
            _scene = value;
            _step = 0;
            _reveal = 1;
            InvalidateVisual();
        }
    }

    /// <summary>Étape en cours : les éléments de cette étape se dessinent.</summary>
    public int Step
    {
        get => _step;
        set
        {
            _step = Math.Max(0, value);
            _reveal = 0;
            InvalidateVisual();
        }
    }

    /// <summary>Avancement du tracé de l'étape courante, de 0 à 1.</summary>
    public double Reveal
    {
        get => _reveal;
        set
        {
            _reveal = Math.Clamp(value, 0, 1);
            InvalidateVisual();
        }
    }

    /// <summary>Battement du halo qui désigne l'élément dont Jarvis parle.</summary>
    public double Pulse
    {
        get => _pulse;
        set
        {
            _pulse = value;
            MovePen();
            InvalidateVisual();
        }
    }

    /// <summary>Pose la boule directement sur l'élément courant (capture, fin de lecture).</summary>
    public void SnapPen()
    {
        _pen = null;
        _penId = "";
        MovePen();
        InvalidateVisual();
    }

    /// <summary>
    /// Le crayon se déplace au lieu de sauter : quand l'étape désigne un autre
    /// élément, il glisse vers lui à chaque battement, comme une main qui suit
    /// l'explication.
    /// </summary>
    private void MovePen()
    {
        BoardElement? target = Focused();
        if (target is null)
        {
            _pen = null;
            _penId = "";
            return;
        }
        Point anchor = AnchorOf(target);
        if (_pen is null || _penId != target.Id)
        {
            // Premier point de l'étape : on part de l'endroit précédent, ou
            // directement sur place s'il n'y en a pas.
            _pen ??= anchor;
            _penId = target.Id;
        }
        _pen = Lerp(_pen.Value, anchor, 0.3);
    }

    public int StepCount => _scene?.Steps.Count ?? 0;

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 80 || height < 80)
        {
            return;
        }
        DrawDots(dc, width, height);
        if (_scene is null)
        {
            return;
        }

        double scale = Math.Min((width - 90) / CanvasWidth, (height - 90) / CanvasHeight);
        scale = Math.Max(scale, 0.2);
        double left = (width - CanvasWidth * scale) / 2;
        double top = (height - CanvasHeight * scale) / 2;
        _scale = scale;
        _left = left;
        _top = top;
        dc.PushTransform(new TranslateTransform(left, top));
        dc.PushTransform(new ScaleTransform(scale, scale));

        double pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ordered = _scene.Elements
            .Select((element, index) => (element, index, appear: AppearAt(element.Id)))
            .OrderBy(item => item.appear)
            .ThenBy(item => item.index);

        var focused = Focused();
        foreach ((BoardElement element, int _, int appear) in ordered)
        {
            if (appear > _step)
            {
                continue;
            }
            if (ErasedAt(element.Id) is int erased && _step >= erased && erased > 0)
            {
                continue;
            }
            double fraction = appear < _step ? 1 : _reveal;
            bool moved = _moves.TryGetValue(element.Id, out Vector shift);
            BoardElement drawn = element;
            if (!moved && element.Kind.ToLowerInvariant() is "segment" or "fleche")
            {
                // Un trait dont une extrémité touche un post-it déplacé suit le
                // post-it : sinon la carte mentale se détache de ses branches.
                Vector start = ConnectorShift(element.X1, element.Y1);
                Vector end = ConnectorShift(element.X2, element.Y2);
                if (start != default || end != default)
                {
                    drawn = element with
                    {
                        X1 = element.X1 + start.X,
                        Y1 = element.Y1 + start.Y,
                        X2 = element.X2 + end.X,
                        Y2 = element.Y2 + end.Y,
                    };
                }
            }
            if (moved)
            {
                dc.PushTransform(new TranslateTransform(shift.X, shift.Y));
            }
            DrawElement(dc, drawn, fraction, pixels, focused);
            if (moved)
            {
                dc.Pop();
            }
        }

        if (focused is not null)
        {
            DrawPointer(dc, focused, pixels);
        }
        dc.Pop();
        dc.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!_moveMode || _scene is null)
        {
            return;
        }
        Point point = ToCanvas(e.GetPosition(this));
        BoardElement? hit = Hit(point);
        if (hit is null)
        {
            return;
        }
        _drag = hit;
        _dragStart = point;
        _dragOrigin = _moves.TryGetValue(hit.Id, out Vector shift) ? shift : default;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }
        Vector delta = ToCanvas(e.GetPosition(this)) - _dragStart;
        _moves[_drag.Id] = _dragOrigin + delta;
        ElementMoved?.Invoke(_drag.Id, _moves[_drag.Id]);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_drag is null)
        {
            return;
        }
        _drag = null;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    private Vector ConnectorShift(double x, double y)
    {
        if (_scene is null)
        {
            return default;
        }
        var point = new Point(x, y);
        foreach ((string id, Vector shift) in _moves)
        {
            BoardElement? target = _scene.Elements.FirstOrDefault(element => element.Id == id);
            if (target is null || target.Kind.ToLowerInvariant() is not
                ("note" or "postit" or "texte" or "rectangle" or "image"))
            {
                continue;
            }
            if (Bounds(target, default) is Rect rect && rect.Contains(point))
            {
                return shift;
            }
        }
        return default;
    }

    /// <summary>Déplacement reçu d'une autre session de tableau partagé.</summary>
    public void ApplyMove(string id, Vector delta)
    {
        _moves[id] = delta;
        InvalidateVisual();
    }

    private Point ToCanvas(Point point) =>
        new((point.X - _left) / Math.Max(_scale, 0.01), (point.Y - _top) / Math.Max(_scale, 0.01));

    /// <summary>Élément sous le curseur, en coordonnées du canevas 1000 × 600.</summary>
    private BoardElement? Hit(Point point)
    {
        if (_scene is null)
        {
            return null;
        }
        for (int index = _scene.Elements.Count - 1; index >= 0; index--)
        {
            BoardElement element = _scene.Elements[index];
            Vector shift = _moves.TryGetValue(element.Id, out Vector moved) ? moved : default;
            Rect? bounds = Bounds(element, shift);
            if (bounds is Rect rect && rect.Contains(point))
            {
                return element;
            }
        }
        return null;
    }

    private static Rect? Bounds(BoardElement element, Vector shift)
    {
        string kind = element.Kind.ToLowerInvariant();
        if (kind is "note" or "postit" or "image" or "rectangle" or "cadre")
        {
            return new Rect(
                Math.Min(element.X1, element.X2) + shift.X,
                Math.Min(element.Y1, element.Y2) + shift.Y,
                Math.Max(1, Math.Abs(element.X2 - element.X1)),
                Math.Max(1, Math.Abs(element.Y2 - element.Y1)));
        }
        if ((kind is "carre" or "polygone" or "aire") && element.Points.Count > 0)
        {
            double left = element.Points.Min(point => point.X) + shift.X;
            double top = element.Points.Min(point => point.Y) + shift.Y;
            return new Rect(left, top,
                Math.Max(1, element.Points.Max(point => point.X) - element.Points.Min(point => point.X)),
                Math.Max(1, element.Points.Max(point => point.Y) - element.Points.Min(point => point.Y)));
        }
        if (kind is "texte")
        {
            double size = element.Width > 4 ? element.Width : 22;
            return new Rect(element.X1 + shift.X - 4, element.Y1 + shift.Y - 4,
                Math.Max(30, element.Text.Length * size * 0.58), size * 1.6);
        }
        if (kind is "cercle" or "ellipse")
        {
            double radius = Math.Max(8, element.Radius);
            return new Rect(element.X1 - radius + shift.X, element.Y1 - radius + shift.Y,
                radius * 2, radius * 2);
        }
        Point anchor = Anchor(element) + shift;
        return new Rect(anchor.X - 30, anchor.Y - 30, 60, 60);
    }

    private int AppearAt(string id)
    {
        if (_scene is null)
        {
            return 0;
        }
        for (int index = 0; index < _scene.Steps.Count; index++)
        {
            if (_scene.Steps[index].Show.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                return index;
            }
        }
        return 0;
    }

    private int? ErasedAt(string id)
    {
        if (_scene is null)
        {
            return null;
        }
        for (int index = 0; index < _scene.Steps.Count; index++)
        {
            if (_scene.Steps[index].Erase.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                return index;
            }
        }
        return null;
    }

    /// <summary>L'élément que l'étape en cours désigne (focus, sinon le premier montré).</summary>
    private BoardElement? Focused()
    {
        if (_scene is null || _step < 0 || _step >= _scene.Steps.Count)
        {
            return null;
        }
        BoardStep step = _scene.Steps[_step];
        // À défaut de focus, le crayon désigne le premier élément de l'étape :
        // il est ainsi présent à chaque phrase et glisse d'une étape à l'autre.
        string? id = step.Focus.FirstOrDefault() ?? step.Show.FirstOrDefault();
        if (id is null)
        {
            return null;
        }
        return _scene.Elements.FirstOrDefault(element =>
            element.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }

    private static void DrawDots(DrawingContext dc, double width, double height)
    {
        var brush = new SolidColorBrush(Color.FromArgb(26, 40, 60, 100));
        brush.Freeze();
        const double step = 28;
        for (double y = step; y < height; y += step)
        {
            for (double x = step; x < width; x += step)
            {
                dc.DrawEllipse(brush, null, new Point(x, y), 1.1, 1.1);
            }
        }
    }

    // ---------- Dessin d'un élément ----------

    private void DrawElement(DrawingContext dc, BoardElement element, double fraction,
        double pixels, BoardElement? focused)
    {
        Color accent = Palette.TryGetValue(element.Color, out Color named)
            ? named
            : Color.FromRgb(0x2A, 0x6B, 0xFF);
        var brush = new SolidColorBrush(accent);
        brush.Freeze();
        Brush stroke = element.Color.Equals("encre", StringComparison.OrdinalIgnoreCase)
            ? Ink
            : brush;

        bool selected = focused is not null &&
                        focused.Id.Equals(element.Id, StringComparison.OrdinalIgnoreCase);
        var pen = new Pen(stroke, element.Width + (selected ? 0.6 : 0))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();

        string kind = element.Kind.ToLowerInvariant();
        switch (kind)
        {
            case "point":
                DrawPoint(dc, element, stroke, fraction);
                break;
            case "segment":
            case "droite":
            case "ligne":
            case "fleche":
            case "flèche":
                DrawStroke(dc, element, pen, fraction, head: kind is "fleche" or "flèche");
                break;
            case "cercle":
            case "ellipse":
                DrawCircle(dc, element, pen, brush, fraction);
                break;
            case "rectangle":
            case "cadre":
                DrawRect(dc, element, pen, brush, fraction);
                break;
            case "note":
            case "postit":
                DrawNote(dc, element, fraction, pixels);
                break;
            case "image":
                DrawImage(dc, element, fraction, pixels);
                break;
            case "carre":
            case "polygone":
            case "aire":
                DrawPolygon(dc, element, pen, brush, fraction,
                    fill: element.Filled || kind == "aire", pixels);
                break;
            case "angle":
                DrawAngle(dc, element, pen, fraction);
                break;
            case "courbe":
                DrawCurve(dc, element, pen, fraction);
                break;
            default:
                DrawText(dc, element, pixels, fraction);
                break;
        }
    }

    private static void DrawPoint(DrawingContext dc, BoardElement element, Brush brush, double fraction)
    {
        double radius = 6 * Math.Clamp(fraction * 1.6, 0.2, 1);
        dc.DrawEllipse(brush, null, new Point(element.X1, element.Y1), radius, radius);
    }

    private static void DrawStroke(DrawingContext dc, BoardElement element, Pen pen, double fraction,
        bool head)
    {
        var start = new Point(element.X1, element.Y1);
        var end = new Point(element.X2, element.Y2);
        Point tip = Lerp(start, end, fraction);
        dc.DrawLine(pen, start, tip);
        if (!head || fraction < 0.98)
        {
            return;
        }
        double angle = Math.Atan2(end.Y - start.Y, end.X - start.X);
        const double size = 18;
        var left = new Point(end.X - size * Math.Cos(angle - 0.42), end.Y - size * Math.Sin(angle - 0.42));
        var right = new Point(end.X - size * Math.Cos(angle + 0.42), end.Y - size * Math.Sin(angle + 0.42));
        dc.DrawLine(pen, end, left);
        dc.DrawLine(pen, end, right);
    }

    private static void DrawCircle(DrawingContext dc, BoardElement element, Pen pen, Brush brush,
        double fraction)
    {
        var center = new Point(element.X1, element.Y1);
        double radius = Math.Max(6, element.Radius);
        if (element.Filled && fraction >= 0.98)
        {
            var fill = brush.Clone();
            fill.Opacity = 0.16;
            dc.DrawEllipse(fill, pen, center, radius, radius);
            return;
        }
        double sweep = 360 * fraction;
        dc.DrawGeometry(null, pen, Arc(center, radius, -90, sweep));
    }

    private static void DrawRect(DrawingContext dc, BoardElement element, Pen pen, Brush brush,
        double fraction)
    {
        double x = Math.Min(element.X1, element.X2);
        double y = Math.Min(element.Y1, element.Y2);
        double w = Math.Abs(element.X2 - element.X1);
        double h = Math.Abs(element.Y2 - element.Y1);
        var corners = new[]
        {
            new Point(x, y), new Point(x + w, y), new Point(x + w, y + h), new Point(x, y + h),
            new Point(x, y),
        };
        DrawPolyline(dc, corners, pen, fraction);
        if (element.Filled && fraction >= 0.98)
        {
            var fill = brush.Clone();
            fill.Opacity = 0.12;
            dc.DrawRectangle(fill, null, new Rect(x, y, w, h));
        }
    }

    private static void DrawPolygon(DrawingContext dc, BoardElement element, Pen pen, Brush brush,
        double fraction, bool fill, double pixels)
    {
        if (element.Points.Count < 3)
        {
            if (element.Points.Count == 2)
            {
                DrawPolyline(dc, element.Points.Select(p => new Point(p.X, p.Y)).ToArray(), pen, fraction);
            }
            return;
        }
        var points = element.Points.Select(p => new Point(p.X, p.Y)).ToList();
        points.Add(points[0]);
        DrawPolyline(dc, points, pen, fraction);
        if (fill && fraction >= 0.7)
        {
            var fillBrush = brush.Clone();
            fillBrush.Opacity = 0.14 * Math.Clamp((fraction - 0.7) / 0.3, 0, 1);
            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(points[0], true, true);
                foreach (Point point in points.Skip(1))
                {
                    context.LineTo(point, true, false);
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(fillBrush, null, geometry);
        }
        if (element.Label.Length > 0 && fraction >= 0.8)
        {
            double size = 26;
            double centerX = element.Points.Average(point => point.X);
            double centerY = element.Points.Average(point => point.Y);
            var measure = new FormattedText(element.Label, CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, MathType, size, Brushes.Black, pixels);
            DrawMath(dc, element.Label, centerX - measure.Width / 2, centerY - size * 0.55,
                size, Ink, pixels, 1);
        }
    }

    /// <summary>Une image, ajustée dans son cadre, avec son crédit en petit.</summary>
    private void DrawImage(DrawingContext dc, BoardElement element, double fraction, double pixels)
    {
        double x = Math.Min(element.X1, element.X2);
        double y = Math.Min(element.Y1, element.Y2);
        double width = Math.Abs(element.X2 - element.X1);
        double height = Math.Abs(element.Y2 - element.Y1);
        if (width < 20 || height < 20 || fraction <= 0)
        {
            return;
        }
        var frame = new Rect(x, y, width, height);
        BitmapSource? image = LoadImage(element.Source);
        if (image is null)
        {
            var placeholder = new SolidColorBrush(Color.FromArgb(18, 40, 60, 100));
            placeholder.Freeze();
            dc.DrawRoundedRectangle(placeholder, null, frame, 6, 6);
            DrawLine(dc, element.Source.Length == 0 ? "Image" : "Image en chargement…",
                x + 10, y + 10, 14, Brushes.Gray, pixels);
            return;
        }
        double ratio = Math.Min(width / image.PixelWidth, height / image.PixelHeight);
        double drawWidth = image.PixelWidth * ratio;
        double drawHeight = image.PixelHeight * ratio;
        var target = new Rect(x + (width - drawWidth) / 2, y + (height - drawHeight) / 2,
            drawWidth, drawHeight);
        dc.PushClip(new RectangleGeometry(frame, 6, 6));
        dc.DrawImage(image, target);
        dc.Pop();
        if (element.Credit.Length > 0)
        {
            DrawLine(dc, element.Credit, x, y + height + 5, 11, Brushes.Gray, pixels);
        }
    }

    /// <summary>Charge une image locale ou distante une seule fois, puis invalide le rendu.</summary>
    private BitmapSource? LoadImage(string source)
    {
        if (source.Length == 0)
        {
            return null;
        }
        Task<BitmapSource?> task;
        lock (ImageTasks)
        {
            if (ImageTasks.TryGetValue(source, out Task<BitmapSource?>? found))
            {
                task = found;
            }
            else
            {
                task = Fetch(source);
                ImageTasks[source] = task;
            }
        }
        if (task.IsCompletedSuccessfully)
        {
            return task.Result;
        }
        task.ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (IsLoaded)
            {
                InvalidateVisual();
            }
        })), TaskScheduler.Default);
        return null;
    }

    private static async Task<BitmapSource?> Fetch(string source)
    {
        try
        {
            byte[] bytes;
            if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                bytes = await Http.GetByteArrayAsync(source);
            }
            else
            {
                string path = source.Trim('"');
                if (!File.Exists(path))
                {
                    return null;
                }
                bytes = await File.ReadAllBytesAsync(path);
            }
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Un post-it : une carte colorée, légèrement inclinée par son ombre, avec
    /// le texte replié à l'intérieur. C'est la brique commune à toutes les
    /// matières : une idée, un acteur, une date, une définition, un mot de
    /// vocabulaire. Rien à voir avec une figure géométrique.
    /// </summary>
    private static void DrawNote(DrawingContext dc, BoardElement element, double fraction,
        double pixels)
    {
        double x = Math.Min(element.X1, element.X2);
        double y = Math.Min(element.Y1, element.Y2);
        double w = Math.Abs(element.X2 - element.X1);
        double h = Math.Abs(element.Y2 - element.Y1);
        if (w < 24 || h < 24 || fraction <= 0)
        {
            return;
        }
        double fade = Math.Clamp(fraction, 0, 1);
        Color accent = Palette.TryGetValue(element.Color, out Color named)
            ? named
            : Color.FromRgb(0xE0, 0x8A, 0x2E);

        var shadow = new SolidColorBrush(Color.FromArgb((byte)(34 * fade), 20, 30, 50));
        shadow.Freeze();
        dc.DrawRoundedRectangle(shadow, null, new Rect(x + 3, y + 4, w, h), 10, 10);

        var fill = new SolidColorBrush(Color.FromArgb((byte)(34 * fade), accent.R, accent.G, accent.B));
        fill.Freeze();
        var edge = new Pen(new SolidColorBrush(Color.FromArgb((byte)(150 * fade), accent.R, accent.G, accent.B)), 1.6);
        edge.Freeze();
        dc.DrawRoundedRectangle(fill, edge, new Rect(x, y, w, h), 10, 10);

        double size = element.Width > 4 ? element.Width : 16;
        size = Math.Clamp(size, 12, 24);
        var textBrush = new SolidColorBrush(Color.FromArgb((byte)(255 * fade), 0x1B, 0x23, 0x33));
        textBrush.Freeze();
        DrawWrapped(dc, element.Text, new Rect(x + 13, y + 11, w - 26, h - 22), size, textBrush, pixels);
    }

    /// <summary>Texte replié dans une boîte (notes, définitions, cartes mentales).</summary>
    private static void DrawWrapped(DrawingContext dc, string text, Rect box, double size,
        Brush brush, double pixels)
    {
        if (text.Length == 0 || box.Width < 20 || box.Height < size)
        {
            return;
        }
        double lineHeight = size * 1.35;
        double y = box.Y;
        foreach (string paragraph in text.Replace("\r", "").Split('\n'))
        {
            var line = new System.Text.StringBuilder();
            foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = line.Length == 0 ? word : line + " " + word;
                var measure = new FormattedText(candidate, CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, NoteType, size, brush, pixels);
                if (measure.WidthIncludingTrailingWhitespace > box.Width && line.Length > 0)
                {
                    if (y + size > box.Bottom)
                    {
                        return;
                    }
                    DrawLine(dc, line.ToString(), box.X, y, size, brush, pixels);
                    y += lineHeight;
                    line.Clear();
                    line.Append(word);
                }
                else
                {
                    line.Clear();
                    line.Append(candidate);
                }
            }
            if (line.Length == 0)
            {
                y += lineHeight;
                continue;
            }
            if (y + size > box.Bottom)
            {
                return;
            }
            DrawLine(dc, line.ToString(), box.X, y, size, brush, pixels);
            y += lineHeight;
        }
    }

    private static void DrawLine(DrawingContext dc, string text, double x, double y, double size,
        Brush brush, double pixels)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, NoteType, size, brush, pixels);
        dc.DrawText(formatted, new Point(x, y));
    }

    private static void DrawAngle(DrawingContext dc, BoardElement element, Pen pen, double fraction)
    {
        var vertex = new Point(element.X1, element.Y1);
        var a = new Point(element.X2, element.Y2);
        var b = new Point(element.X3, element.Y3);
        dc.DrawLine(pen, vertex, Lerp(vertex, a, fraction));
        dc.DrawLine(pen, vertex, Lerp(vertex, b, fraction));
        double start = Math.Atan2(a.Y - vertex.Y, a.X - vertex.X);
        double end = Math.Atan2(b.Y - vertex.Y, b.X - vertex.X);
        double sweep = end - start;
        while (sweep > Math.PI)
        {
            sweep -= 2 * Math.PI;
        }
        while (sweep < -Math.PI)
        {
            sweep += 2 * Math.PI;
        }
        double radius = 46;
        dc.DrawGeometry(null, pen,
            Arc(vertex, radius, start * 180 / Math.PI, sweep * 180 / Math.PI * fraction));
    }

    private static void DrawCurve(DrawingContext dc, BoardElement element, Pen pen, double fraction)
    {
        Func<double, double> function;
        try
        {
            function = MathEval.Compile(element.Expression);
        }
        catch (FormatException)
        {
            return;
        }
        double from = element.From;
        double to = element.To;
        if (to - from < 0.001)
        {
            from -= 5;
            to += 5;
        }
        const int count = 160;
        var raw = new List<Point>();
        double low = double.MaxValue;
        double high = double.MinValue;
        for (int index = 0; index < count; index++)
        {
            double x = from + (to - from) * index / (count - 1);
            double y = function(x);
            if (double.IsFinite(y))
            {
                low = Math.Min(low, y);
                high = Math.Max(high, y);
            }
        }
        if (low > high || high - low < 1)
        {
            low = -1;
            high = 1;
        }
        double pad = (high - low) * 0.12;
        low -= pad;
        high += pad;
        double boxX = Math.Min(element.X1, element.X2);
        double boxY = Math.Min(element.Y1, element.Y2);
        double boxW = Math.Abs(element.X2 - element.X1);
        double boxH = Math.Abs(element.Y2 - element.Y1);
        if (boxW < 40 || boxH < 40)
        {
            return;
        }
        double zeroY = boxY + boxH - (0 - low) / (high - low) * boxH;
        var axis = new Pen(new SolidColorBrush(Color.FromArgb(90, 20, 40, 80)), 1.2);
        if (zeroY >= boxY && zeroY <= boxY + boxH && fraction > 0)        {
            dc.DrawLine(axis, new Point(boxX, zeroY), new Point(boxX + boxW * fraction, zeroY));
        }
        for (int index = 0; index < count; index++)
        {
            double x = from + (to - from) * index / (count - 1);
            double y = function(x);
            if (!double.IsFinite(y))
            {
                continue;
            }
            double px = boxX + (x - from) / (to - from) * boxW;
            double py = boxY + boxH - (y - low) / (high - low) * boxH;
            raw.Add(new Point(px, py));
        }
        DrawPolyline(dc, raw, pen, fraction);
    }

    private static void DrawPolyline(DrawingContext dc, IReadOnlyList<Point> points, Pen pen,
        double fraction)
    {
        if (points.Count < 2)
        {
            return;
        }
        double length = 0;
        for (int index = 1; index < points.Count; index++)
        {
            length += Distance(points[index - 1], points[index]);
        }
        double target = length * Math.Clamp(fraction, 0, 1);
        if (target <= 0.01)
        {
            return;
        }
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(points[0], false, false);
            double done = 0;
            for (int index = 1; index < points.Count; index++)
            {
                double segment = Distance(points[index - 1], points[index]);
                if (done + segment <= target)
                {
                    context.LineTo(points[index], true, false);
                    done += segment;
                    continue;
                }
                double ratio = segment < 0.001 ? 0 : (target - done) / segment;
                context.LineTo(Lerp(points[index - 1], points[index], ratio), true, false);
                break;
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private void DrawText(DrawingContext dc, BoardElement element, double pixels, double fraction)
    {
        if (fraction <= 0 || element.Text.Length == 0)
        {
            return;
        }
        double size = element.Width > 4 ? element.Width : 22;
        Color accent = Palette.TryGetValue(element.Color, out Color named)
            ? named
            : Color.FromRgb(0x1B, 0x23, 0x33);
        var brush = new SolidColorBrush(accent) { Opacity = Math.Clamp(fraction, 0, 1) };
        brush.Freeze();
        double y = element.Y1 + (1 - Math.Clamp(fraction, 0, 1)) * 8;
        DrawMath(dc, element.Text, element.X1, y, size, brush, pixels, 1);
        if (size >= 28 && element.Text.Length <= 60)
        {
            var underline = new SolidColorBrush(Color.FromRgb(0x2A, 0x6B, 0xFF))
            {
                Opacity = Math.Clamp(fraction, 0, 1),
            };
            underline.Freeze();
            dc.DrawRoundedRectangle(underline, null,
                new Rect(element.X1 + 4, element.Y1 + size * 1.5, 86, 4), 2, 2);
        }
    }

    /// <summary>
    /// La boule de Jarvis sur le tableau : elle glisse vers l'élément dont il
    /// parle, l'éclaire d'un halo et le désigne d'un fil, comme un professeur
    /// qui se déplace devant son schéma.
    /// </summary>
    private void DrawPointer(DrawingContext dc, BoardElement element, double pixels)
    {
        Point anchor = AnchorOf(element);
        double beat = 0.5 + 0.5 * Math.Sin(_pulse * Math.PI * 2);
        Point pen = _pen ?? anchor;
        // Un léger flottement : la boule respire au lieu de rester figée.
        pen = new Point(pen.X, pen.Y + Math.Sin(_pulse * Math.PI * 2) * 2.5);

        var glow = new RadialGradientBrush(
            Color.FromArgb((byte)(70 + 25 * beat), 0x4D, 0x8B, 0xFF),
            Color.FromArgb(0, 0x4D, 0x8B, 0xFF));
        glow.Freeze();
        dc.DrawEllipse(glow, null, pen, 54, 54);

        // Le fil du regard : de la boule vers ce qu'elle montre.
        if (Distance(pen, anchor) > 6)
        {
            var trail = new Pen(new SolidColorBrush(Color.FromArgb(80, 0x2A, 0x6B, 0xFF)), 1.6)
            {
                DashStyle = DashStyles.Dot,
            };
            trail.Freeze();
            dc.DrawLine(trail, pen, anchor);
        }

        // L'anneau qui bat sur l'élément désigné.
        var ring = new Pen(new SolidColorBrush(Color.FromArgb(90, 0x2A, 0x6B, 0xFF)), 1.2)
        {
            DashStyle = DashStyles.Dot,
        };
        ring.Freeze();
        dc.DrawEllipse(null, ring, anchor, 20 + 4 * beat, 20 + 4 * beat);

        // La boule : dégradé radial, contour blanc, reflet.
        var orb = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.35, 0.3),
            Center = new Point(0.38, 0.34),
            RadiusX = 0.78,
            RadiusY = 0.78,
        };
        orb.GradientStops.Add(new GradientStop(Color.FromRgb(0xC9, 0xDF, 0xFF), 0));
        orb.GradientStops.Add(new GradientStop(Color.FromRgb(0x4D, 0x8B, 0xFF), 0.55));
        orb.GradientStops.Add(new GradientStop(Color.FromRgb(0x1E, 0x4F, 0xD8), 1));
        orb.Freeze();
        var edge = new Pen(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), 2.2);
        edge.Freeze();
        dc.DrawEllipse(orb, edge, pen, 16, 16);

        var shine = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255));
        shine.Freeze();
        dc.DrawEllipse(shine, null, new Point(pen.X - 5.5, pen.Y - 6), 4.2, 3.4);

        // La pointe : l'endroit précis montré du doigt.
        var tip = new SolidColorBrush(Color.FromRgb(0x1E, 0x4F, 0xD8));
        tip.Freeze();
        dc.DrawEllipse(tip, null, anchor, 3.2, 3.2);
    }

    private Point AnchorOf(BoardElement element)
    {
        Point anchor = Anchor(element);
        if (_moves.TryGetValue(element.Id, out Vector shift))
        {
            anchor += shift;
        }
        return anchor;
    }

    private static Point Anchor(BoardElement element) => element.Kind.ToLowerInvariant() switch
    {
        "point" or "cercle" or "ellipse" or "angle" => new Point(element.X1, element.Y1),
        "texte" => new Point(element.X1 - 18, element.Y1 + 14),
        "note" or "postit" => new Point(
            (element.X1 + element.X2) / 2, (element.Y1 + element.Y2) / 2),
        "carre" or "polygone" or "aire" when element.Points.Count > 0 =>
            new Point(element.Points.Average(p => p.X), element.Points.Average(p => p.Y)),
        "courbe" => new Point((element.X1 + element.X2) / 2, (element.Y1 + element.Y2) / 2),
        _ => new Point((element.X1 + element.X2) / 2, (element.Y1 + element.Y2) / 2),
    };

    private static double Distance(Point a, Point b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static Point Lerp(Point a, Point b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static StreamGeometry Arc(Point center, double radius, double startDegrees, double sweepDegrees)
    {
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            double start = startDegrees * Math.PI / 180;
            var begin = new Point(center.X + radius * Math.Cos(start), center.Y + radius * Math.Sin(start));
            var end = new Point(
                center.X + radius * Math.Cos(start + sweepDegrees * Math.PI / 180),
                center.Y + radius * Math.Sin(start + sweepDegrees * Math.PI / 180));
            context.BeginFigure(begin, false, false);
            context.ArcTo(end, new Size(radius, radius), 0,
                Math.Abs(sweepDegrees) > 180, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>Texte avec exposants (« x^2 ») et indices (« H_2O »), sur une seule ligne.</summary>
    private static void DrawMath(DrawingContext dc, string text, double x, double y, double size,
        Brush brush, double pixels, double fraction)
    {
        List<(string Text, int Kind)> segments = Segments(text);
        int total = segments.Sum(segment => segment.Text.Length);
        int shown = (int)Math.Ceiling(total * Math.Clamp(fraction, 0, 1));
        int used = 0;
        double cursor = x;
        foreach ((string chunk, int kind) in segments)
        {
            if (used >= shown)
            {
                break;
            }
            int take = Math.Min(chunk.Length, shown - used);
            string piece = chunk[..take];
            used += take;
            if (piece.Length == 0)
            {
                continue;
            }
            double fontSize = kind == 0 ? size : size * 0.62;
            double offset = kind == 1 ? -size * 0.38 : kind == 2 ? size * 0.2 : 0;
            var formatted = new FormattedText(piece, CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, MathType, fontSize, brush, pixels);
            dc.DrawText(formatted, new Point(cursor, y + offset));
            cursor += formatted.WidthIncludingTrailingWhitespace;
        }
    }

    private static List<(string Text, int Kind)> Segments(string text)
    {
        var segments = new List<(string Text, int Kind)>();
        var current = new System.Text.StringBuilder();
        int index = 0;
        while (index < text.Length)
        {
            char c = text[index];
            if (c is '^' or '_')
            {
                if (current.Length > 0)
                {
                    segments.Add((current.ToString(), 0));
                    current.Clear();
                }
                int kind = c == '^' ? 1 : 2;
                index++;
                string mark = ReadScript(text, ref index);
                if (mark.Length > 0)
                {
                    segments.Add((mark, kind));
                }
                continue;
            }
            current.Append(c);
            index++;
        }
        if (current.Length > 0)
        {
            segments.Add((current.ToString(), 0));
        }
        return segments;
    }

    private static string ReadScript(string text, ref int index)
    {
        if (index >= text.Length)
        {
            return "";
        }
        var mark = new System.Text.StringBuilder();
        if (text[index] == '(')
        {
            index++;
            while (index < text.Length && text[index] != ')')
            {
                mark.Append(text[index++]);
            }
            if (index < text.Length)
            {
                index++;
            }
            return mark.ToString();
        }
        if (text[index] == '-')
        {
            mark.Append(text[index++]);
        }
        while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '.'))
        {
            mark.Append(text[index++]);
        }
        return mark.ToString();
    }
}
