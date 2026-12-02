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

    /// <summary>
    /// Part du cadre que la boule remplit (1 = 84 %). Les icônes passent
    /// au-dessus de 1 pour que le logo occupe la case de la barre des tâches
    /// comme les autres, au lieu de flotter dans une marge transparente.
    /// </summary>
    public static double Fill { get; set; } = 1.0;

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

    /// <summary>
    /// Fige le temps, le regard et le clignement : les captures de contrôle
    /// comparent alors le même instant du dégradé que les captures d'origine.
    /// </summary>
    public static bool Still { get; set; }

    /// <summary>Angle fixe du dégradé quand <see cref="Still"/> est vrai.</summary>
    public static double StillAngle { get; set; }

    /// <summary>
    /// Sans grain : les petites icônes (16, 20, 24 px) y perdaient leurs yeux.
    /// </summary>
    public static bool NoGrain { get; set; }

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
        // Le repos flotte en continu : 25 images par seconde suffisent pour
        // un movement de 3 px, et la boule reste légère toute la journée.
        return TimeSpan.FromMilliseconds(state == OrbState.Idle ? 40 : 33);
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
        // Toutes les cinq secondes environ, sans métronome.
        lock (Rng)
        {
            return 4 + Rng.NextDouble() * 2;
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
        if (Still)
        {
            _time = 0;
            _stateTime = 0;
            _transition = 1;
            _blink = 0;
            return;
        }

        TrackLook();

        double dt = _timer.Interval.TotalSeconds;
        _time += dt;
        _stateTime += dt;
        _transition = Math.Min(1, _transition + dt / 0.15);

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
        double radius = diameter * 0.42 * Fill;
        double t = _stateTime;

        // Repos : une respiration lente, 3 px sur 4 s. Réflexion : le même
        // flottement, deux fois plus rapide. Parole : un pouls de 1 à 1,06.
        double floatPeriod = _state switch
        {
            OrbState.Thinking => 1.2,
            OrbState.Idle => 4.0,
            _ => 0,
        };
        double floatY = floatPeriod > 0
            ? -1.5 + 1.5 * Math.Cos(t * Math.PI * 2 / floatPeriod)
            : 0;
        double pulse = _state == OrbState.Talking
            ? 1 + 0.03 * (0.5 + 0.5 * Math.Sin(t * Math.PI * 2 / 0.5))
            : 1;

        dc.PushTransform(new TranslateTransform(0, floatY));
        dc.PushTransform(new ScaleTransform(pulse, pulse, cx, cy));

        // Anneaux d'état, dessinés sous la tête.
        DrawRing(dc, cx, cy, radius);

        dc.PushClip(new EllipseGeometry(new Point(cx, cy), radius, radius));
        DrawBody(dc, cx, cy, radius, light, mid, deep);
        dc.Pop();

        // Liseré : sur un fond d'écran blanc, une boule claire sans contour
        // n'avait plus de silhouette.
        var rim = new Pen(new SolidColorBrush(Color.FromArgb(115, 0x0B, 0x11, 0x1C)), 1);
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

        if (_grain is not null && !NoGrain)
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
        Color shine = Shine(_state);
        string key = $"{light}|{mid}|{deep}|{shine}";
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
            Center = new Point(0.34, 0.26),
            GradientOrigin = new Point(0.34, 0.26),
            GradientStops =
            {
                // 37 % de blanc au plus fort, qui s'estompe sur 44,5 % du diamètre.
                // Le centre et le rayon viennent de l'ajustement sur les cinq
                // points mesurés : plus haut, le reflet tombait hors du visage.
                new GradientStop(Color.FromArgb(94, shine.R, shine.G, shine.B), 0),
                new GradientStop(Color.FromArgb(0, shine.R, shine.G, shine.B), 0.445),
            },
        };
        _shine.Freeze();

        SetAngle(period);
    }

    private void SetAngle(double period)
    {
        if (_body?.RelativeTransform is RotateTransform rotate)
        {
            rotate.Angle = Still ? StillAngle : _time / period * 360;
        }
    }

    /// <summary>
    /// L'anneau du minuteur : un arc rouge qui se vide avec le temps. Il part
    /// de 12 h et tourne dans le sens horaire.
    /// </summary>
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

        var pen = new Pen(new SolidColorBrush(Hex(0xC8352B)), radius * 0.0789)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        pen.Freeze();
        double ring = radius * 1.1447;
        if (sweep >= 359.5)
        {
            dc.DrawEllipse(null, pen, new Point(cx, cy), ring, ring);
            return;
        }
        dc.DrawGeometry(null, pen, Arc(cx, cy, ring, 0, sweep));
    }

    /// <summary>
    /// Les anneaux d'origine, mesurés sur les captures : un seul anneau collé
    /// au corps à l'écoute, un anneau vert d'eau détaché quand il parle, des
    /// tirets ambre quand il réfléchit. Les rayons sont exprimés en fraction du
    /// rayon du corps pour tenir à toutes les tailles de boule.
    /// </summary>
    private void DrawRing(DrawingContext dc, double cx, double cy, double radius)
    {
        switch (_state)
        {
            case OrbState.Listening:
            {
                // Deux anneaux de 80 % à 115 %, décalés de 0,8 s, boucle 1,6 s.
                for (int index = 0; index < 2; index++)
                {
                    double phase = (_stateTime + index * 0.8) % 1.6 / 1.6;
                    double scale = 0.8 + 0.35 * phase;
                    var pen = new Pen(new SolidColorBrush(WithAlpha(Hex(0x3D65AF),
                        (byte)(204 * (1 - phase)))), radius * 0.0658);
                    pen.Freeze();
                    dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.046 * scale,
                        radius * 1.046 * scale);
                }
                break;
            }
            case OrbState.Talking:
            {
                // Anneau fin vert d'eau, détaché du corps, 6 s par tour.
                var pen = new Pen(new SolidColorBrush(WithAlpha(Hex(0x35A486), 217)),
                    radius * 0.0395);
                pen.Freeze();
                dc.PushTransform(new RotateTransform(_time / 6 * 360, cx, cy));
                dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.0987, radius * 1.0987);
                dc.Pop();
                break;
            }
            case OrbState.Thinking:
            {
                // Tirets ambre : 6° de trait, 4° de vide, un tour en 6 s.
                var pen = new Pen(new SolidColorBrush(Hex(0xE6AD3D)), radius * 0.0526)
                {
                    DashStyle = new DashStyle([2.1, 1.4], 0),
                };
                pen.Freeze();
                dc.PushTransform(new RotateTransform(_time / 6 * 360, cx, cy));
                dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.0658, radius * 1.0658);
                dc.Pop();
                break;
            }
            case OrbState.Alert:
            {
                var pen = new Pen(new SolidColorBrush(WithAlpha(AlertColor, 210)), radius * 0.0658);
                pen.Freeze();
                dc.DrawEllipse(null, pen, new Point(cx, cy), radius * 1.046, radius * 1.046);
                break;
            }
        }
    }

    /// <summary>Un arc de cercle, à partir du haut, dans le sens des aiguilles.</summary>
    private static Geometry Arc(double cx, double cy, double radius, double startDegrees,
        double sweepDegrees)
    {
        double start = startDegrees * Math.PI / 180;
        double end = (startDegrees + sweepDegrees) * Math.PI / 180;
        var from = new Point(cx + radius * Math.Sin(start), cy - radius * Math.Cos(start));
        var to = new Point(cx + radius * Math.Sin(end), cy - radius * Math.Cos(end));
        var arc = new StreamGeometry();
        using (StreamGeometryContext context = arc.Open())
        {
            context.BeginFigure(from, false, false);
            context.ArcTo(to, new Size(radius, radius), 0, sweepDegrees > 180,
                SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        return arc;
    }

    

    private void DrawEyes(DrawingContext dc, double cx, double cy, double radius, double t)
    {
        // Mesures d'origine, en fraction du diamètre du corps : 16 × 39 px et
        // 44 px entre les centres pour un corps de 152 px.
        double eyeWidth = radius * 0.21;
        double eyeHeight = radius * 0.513;

        double scaleY = 1;
        double shiftX = 0;
        double shiftY = 0;

        switch (_state)
        {
            case OrbState.Listening:
                // Le haut des yeux monte de 7 px, le bas ne bouge pas.
                eyeHeight = radius * 0.618;
                shiftY = -radius * 0.046;
                break;
            case OrbState.Talking:
                // Plus petits pendant qu'il parle, le haut en place.
                eyeHeight = radius * 0.316;
                shiftY = -radius * 0.0985;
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
    /// Gardé pour les appelants historiques : les couleurs de la boule sont
    /// désormais mesurées état par état (voir <see cref="Palette"/>).
    /// </summary>
    public static Color Accent { get; set; } = Color.FromRgb(0x1F, 0x4F, 0xA8);

    private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
        (byte)(from.R + (to.R - from.R) * amount),
        (byte)(from.G + (to.G - from.G) * amount),
        (byte)(from.B + (to.B - from.B) * amount));

    private static readonly Color AlertColor = Color.FromRgb(0xE5, 0x48, 0x4D);

    /// <summary>
    /// Les couleurs mesurées sur les captures d'origine : bleu au repos, bleu
    /// plus clair à l'écoute, vert quand il parle, ambre quand il réfléchit,
    /// rouge en cas de panne. Chaque état donne son départ (côté sombre, bas
    /// gauche) et son arrivée (côté clair, bas droite).
    /// </summary>
    private static (Color Light, Color Mid, Color Deep) Palette(OrbState state) => state switch
    {
        OrbState.Alert => Body(0xFFC9C3, 0xC8352B),
        OrbState.Listening => Body(0x4F86B5, 0x3A6DAE),
        OrbState.Talking => Body(0x60B486, 0x2B844F),
        OrbState.Thinking => Body(0xE7B14C, 0xDEA846),
        // Ajusté sur les cinq points de contrôle de la capture d'origine :
        // écart maximal de 3 par canal, pour une tolérance de 6.
        _ => Body(0x2D7AAA, 0x2152AB),
    };

    /// <summary>La palette d'un état, pour les tests : chaque état a la sienne.</summary>
    internal static (Color Light, Color Mid, Color Deep) ColorsFor(OrbState state) => Palette(state);

    /// <summary>Le dégradé du corps : arrivée claire, milieu mêlé, départ sombre.</summary>
    private static (Color Light, Color Mid, Color Deep) Body(int end, int start)
    {
        Color light = Hex(end);
        Color deep = Hex(start);
        return (light, Mix(deep, light, 0.5), deep);
    }

    private static Color Hex(int rgb) =>
        Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>Le reflet, mesuré lui aussi sur les captures d'origine.</summary>
    private static Color Shine(OrbState state) => state switch
    {
        OrbState.Listening => Hex(0x8CA4C8),
        OrbState.Talking => Hex(0x84B889),
        OrbState.Thinking => Hex(0xE6C17B),
        OrbState.Alert => Hex(0xFFE0DB),
        _ => Color.FromRgb(0xFF, 0xFF, 0xFF),
    };

    /// <summary>Le fondu entre deux états : 200 ms, pas un changement brutal.</summary>
    private (Color Light, Color Mid, Color Deep) Colors()
    {
        (Color Light, Color Mid, Color Deep) current = Palette(_state);
        if (Still || _transition >= 1)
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
