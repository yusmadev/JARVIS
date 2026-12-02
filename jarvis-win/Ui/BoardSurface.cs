using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>Ce que fait la souris sur le tableau.</summary>
public enum BoardTool
{
    Read,
    Pen,
    Highlighter,
    Eraser,
    Move,
    Pan,
}

/// <summary>
/// La surface du tableau : elle peint le document et traduit les gestes en
/// intentions (un trait, un déplacement, un effacement). Elle ne modifie jamais
/// le document elle-même : la fenêtre décide, ce qui rend l'annulation simple.
/// </summary>
public sealed class BoardSurface : FrameworkElement
{
    private const double CanvasWidth = BoardRenderer.CanvasWidth;
    private const double CanvasHeight = BoardRenderer.CanvasHeight;
    private const double FitMargin = 0.96;

    private readonly List<string> _shown = [];
    private readonly List<BoardPoint> _live = [];
    private BoardDocument _document = BoardDocument.Empty;
    private BoardShape? _dragging;
    private BoardShape? _preview;
    private BoardPoint _dragStart;
    private Point _panStart;
    private double _panFromX;
    private double _panFromY;
    private bool _panning;
    private int _step;
    private double _reveal = 1;
    private double _pulse;
    private double _zoom = 1;
    private double _panX;
    private double _panY;
    private string? _focus;
    private string? _selected;
    private bool _drawing;

    public BoardSurface()
    {
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        Focusable = true;
        Tool = BoardTool.Read;
        BoardImages.Loaded += InvalidateVisual;
        Unloaded += (_, _) => BoardImages.Loaded -= InvalidateVisual;
    }

    /// <summary>Un trait vient d'être terminé.</summary>
    public event Action<BoardStroke>? InkDrawn;

    /// <summary>L'élève a effacé le trait d'indice donné.</summary>
    public event Action<int>? InkErased;

    /// <summary>Une forme a été déplacée par l'élève.</summary>
    public event Action<string, double, double>? ShapeMoved;

    /// <summary>La sélection a changé (null quand rien n'est sélectionné).</summary>
    public event Action<string?>? SelectionChanged;

    public BoardDocument Document
    {
        get => _document;
        set
        {
            _document = value ?? BoardDocument.Empty;
            _step = Math.Clamp(_step, 0, Math.Max(0, _document.Steps.Count - 1));
            if (_selected is not null && _document.Find(_selected) is null)
            {
                _selected = null;
            }
            RefreshShown();
            InvalidateVisual();
        }
    }

    /// <summary>L'étape visible : tout ce qui a été montré jusqu'ici, moins les effacements.</summary>
    public int Step
    {
        get => _step;
        set
        {
            int step = Math.Clamp(value, 0, Math.Max(0, _document.Steps.Count - 1));
            if (step == _step)
            {
                return;
            }
            _step = step;
            RefreshShown();
            InvalidateVisual();
        }
    }

    /// <summary>Avancement de l'apparition de l'étape courante, de 0 à 1.</summary>
    public double Reveal
    {
        get => _reveal;
        set
        {
            double reveal = Math.Clamp(value, 0, 1);
            if (Math.Abs(reveal - _reveal) < 0.01)
            {
                return;
            }
            _reveal = reveal;
            InvalidateVisual();
        }
    }

    /// <summary>Battement du halo sur la forme commentée.</summary>
    public double Pulse
    {
        get => _pulse;
        set
        {
            if (Math.Abs(value - _pulse) < 0.02)
            {
                return;
            }
            _pulse = value;
            InvalidateVisual();
        }
    }

    /// <summary>La forme mise en avant par le halo (l'étape en parle).</summary>
    public string? FocusId
    {
        get => _focus;
        set
        {
            _focus = value;
            InvalidateVisual();
        }
    }

    public string? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value)
            {
                return;
            }
            _selected = value;
            InvalidateVisual();
            SelectionChanged?.Invoke(value);
        }
    }

    public BoardTool Tool { get; set; } = BoardTool.Read;

    public string InkColor { get; set; } = "encre";

    public double InkWidth { get; set; } = 3;

    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = Math.Clamp(value, 0.4, 3);
            InvalidateVisual();
        }
    }

    /// <summary>Recentrage : zoom 100 %, aucun décalage.</summary>
    public void ResetView()
    {
        _zoom = 1;
        _panX = 0;
        _panY = 0;
        InvalidateVisual();
    }

    /// <summary>Le PNG du tableau tel qu'il est affiché, pour l'export.</summary>
    public RenderTargetBitmap Snapshot(double scale = 2)
    {
        int width = Math.Max(320, (int)(CanvasWidth * scale));
        int height = Math.Max(200, (int)(CanvasHeight * scale));
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);

        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            var background = new SolidColorBrush(BoardTheme.Paper);
            background.Freeze();
            dc.DrawRectangle(background, null, new Rect(0, 0, CanvasWidth, CanvasHeight));
            BoardRenderer.Paint(dc, _document, _shown, _reveal, _focus, 0, null, null);
        }
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private void RefreshShown()
    {
        _shown.Clear();
        foreach (BoardStep step in _document.Steps.Take(_step + 1))
        {
            foreach (string id in step.Erase)
            {
                _shown.Remove(id);
            }
            foreach (string id in step.Show)
            {
                if (!_shown.Contains(id))
                {
                    _shown.Add(id);
                }
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth / CanvasWidth, ActualHeight / CanvasHeight) * FitMargin;
        if (scale <= 0)
        {
            return;
        }
        double factor = scale * _zoom;
        double offsetX = (ActualWidth - CanvasWidth * factor) / 2 + _panX;
        double offsetY = (ActualHeight - CanvasHeight * factor) / 2 + _panY;

        var matrix = new Matrix(factor, 0, 0, factor, offsetX, offsetY);
        dc.PushTransform(new MatrixTransform(matrix));

        var page = new SolidColorBrush(BoardTheme.Page);
        var border = new Pen(new SolidColorBrush(BoardTheme.Line), 1);
        page.Freeze();
        border.Freeze();
        dc.DrawRoundedRectangle(page, border, new Rect(0, 0, CanvasWidth, CanvasHeight), 8, 8);

        BoardDocument painted = _document;
        if (_preview is not null)
        {
            painted = _document.Replace(_preview);
        }
        BoardRenderer.Paint(dc, painted, _shown, _reveal, _focus, _pulse,
            _live.Count > 1 ? new BoardStroke(_live.ToList(), InkColor, InkWidth, Tool == BoardTool.Highlighter) : null,
            _selected);

        dc.Pop();
    }

    /// <summary>
    /// Le debut d'un geste, en coordonnees de la zone de dessin. Renvoie vrai
    /// si la surface doit capter la souris. La souris et les verifications
    /// passent par le meme chemin : rien n'est verifie « a cote ».
    /// </summary>
    public bool Press(BoardPoint canvas)
    {
        switch (Tool)
        {
            case BoardTool.Pen:
            case BoardTool.Highlighter:
                _drawing = true;
                _live.Clear();
                _live.Add(canvas);
                InvalidateVisual();
                return true;

            case BoardTool.Eraser:
                EraseAt(canvas);
                return false;

            case BoardTool.Move:
                BoardShape? hit = Hit(canvas);
                Selected = hit?.Id;
                if (hit is null)
                {
                    return false;
                }
                _dragging = hit;
                _dragStart = canvas;
                return true;
        }
        return false;
    }

    /// <summary>Le geste continue : le trait s'allonge, la forme suit le doigt.</summary>
    public void DragTo(BoardPoint canvas)
    {
        if (_drawing)
        {
            if (_live.Count > 0)
            {
                BoardPoint last = _live[^1];
                if (Math.Abs(last.X - canvas.X) + Math.Abs(last.Y - canvas.Y) < 1.2)
                {
                    return;
                }
            }
            _live.Add(canvas);
            InvalidateVisual();
            return;
        }
        if (_dragging is not null)
        {
            _preview = _dragging.Moved(canvas.X - _dragStart.X, canvas.Y - _dragStart.Y);
            InvalidateVisual();
        }
    }

    /// <summary>Fin du geste : le trait est publié, la forme déplacée est annoncée.</summary>
    public void Release()
    {
        if (_drawing)
        {
            _drawing = false;
            if (_live.Count > 1)
            {
                InkDrawn?.Invoke(new BoardStroke(_live.ToList(), InkColor, InkWidth,
                    Tool == BoardTool.Highlighter));
            }
            _live.Clear();
            InvalidateVisual();
            return;
        }
        if (_dragging is not null && _preview is not null)
        {
            double dx = _preview.Bounds.X - _dragging.Bounds.X;
            double dy = _preview.Bounds.Y - _dragging.Bounds.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 0.5)
            {
                ShapeMoved?.Invoke(_dragging.Id, dx, dy);
            }
        }
        _dragging = null;
        _preview = null;
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();

        if (e.ChangedButton == MouseButton.Middle || Tool == BoardTool.Pan)
        {
            _panning = true;
            _panStart = e.GetPosition(this);
            _panFromX = _panX;
            _panFromY = _panY;
            CaptureMouse();
            return;
        }
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        Point canvas = ToCanvas(e.GetPosition(this));
        if (Press(new BoardPoint(canvas.X, canvas.Y)))
        {
            CaptureMouse();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_panning)
        {
            Point now = e.GetPosition(this);
            _panX = _panFromX + (now.X - _panStart.X);
            _panY = _panFromY + (now.Y - _panStart.Y);
            InvalidateVisual();
            return;
        }
        Point canvas = ToCanvas(e.GetPosition(this));
        DragTo(new BoardPoint(canvas.X, canvas.Y));
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        ReleaseMouseCapture();
        if (_panning)
        {
            _panning = false;
            return;
        }
        Release();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Point screen = e.GetPosition(this);
        Point before = ToCanvas(screen);
        double zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12), 0.4, 3);
        if (Math.Abs(zoom - _zoom) < 0.001)
        {
            return;
        }
        _zoom = zoom;
        // Le point sous le curseur ne bouge pas : on recale le décalage pour ça.
        double factor = _baseScale() * _zoom;
        _panX = screen.X - before.X * factor - (ActualWidth - CanvasWidth * factor) / 2;
        _panY = screen.Y - before.Y * factor - (ActualHeight - CanvasHeight * factor) / 2;
        InvalidateVisual();
        e.Handled = true;
    }

    private double _baseScale() =>
        ActualWidth <= 0 || ActualHeight <= 0
            ? 1
            : Math.Min(ActualWidth / CanvasWidth, ActualHeight / CanvasHeight) * FitMargin;

    /// <summary>De l'écran vers la zone de dessin.</summary>
    private Point ToCanvas(Point screen)
    {
        double factor = _baseScale() * _zoom;
        double offsetX = (ActualWidth - CanvasWidth * factor) / 2 + _panX;
        double offsetY = (ActualHeight - CanvasHeight * factor) / 2 + _panY;
        return new Point((screen.X - offsetX) / factor, (screen.Y - offsetY) / factor);
    }

    /// <summary>La forme la plus haute sous le point, en tenant compte de la marge de clic.</summary>
    private BoardShape? Hit(BoardPoint point)
    {
        for (int index = _document.Shapes.Count - 1; index >= 0; index--)
        {
            BoardShape shape = _document.Shapes[index];
            if (!_shown.Contains(shape.Id))
            {
                continue;
            }
            if (shape.Bounds.Grow(8).Contains(point))
            {
                // Une ligne n'occupe pas son cadre : on vérifie la distance au trait.
                if (shape is BoardLine line)
                {
                    if (DistanceToSegment(point, line.From, line.To) <= 10)
                    {
                        return shape;
                    }
                    continue;
                }
                return shape;
            }
        }
        return null;
    }

    /// <summary>La gomme : le trait le plus proche, s'il est à portée. Vrai si elle a effacé.</summary>
    public bool EraseAt(BoardPoint point)
    {
        for (int index = _document.Ink.Count - 1; index >= 0; index--)
        {
            BoardStroke stroke = _document.Ink[index];
            for (int vertex = 1; vertex < stroke.Points.Count; vertex++)
            {
                if (DistanceToSegment(point, stroke.Points[vertex - 1], stroke.Points[vertex]) <= 9)
                {
                    InkErased?.Invoke(index);
                    InvalidateVisual();
                    return true;
                }
            }
        }

        // La gomme ne touche qu'à l'encre : les formes de Jarvis se suppriment
        // avec la touche Suppr, jamais par un geste qui pourrait être un hasard.
        return false;
    }

    private static double DistanceToSegment(BoardPoint point, BoardPoint from, BoardPoint to)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double length = dx * dx + dy * dy;
        if (length < 0.0001)
        {
            return Math.Sqrt((point.X - from.X) * (point.X - from.X) +
                             (point.Y - from.Y) * (point.Y - from.Y));
        }
        double t = Math.Clamp(((point.X - from.X) * dx + (point.Y - from.Y) * dy) / length, 0, 1);
        double x = from.X + t * dx;
        double y = from.Y + t * dy;
        return Math.Sqrt((point.X - x) * (point.X - x) + (point.Y - y) * (point.Y - y));
    }
}
