using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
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

    /// <summary>Une panne qui empêche de répondre (clé absente, fournisseur mort).</summary>
    Alert,
}

/// <summary>
/// La boule : une tête presque ronde, sans bouche ni nez, faite d'un dégradé
/// qui tourne, d'un reflet diffus et d'un grain. Deux yeux en gélule suffisent
/// à dire l'état, avec l'anneau quand il y en a un.
/// </summary>
public sealed class OrbView : FrameworkElement
{
    /// <summary>La boule occupe 84 % de la place : le reste porte les anneaux.</summary>
    public const double VisibleRatio = 0.84;

    private static readonly Color EyeInk = Color.FromRgb(0x10, 0x16, 0x26);
    private static readonly Random Rng = new();
    private static ImageBrush? _grain;

    private readonly DispatcherTimer _timer;
    private double _time;
    private double _stateTime;
    private double _blink;
    private double _nextBlink = 4.5;
    private OrbState _state = OrbState.Idle;
    private OrbState _previous = OrbState.Idle;
    private double _transition = 1;
    private bool _motion = Motion.Enabled;

    // Le regard : une direction visée et une direction atteinte, glissée
    // image par image. Lire le curseur directement dans OnRender donnait un
    // œil qui sautait d'un point à l'autre au rythme des mouvements de souris.
    private double _lookTargetX;
    private double _lookTargetY;
    private double _lookX;
    private double _lookY;

    /// <summary>Le curseur est assez près pour que le regard le suive.</summary>
    private bool _tracking;

    // Les dégradés ne sont reconstruits que lorsque les couleurs changent.
    private LinearGradientBrush? _body;
    private RadialGradientBrush? _edge;
    private RadialGradientBrush? _shine;
    private string _brushKey = "";

    public OrbView()
    {
        SnapsToDevicePixels = true;
        IsHitTestVisible = false;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = FrameInterval(OrbState.Idle) };
        _timer.Tick += (_, _) => Advance();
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
            _previous = _state;
            _state = value;
            _stateTime = 0;
            _transition = 0;
            _blink = 0;
            _nextBlink = NextBlink();
            _timer.Interval = FrameInterval(value);
            InvalidateVisual();
        }
    }

    public Color EyeColor { get; set; } = EyeInk;

    /// <summary>Les yeux suivent le curseur de quelques pixels.</summary>
    public bool TrackCursor { get; set; }

    /// <summary>Avancement du minuteur de travail, de 1 à 0 ; négatif = aucun minuteur.</summary>
    public double Progress { get; set; } = -1;

    /// <summary>Le diamètre réellement dessiné pour une place donnée.</summary>
    public static double VisibleDiameter(double size) => Math.Round(size * VisibleRatio);

    public void Refresh()
    {
        _stateTime = 0;
        InvalidateVisual();
    }

    /// <summary>
    /// Trente images par seconde quand ça bouge, dix au repos : une tête qui
    /// clignote de temps en temps n'a pas besoin de plus, et la boule reste
    /// allumée toute la journée sur un portable.
    /// </summary>
    private TimeSpan FrameInterval(OrbState state)
    {
        // Le regard a besoin d'images rapprochées, mais seulement quand la
        // souris est près de la boule : redessiner une fenêtre transparente
        // soixante fois par seconde toute la journée coûtait cher et rendait
        // les clics moins fiables.
        if (_tracking)
        {
            return TimeSpan.FromMilliseconds(33);
        }
        return TimeSpan.FromMilliseconds(state == OrbState.Idle ? 100 : 33);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorPoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out CursorPoint point);

    /// <summary>
    /// Vise le curseur où qu'il soit sur l'écran : la boule regarde la souris,
    /// pas seulement quand elle la survole. La direction seule compte — loin
    /// d'elle, les yeux restent braqués dessus au lieu de fuir dans un coin.
    /// </summary>
    private void TrackLook()
    {
        double targetX = 0;
        double targetY = 0;
        _tracking = false;
        if (!TrackCursor || !IsVisible)
        {
            _lookTargetX = 0;
            _lookTargetY = 0;
        }
        else
        {
            try
            {
                if (GetCursorPos(out CursorPoint point))
                {
                    Point local = PointFromScreen(new Point(point.X, point.Y));
                    double dx = local.X - ActualWidth / 2;
                    double dy = local.Y - ActualHeight / 2;
                    double length = Math.Sqrt(dx * dx + dy * dy);
                    _tracking = length < Math.Max(160, ActualWidth * 2.2);
                    if (length > 0.5)
                    {
                        // Près de la boule, l'écart grandit avec la distance ;
                        // au-delà d'une demi-largeur, le regard reste calé.
                        double pull = Math.Min(1, length / Math.Max(24, ActualWidth * 0.42));
                        _lookTargetX = dx / length * pull;
                        _lookTargetY = dy / length * pull;
                    }
                    else
                    {
                        _lookTargetX = 0;
                        _lookTargetY = 0;
                    }
                }
            }
            catch (InvalidOperationException)
            {
                // Fenêtre pas encore attachée à un écran : le regard reste droit.
            }
        }

        // 22 % par image (30 images par seconde) : le regard arrive en un peu
        // plus de cent millisecondes, sans à-coup ni retard perceptible.
        _lookX += (_lookTargetX - _lookX) * 0.22;
        _lookY += (_lookTargetY - _lookY) * 0.22;
    }

    private static double NextBlink()
    {
        // Un intervalle fixe de 4,5 s faisait métronome ; un humain cligne
        // entre deux et dix secondes, sans régularité.
        lock (Rng)
        {
            return 2 + Rng.NextDouble() * 7;
        }
    }

    private void Advance()
    {
        if (!IsVisible)
        {
            return;
        }

        // Les animations système se coupent sans redémarrage : la boule suit.
        if (_motion != Motion.Enabled)
        {
            _motion = Motion.Enabled;
            InvalidateVisual();
        }

        // Le rythme suit l'état et le suivi du curseur, à chaque image.
        TimeSpan wanted = FrameInterval(_motion ? _state : OrbState.Idle);
        if (_timer.Interval != wanted)
        {
            _timer.Interval = wanted;
        }
        if (!_motion)
        {
            return;
        }

        TrackLook();

        double dt = _timer.Interval.TotalSeconds;
        _time += dt;
        _stateTime += dt;
        _transition = Math.Min(1, _transition + dt / 0.2);

        if (_blink > 0)
        {
            _blink = Math.Max(0, _blink - dt / 0.16);
        }
        else
        {
            _nextBlink -= dt;
            if (_nextBlink <= 0)
            {
                _blink = 1;
                _nextBlink = NextBlink();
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

        (Color light, Color mid, Color deep) = Colors();
        double diameter = Math.Min(width, height);
        double cx = width / 2;
        double cy = height / 2;

        // 0,42 et non 0,44 : l'anneau du minuteur atteint 1,18 fois le rayon,
        // et à 0,44 il sortait des limites de l'élément — l'ombre portée le
        // rognait sur quatre côtés.
        double radius = diameter * 0.42;
        double t = _stateTime;

        // Parole : la tête rebondit. Écoute : elle respire, sans jamais
        // s'incliner — une tête penchée donnait l'impression qu'il tendait
        // l'oreille, ce qui n'était pas voulu.
        double bounce = _state == OrbState.Talking
            ? -diameter * (0.03 + 0.02 * (0.5 + 0.5 * Math.Sin(t * Math.PI * 2 / 0.6)))
            : 0;
        double breath = _state == OrbState.Listening
            ? 1 + 0.022 * Math.Sin(t * Math.PI * 2 / 2.6)
            : 1;

        dc.PushTransform(new TranslateTransform(0, bounce));
        dc.PushTransform(new ScaleTransform(breath, breath, cx, cy));

        // Anneaux d'état, dessinés sous la tête.
        DrawRing(dc, cx, cy, radius, mid, deep);

        dc.PushClip(new EllipseGeometry(new Point(cx, cy), radius, radius));
        DrawBody(dc, cx, cy, radius, light, mid, deep);
        dc.Pop();

        // Liseré : sur un fond d'écran blanc, une boule claire sans contour
        // n'avait plus de silhouette.
        var rim = new Pen(new SolidColorBrush(Color.FromArgb(60, 0x1A, 0x22, 0x33)), 1);
        rim.Freeze();
        dc.DrawEllipse(null, rim, new Point(cx, cy), radius, radius);

        // Les yeux sont dans le même transform que la tête : sans ça, le
        // visage restait droit quand la tête s'inclinait ou rebondissait.
        DrawEyes(dc, cx, cy, radius, t);

        dc.Pop();
        dc.Pop();

        DrawFocus(dc, cx, cy, radius);
    }

    private void DrawBody(DrawingContext dc, double cx, double cy, double radius,
        Color light, Color mid, Color deep)
    {
        // Le dégradé tourne lentement derrière la tête.
        double period = _state switch
        {
            OrbState.Talking => 6,
            OrbState.Thinking => 4,
            _ => 22,
        };
        EnsureBrushes(light, mid, deep, period);

        dc.DrawEllipse(_body, null, new Point(cx, cy), radius, radius);
        // Fondu circulaire sur les bords : la couleur se pose sans démarcation.
        dc.DrawEllipse(_edge, null, new Point(cx, cy), radius, radius);
        // Reflet blanc diffus, en haut à gauche.
        dc.DrawEllipse(_shine, null, new Point(cx, cy), radius, radius);

        if (_grain is not null)
        {
            dc.DrawRectangle(_grain, null, new Rect(cx - radius, cy - radius, radius * 2, radius * 2));
        }
    }

    /// <summary>
    /// Les trois dégradés ne sont reconstruits que si les couleurs changent :
    /// trente jeux d'objets par seconde ne servaient à rien, seule la rotation
    /// du corps bouge d'une image à l'autre.
    /// </summary>
    private void EnsureBrushes(Color light, Color mid, Color deep, double period)
    {
        string key = $"{light}|{mid}|{deep}";
        if (key == _brushKey && _body is not null)
        {
            SetAngle(period);
            return;
        }

        _brushKey = key;
        _body = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
            RelativeTransform = new RotateTransform(0, 0.5, 0.5),
            GradientStops =
            {
                new GradientStop(light, 0),
                new GradientStop(mid, 0.38),
                new GradientStop(deep, 0.68),
                new GradientStop(light, 1),
            },
        };

        _edge = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0, mid.R, mid.G, mid.B), 0.55),
                new GradientStop(Color.FromArgb(90, deep.R, deep.G, deep.B), 1),
            },
        };
        _edge.Freeze();

        _shine = new RadialGradientBrush
        {
            Center = new Point(0.3, 0.22),
            GradientOrigin = new Point(0.3, 0.22),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(105, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.6),
            },
        };
        _shine.Freeze();

        SetAngle(period);
    }

    private void SetAngle(double period)
    {
        if (_body?.RelativeTransform is RotateTransform rotate)
        {
            rotate.Angle = _time / period * 360;
        }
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

        // Le rouge de marge du thème, pas une cinquième nuance de rouge.
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0x35, 0x2B)), 3.5)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        pen.Freeze();
        double ring = radius * 1.16;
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
                double ringRadius = radius * (1.0 + 0.18 * phase);
                var pen = new Pen(new SolidColorBrush(WithAlpha(mid, (byte)(235 * (1 - phase)))), 2.5);
                pen.Freeze();
                dc.DrawEllipse(null, pen, new Point(cx, cy), ringRadius, ringRadius);
                break;
            }
            case OrbState.Talking:
            {
                var pen = new Pen(new SolidColorBrush(WithAlpha(deep, 140)), 2);
                pen.Freeze();
                dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.08, radius * 1.08);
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
                dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.07, radius * 1.07);
                dc.Pop();
                break;
            }
            case OrbState.Alert:
            {
                var pen = new Pen(new SolidColorBrush(WithAlpha(deep, 170)), 2);
                pen.Freeze();
                dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.06, radius * 1.06);
                break;
            }
        }
    }

    private void DrawEyes(DrawingContext dc, double cx, double cy, double radius, double t)
    {
        double eyeWidth = radius * 0.22;
        double eyeHeight = radius * 0.52;

        double scaleY = 1;
        double shiftX = 0;
        double shiftY = 0;

        switch (_state)
        {
            case OrbState.Listening:
                // Les yeux s'ouvrent un peu et se lèvent d'un cheveu : attentif,
                // sans que la tête ne bouge.
                scaleY = 1.18;
                shiftY = -radius * 0.02;
                break;
            case OrbState.Talking:
                scaleY = 0.7 + 0.06 * Math.Sin(t * Math.PI * 2 / 0.5);
                break;
            case OrbState.Thinking:
                shiftY = -radius * 0.1;
                shiftX = radius * 0.09 * Math.Sin(t * Math.PI * 2 / 3.2);
                break;
            case OrbState.Alert:
                // Les yeux se plissent : une panne se lit sur le visage.
                scaleY = 0.62;
                break;
        }

        // Le clignement vaut pour tous les états : un visage qui ne cligne
        // jamais pendant qu'il réfléchit a l'air éteint.
        scaleY *= 1 - 0.92 * Math.Sin(_blink * Math.PI);

        if (TrackCursor)
        {
            // Le regard déjà lissé par TrackLook, et non la position brute du
            // curseur : c'est ce qui rend le suivi continu.
            shiftX += _lookX * radius * 0.1;
            shiftY += _lookY * radius * 0.07;
        }

        double eyeCenterY = cy - radius * 0.04 + shiftY;
        // Paire centrée sur la tête : les centres étaient à −0,40 r et +0,18 r,
        // donc tout le visage penchait à gauche du personnage.
        double left = cx - radius * 0.29 + shiftX;
        double right = cx + radius * 0.29 + shiftX;
        double h = Math.Max(2, eyeHeight * Math.Clamp(scaleY, 0.06, 1.3));

        var ink = new SolidColorBrush(EyeColor);
        ink.Freeze();
        DrawCapsule(dc, ink, left, eyeCenterY, eyeWidth, h);
        DrawCapsule(dc, ink, right, eyeCenterY, eyeWidth, h);
    }

    private static void DrawCapsule(DrawingContext dc, Brush brush, double x, double y, double w, double h) =>
        dc.DrawRoundedRectangle(brush, null, new Rect(x - w / 2, y - h / 2, w, h), w / 2, w / 2);

    /// <summary>
    /// L'accent du thème choisi : la boule au repos et à l'écoute prend sa
    /// teinte. Les états qui veulent dire quelque chose (vert = il parle,
    /// ambre = il réfléchit, rouge = alerte) gardent leur couleur.
    /// </summary>
    public static Color Accent { get; set; } = Color.FromRgb(0x1F, 0x4F, 0xA8);

    private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
        (byte)(from.R + (to.R - from.R) * amount),
        (byte)(from.G + (to.G - from.G) * amount),
        (byte)(from.B + (to.B - from.B) * amount));

    private static Color Tint(Color color, double amount) =>
        Mix(color, Color.FromRgb(0xFF, 0xFF, 0xFF), amount);

    /// <summary>Les couleurs d'état ; elles reprennent celles du thème.</summary>
    private static (Color Light, Color Mid, Color Deep) Palette(OrbState state) => state switch
    {
        OrbState.Listening => (Tint(Accent, 0.62), Tint(Accent, 0.15),
            Mix(Accent, Color.FromRgb(0x26, 0xB3, 0xB3), 0.35)),
        // Vert « fait » : #23813F du thème.
        OrbState.Talking => (Color.FromRgb(0xC2, 0xE9, 0x84), Color.FromRgb(0x23, 0x81, 0x3F),
            Color.FromRgb(0x36, 0xA9, 0x8A)),
        // Ambre « occupé » : #E8A93A du thème.
        OrbState.Thinking => (Color.FromRgb(0xFF, 0xE0, 0x7A), Color.FromRgb(0xE8, 0xA9, 0x3A),
            Color.FromRgb(0xEB, 0xB1, 0x3F)),
        // Rouge de marge : #C8352B du thème.
        OrbState.Alert => (Color.FromRgb(0xFF, 0xC9, 0xC3), Color.FromRgb(0xC8, 0x35, 0x2B),
            Color.FromRgb(0xD9, 0x75, 0x6B)),
        _ => (Tint(Accent, 0.45), Accent, Mix(Accent, Color.FromRgb(0x2A, 0x8F, 0xA8), 0.4)),
    };

    /// <summary>Le fondu entre deux états : 200 ms, pas un changement brutal.</summary>
    private (Color Light, Color Mid, Color Deep) Colors()
    {
        (Color Light, Color Mid, Color Deep) current = Palette(_state);
        if (_transition >= 1)
        {
            return current;
        }
        (Color Light, Color Mid, Color Deep) before = Palette(_previous);
        return (Lerp(before.Light, current.Light), Lerp(before.Mid, current.Mid),
            Lerp(before.Deep, current.Deep));
    }

    private Color Lerp(Color from, Color to) => Color.FromRgb(
        (byte)(from.R + (to.R - from.R) * _transition),
        (byte)(from.G + (to.G - from.G) * _transition),
        (byte)(from.B + (to.B - from.B) * _transition));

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
