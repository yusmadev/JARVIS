using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Jarvis.Ui;

public enum OrbState
{
    Idle,
    Listening,
    Thinking,
    Talking,
}

/// <summary>
/// La boule : une tête presque ronde, sans bouche ni nez, faite d'un dégradé
/// qui tourne, d'un reflet diffus et d'un grain. Deux yeux en gélule suffisent
/// à dire l'état, avec l'anneau quand il y en a un.
/// </summary>
public sealed class OrbView : FrameworkElement
{
    private static readonly Color EyeInk = Color.FromRgb(0x10, 0x16, 0x26);
    private static ImageBrush? _grain;

    private readonly DispatcherTimer _timer;
    private double _time;
    private double _stateTime;
    private double _blink;
    private double _nextBlink = 4.5;
    private OrbState _state = OrbState.Idle;

    public OrbView()
    {
        SnapsToDevicePixels = true;
        IsHitTestVisible = false;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33),
        };
        _timer.Tick += (_, _) => Advance(0.033);
        _timer.Start();
    }

    public OrbState State
    {
        get => _state;
        set
        {
            if (_state == value)
            {
                return;
            }
            _state = value;
            _stateTime = 0;
            _blink = 0;
            _nextBlink = 4.5;
            InvalidateVisual();
        }
    }

    /// <summary>Conservés pour les appelants existants ; le visage ne change plus de couleur.</summary>
    public Color BallColor { get; set; } = Colors.White;

    public Color EyeColor { get; set; } = EyeInk;

    public bool TrackCursor { get; set; }

    /// <summary>Avancement du minuteur de travail, de 1 à 0 ; négatif = aucun minuteur.</summary>
    public double Progress { get; set; } = -1;

    public void Refresh()
    {
        _stateTime = 0;
        InvalidateVisual();
    }

    private void Advance(double dt)
    {
        if (!IsVisible)
        {
            return;
        }

        _time += dt;
        _stateTime += dt;

        if (_blink > 0)
        {
            _blink = Math.Max(0, _blink - dt / 0.16);
        }
        else if (_state == OrbState.Idle)
        {
            _nextBlink -= dt;
            if (_nextBlink <= 0)
            {
                _blink = 1;
                _nextBlink = 4.5;
            }
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width < 8 || height < 8)
        {
            return;
        }

        (Color light, Color mid, Color deep) = Palette(_state);
        double diameter = Math.Min(width, height);
        double cx = width / 2;
        double cy = height / 2;
        double radius = diameter * 0.44;
        double t = _stateTime;

        // Parole : la tête rebondit ; écoute : elle s'incline.
        double bounce = _state == OrbState.Talking
            ? -diameter * (0.04 + 0.03 * (0.5 + 0.5 * Math.Sin(t * Math.PI * 2 / 0.6)))
            : 0;
        double tilt = _state == OrbState.Listening
            ? -6 - 4 * (0.5 + 0.5 * Math.Sin(t * Math.PI * 2 / 2.4))
            : 0;

        dc.PushTransform(new TranslateTransform(0, bounce));
        dc.PushTransform(new RotateTransform(tilt, cx, cy));

        // Anneaux d'état, dessinés sous la tête.
        DrawRing(dc, cx, cy, radius, mid, deep);

        dc.PushClip(new EllipseGeometry(new Point(cx, cy), radius, radius));

        // Le dégradé tourne lentement derrière la tête.
        double period = _state switch
        {
            OrbState.Talking => 6,
            OrbState.Thinking => 4,
            _ => 22,
        };
        var body = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
            RelativeTransform = new RotateTransform(_time / period * 360, 0.5, 0.5),
            GradientStops =
            {
                new GradientStop(light, 0),
                new GradientStop(mid, 0.38),
                new GradientStop(deep, 0.68),
                new GradientStop(light, 1),
            },
        };
        dc.DrawEllipse(body, null, new Point(cx, cy), radius, radius);

        // Fondu circulaire sur les bords : la couleur se pose sans démarcation.
        var edge = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, mid.R, mid.G, mid.B), 0.55),
                new GradientStop(Color.FromArgb(90, deep.R, deep.G, deep.B), 1),
            },
        };
        dc.DrawEllipse(edge, null, new Point(cx, cy), radius, radius);

        // Reflet blanc diffus, en haut à gauche.
        var shine = new RadialGradientBrush
        {
            Center = new Point(0.3, 0.22),
            GradientOrigin = new Point(0.3, 0.22),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(105, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.6),
            },
        };
        dc.DrawEllipse(shine, null, new Point(cx, cy), radius, radius);

        if (_grain is not null)
        {
            dc.DrawRectangle(_grain, null, new Rect(cx - radius, cy - radius, radius * 2, radius * 2));
        }

        dc.Pop();
        dc.Pop();
        dc.Pop();

        DrawEyes(dc, cx, cy, radius, diameter, t);
        DrawFocus(dc, cx, cy, radius);
    }

    /// <summary>L'anneau du minuteur, qui se vide dans le sens des aiguilles.</summary>
    private void DrawFocus(DrawingContext dc, double cx, double cy, double radius)
    {
        if (Progress < 0)
        {
            return;
        }

        double sweep = 360 * Math.Clamp(Progress, 0, 1);
        if (sweep < 0.5)
        {
            return;
        }

        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xC2, 0x3B, 0x2E)), 3.5)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        pen.Freeze();
        double ring = radius * 1.22;
        if (sweep >= 359.5)
        {
            dc.DrawEllipse(null, pen, new Point(cx, cy), ring, ring);
            return;
        }

        double angle = sweep * Math.PI / 180;
        var start = new Point(cx, cy - ring);
        var end = new Point(cx + ring * Math.Sin(angle), cy - ring * Math.Cos(angle));
        var arc = new StreamGeometry();
        using (StreamGeometryContext context = arc.Open())
        {
            context.BeginFigure(start, false, false);
            context.ArcTo(end, new Size(ring, ring), 0, sweep > 180, SweepDirection.Clockwise,
                true, false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, pen, arc);
    }

    private void DrawRing(DrawingContext dc, double cx, double cy, double radius,
        Color mid, Color deep)
    {
        switch (_state)
        {
            case OrbState.Listening:
            {
                double phase = (_stateTime % 1.8) / 1.8;
                double ringRadius = radius * (1.02 + 0.2 * phase);
                var pen = new Pen(new SolidColorBrush(WithAlpha(mid, (byte)(235 * (1 - phase)))), 2.5);
                pen.Freeze();
                dc.DrawEllipse(null, pen, new Point(cx, cy), ringRadius, ringRadius);
                break;
            }
            case OrbState.Talking:
            {
                var pen = new Pen(new SolidColorBrush(WithAlpha(deep, 140)), 2);
                pen.Freeze();
                dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.1, radius * 1.1);
                break;
            }
            case OrbState.Thinking:
            {
                var pen = new Pen(new SolidColorBrush(WithAlpha(deep, 210)), 2)
                {
                    DashStyle = new DashStyle([2.4, 2.4], 0),
                };
                pen.Freeze();
                dc.PushTransform(new RotateTransform(_time * 72, cx, cy));
                dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.09, radius * 1.09);
                dc.Pop();
                break;
            }
        }
    }

    private void DrawEyes(DrawingContext dc, double cx, double cy, double radius, double diameter,
        double t)
    {
        double eyeWidth = radius * 0.22;
        double eyeHeight = radius * 0.52;

        double scaleY = 1;
        double shiftX = 0;
        double shiftY = 0;

        switch (_state)
        {
            case OrbState.Listening:
                scaleY = 1.25;
                break;
            case OrbState.Talking:
                scaleY = 0.7 + 0.06 * Math.Sin(t * Math.PI * 2 / 0.5);
                break;
            case OrbState.Thinking:
                shiftY = -radius * 0.12;
                shiftX = radius * 0.09 * Math.Sin(t * Math.PI * 2 / 3.2);
                break;
            default:
                scaleY = 1 - 0.92 * Math.Sin(_blink * Math.PI);
                break;
        }

        double eyeCenterY = cy - radius * 0.04 + shiftY;
        double left = cx - radius * 0.4 + shiftX;
        double right = cx + radius * 0.18 + shiftX;
        double h = Math.Max(2, eyeHeight * scaleY);

        var ink = new SolidColorBrush(EyeInk);
        ink.Freeze();
        DrawCapsule(dc, ink, left, eyeCenterY, eyeWidth, h);
        DrawCapsule(dc, ink, right, eyeCenterY, eyeWidth, h);
    }

    private static void DrawCapsule(DrawingContext dc, Brush brush, double x, double y, double w, double h) =>
        dc.DrawRoundedRectangle(brush, null, new Rect(x - w / 2, y - h / 2, w, h), w / 2, w / 2);

    private static (Color Light, Color Mid, Color Deep) Palette(OrbState state) => state switch
    {
        OrbState.Listening => (Color.FromRgb(0x9B, 0xE0, 0xF2), Color.FromRgb(0x2F, 0x7F, 0xD6),
            Color.FromRgb(0x26, 0xB3, 0xB3)),
        OrbState.Talking => (Color.FromRgb(0xC2, 0xE9, 0x84), Color.FromRgb(0x23, 0x81, 0x3F),
            Color.FromRgb(0x36, 0xA9, 0x8A)),
        OrbState.Thinking => (Color.FromRgb(0xFF, 0xE0, 0x7A), Color.FromRgb(0xE8, 0x89, 0x2A),
            Color.FromRgb(0xEB, 0xB1, 0x3F)),
        _ => (Color.FromRgb(0x7F, 0xB0, 0xF0), Color.FromRgb(0x1F, 0x4F, 0xA8),
            Color.FromRgb(0x2A, 0x8F, 0xA8)),
    };

    private static Color WithAlpha(Color color, byte alpha) =>
        Color.FromArgb(alpha, color.R, color.G, color.B);

    /// <summary>Un grain de bruit noir et blanc, en tuiles de 90 px.</summary>
    private static ImageBrush Grain()
    {
        const int size = 90;
        var pixels = new byte[size * size * 4];
        var random = new Random(7);
        for (int index = 0; index < size * size; index++)
        {
            byte value = (byte)random.Next(0, 256);
            int offset = index * 4;
            pixels[offset] = value;
            pixels[offset + 1] = value;
            pixels[offset + 2] = value;
            pixels[offset + 3] = 48;
        }

        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        bitmap.Freeze();

        var brush = new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, size, size),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, size, size),
            Stretch = Stretch.Fill,
            Opacity = 0.55,
        };
        brush.Freeze();
        return brush;
    }

    static OrbView() => _grain = Grain();
}
