using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// L'aura et la souris de Jarvis. L'aura est une bande de 18 pixels sur chaque
/// bord, au dégradé brusque : présente, mais qui ne mange pas l'écran. La fenêtre
/// laisse passer les clics et ne prend jamais le focus.
/// </summary>
public sealed class DesktopOverlay : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const double Band = 26;

    private readonly Grid _edgeLayer;
    private readonly Rectangle[] _edges;
    private readonly JarvisPointer _pointer;
    private readonly DispatcherTimer _tick;
    private readonly DispatcherTimer _follow;
    private readonly DispatcherTimer _idle;
    private double _time;
    private double _brightness;
    private bool _lit;

    public DesktopOverlay()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        _edges =
        [
            new Rectangle { Width = Band, HorizontalAlignment = HorizontalAlignment.Left },
            new Rectangle { Width = Band, HorizontalAlignment = HorizontalAlignment.Right },
            new Rectangle { Height = Band, VerticalAlignment = VerticalAlignment.Top },
            new Rectangle { Height = Band, VerticalAlignment = VerticalAlignment.Bottom },
        ];
        _edgeLayer = new Grid { Opacity = 0, IsHitTestVisible = false };
        foreach (Rectangle edge in _edges)
        {
            edge.IsHitTestVisible = false;
            _edgeLayer.Children.Add(edge);
        }

        _pointer = new JarvisPointer { Visibility = Visibility.Collapsed };
        var layer = new Canvas { IsHitTestVisible = false };
        layer.Children.Add(_pointer);

        var root = new Grid { IsHitTestVisible = false };
        root.Children.Add(_edgeLayer);
        root.Children.Add(layer);
        Content = root;

        _tick = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33),
        };
        _tick.Tick += (_, _) => Animate();

        _follow = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _follow.Tick += (_, _) => FollowCursor();

        _idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        _idle.Tick += (_, _) =>
        {
            _idle.Stop();
            _lit = false;
        };
    }

    /// <summary>Jarvis regarde l'écran, clique ou tape : les bords s'allument.</summary>
    public void Flash(DesktopActivity activity)
    {
        SetAurora(activity);
        _pointer.Appear();
        _lit = true;
        _brightness = Math.Max(_brightness, 0.4);
        if (!IsVisible)
        {
            Show();
        }
        Topmost = true;
        _idle.Stop();
        _idle.Start();
        if (!_tick.IsEnabled)
        {
            _tick.Start();
        }
        if (!_follow.IsEnabled)
        {
            _follow.Start();
        }
        FollowCursor();
    }

    /// <summary>Un clic de Jarvis : l'onde part de là où il a cliqué.</summary>
    public void Pulse(int x, int y)
    {
        Flash(DesktopActivity.Mouse);
        Point local = PointFromScreen(new Point(x, y));
        Canvas.SetLeft(_pointer, local.X - 20);
        Canvas.SetTop(_pointer, local.Y - 20);
        _pointer.Pulse();
    }

    private void SetAurora(DesktopActivity activity)
    {
        (Color first, Color second) = activity switch
        {
            DesktopActivity.Mouse =>
                (Color.FromRgb(0x1D, 0x5B, 0xFF), Color.FromRgb(0x74, 0xDA, 0xFF)),
            DesktopActivity.Typing =>
                (Color.FromRgb(0x4A, 0x5C, 0xE8), Color.FromRgb(0xA5, 0x7C, 0xFF)),
            _ =>
                (Color.FromRgb(0x49, 0x8B, 0xFF), Color.FromRgb(0x4B, 0xD8, 0xE4)),
        };
        // Dégradé brusque : dense sur le bord, déjà presque éteint au tiers de la
        // bande, pour une présence qu'on remarque sans qu'elle mange l'écran.
        Color top = Color.FromArgb(150, first.R, first.G, first.B);
        Color middle = Color.FromArgb(70, second.R, second.G, second.B);
        Color tail = Color.FromArgb(24, first.R, first.G, first.B);
        Color gone = Color.FromArgb(0, first.R, first.G, first.B);
        var stops = new GradientStopCollection
        {
            new(top, 0),
            new(middle, 0.22),
            new(tail, 0.5),
            new(gone, 0.78),
        };
        stops.Freeze();

        // Chaque bord reçoit un dégradé qui s'éteint vers l'intérieur de l'écran.
        _edges[0].Fill = Freeze(stops, new Point(0, 0), new Point(1, 0));
        _edges[1].Fill = Freeze(stops, new Point(1, 0), new Point(0, 0));
        _edges[2].Fill = Freeze(stops, new Point(0, 0), new Point(0, 1));
        _edges[3].Fill = Freeze(stops, new Point(0, 1), new Point(0, 0));
    }

    private static LinearGradientBrush Freeze(GradientStopCollection stops, Point from, Point to)
    {
        var brush = new LinearGradientBrush(stops, from, to);
        brush.Freeze();
        return brush;
    }

    private void Animate()
    {
        _time += 0.033;
        _brightness = _lit
            ? Math.Min(1, _brightness + 0.16)
            : Math.Max(0, _brightness - 0.045);
        double wave = 0.5 + 0.5 * Math.Sin(_time * 2.4);
        _edgeLayer.Opacity = _brightness * (0.62 + 0.22 * wave);
        if (!_lit && _brightness <= 0.01)
        {
            _tick.Stop();
            _follow.Stop();
            _pointer.Visibility = Visibility.Collapsed;
            Hide();
        }
    }

    private void FollowCursor()
    {
        if (!GetCursorPos(out Point32 cursor))
        {
            return;
        }
        Point local = PointFromScreen(new Point(cursor.X, cursor.Y));
        Canvas.SetLeft(_pointer, local.X - 20);
        Canvas.SetTop(_pointer, local.Y - 20);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int style = GetWindowLongPtr(handle, GwlExStyle).ToInt32();
        style |= WsExTransparent | WsExToolWindow | WsExNoActivate;
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(style));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point32 point);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr handle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr handle, int index, IntPtr value);
}

/// <summary>
/// La souris de Jarvis : une pastille bleue cerclée de blanc, posée sur un halo
/// diffus, avec une onde à chaque clic. Rien à voir avec la flèche de Windows.
/// </summary>
public sealed class JarvisPointer : FrameworkElement
{
    private static readonly Color Blue = Color.FromRgb(0x2E, 0x6B, 0xFF);
    private static readonly Color Light = Color.FromRgb(0x9A, 0xCC, 0xFF);

    private readonly DispatcherTimer _pulseTimer;
    private double _pulse = -1;

    public JarvisPointer()
    {
        Width = 44;
        Height = 44;
        IsHitTestVisible = false;
        _pulseTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(28),
        };
        _pulseTimer.Tick += (_, _) =>
        {
            _pulse += 0.028 / 0.5;
            if (_pulse >= 1)
            {
                _pulse = -1;
                _pulseTimer.Stop();
            }
            InvalidateVisual();
        };
    }

    public void Appear()
    {
        Visibility = Visibility.Visible;
        InvalidateVisual();
    }

    public void Pulse()
    {
        _pulse = 0;
        _pulseTimer.Start();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var center = new Point(20, 20);

        if (_pulse >= 0)
        {
            double radius = 12 + 22 * _pulse;
            byte alpha = (byte)Math.Round(150 * (1 - _pulse));
            dc.DrawEllipse(null,
                new Pen(new SolidColorBrush(Color.FromArgb(alpha, Blue.R, Blue.G, Blue.B)), 2), center,
                radius, radius);
        }

        var halo = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb(70, Light.R, Light.G, Light.B), 0),
                new GradientStop(Color.FromArgb(0, Light.R, Light.G, Light.B), 1),
            },
        };
        dc.DrawEllipse(halo, null, center, 20, 20);

        // Anneau blanc, disque bleu, point clair : une cible nette, moderne.
        var ring = new Pen(new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)), 2.4);
        ring.Freeze();
        dc.DrawEllipse(null, ring, center, 12, 12);

        var fill = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Light, 0),
                new GradientStop(Blue, 0.75),
            },
        };
        dc.DrawEllipse(fill, null, center, 9, 9);
        dc.DrawEllipse(Brushes.White, null, center, 2.8, 2.8);
    }
}
