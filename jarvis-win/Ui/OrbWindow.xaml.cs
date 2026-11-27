using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>La boule posée sur le bureau : on la déplace, on clique pour ouvrir.</summary>
public partial class OrbWindow : Window
{
    private readonly AppConfig _config;
    private readonly Action _open;
    private readonly Action _settings;
    private readonly Action _talk;
    private readonly Action _quit;
    private readonly Action<bool> _focus;
    private readonly Action? _board;
    private Point _grabOffset;
    private double _dragStartLeft;
    private double _dragStartTop;
    private bool _dragging;
    private bool _moved;

    public OrbWindow(AppConfig config, Action open, Action settings, Action talk, Action quit,
        Action<bool> focus, Action? board = null)
    {
        InitializeComponent();
        _config = config;
        _open = open;
        _settings = settings;
        _talk = talk;
        _quit = quit;
        _focus = focus;
        _board = board;

        ApplyLook();
        BuildMenu();

        Root.MouseLeftButtonDown += OnMouseDown;
        Root.MouseMove += OnMouseMove;
        Root.MouseLeftButtonUp += OnMouseUp;
        Root.MouseRightButtonUp += (_, e) =>
        {
            Root.ContextMenu!.PlacementTarget = Root;
            Root.ContextMenu.IsOpen = true;
            e.Handled = true;
        };

        Loaded += (_, _) =>
        {
            RestorePosition();
            StartTopmostWatch();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLongPtr(handle, GwlExStyle).ToInt32();
        exStyle = (exStyle | WsExToolWindow) & ~WsExAppWindow;
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(exStyle));
    }

    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExAppWindow = 0x00040000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    /// <summary>
    /// Un jeu ou une vidéo plein écran peut passer devant une fenêtre « toujours
    /// au-dessus ». On la remet au premier plan sans lui voler le focus.
    /// </summary>
    private void StartTopmostWatch()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
        timer.Tick += (_, _) =>
        {
            if (!IsVisible || _dragging)
            {
                return;
            }
            IntPtr handle = new WindowInteropHelper(this).Handle;
            SetWindowPos(handle, HwndTopmost, 0, 0, 0, 0,
                SwpNoMove | SwpNoSize | SwpNoActivate);
        };
        timer.Start();
    }

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoActivate = 0x0010;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y,
        int width, int height, uint flags);

    public void ApplyLook()
    {
        _config.Ui.OrbSize = Math.Clamp(_config.Ui.OrbSize, 40, 120);
        // OrbSize est le diamètre visible ; 16 DIP de marge laissent respirer l'ombre.
        Width = _config.Ui.OrbSize + 32;
        Height = _config.Ui.OrbSize + 32;
        Orb.Margin = new Thickness(16);
        Orb.InvalidateVisual();
    }

    public void SetState(OrbState state) => Orb.State = state;

    public void SetProgress(double progress)
    {
        Orb.Progress = progress;
        Orb.InvalidateVisual();
    }

    public Rect ScreenBounds => new(Left, Top, ActualWidth, ActualHeight);

    /// <summary>Zone utile de l'écran qui porte la boule, en pixels indépendants.</summary>
    public Rect MonitorArea => WorkArea();

    private void BuildMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Ouvrir Jarvis", _open));
        menu.Items.Add(Item("Parler", _talk));
        if (_board is not null)
        {
            menu.Items.Add(Item("Tableau blanc", _board));
        }
        menu.Items.Add(Item("Minuteur 25 min", () => _focus(true)));
        menu.Items.Add(Item("Arrêter le minuteur", () => _focus(false)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Réglages", _settings));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Quitter", _quit));
        Root.ContextMenu = menu;
    }

    private static MenuItem Item(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void RestorePosition()
    {
        Rect area = WorkArea();
        double x = double.IsNaN(_config.Ui.OrbX) ? area.Right - Width - 16 : _config.Ui.OrbX;
        double y = double.IsNaN(_config.Ui.OrbY) ? area.Bottom - Height - 16 : _config.Ui.OrbY;

        // Une position enregistrée sur un écran débranché revient au coin.
        if (x < area.Left - Width || x > area.Right || y < area.Top - Height || y > area.Bottom)
        {
            x = area.Right - Width - 16;
            y = area.Bottom - Height - 16;
        }
        PlaceWithinWorkArea(x, y);
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }
        // Stocker le point de prise en coordonnées écran physiques évite le saut à 125/150 % DPI.
        _grabOffset = PointToScreen(e.GetPosition(this));
        _dragStartLeft = Left;
        _dragStartTop = Top;
        _dragging = true;
        _moved = false;
        Root.CaptureMouse();
        Cursor = Cursors.SizeAll;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }
        Point screen = PointToScreen(e.GetPosition(this));
        double x = _dragStartLeft + (screen.X - _grabOffset.X) / GetDpiScaleX();
        double y = _dragStartTop + (screen.Y - _grabOffset.Y) / GetDpiScaleY();
        PlaceWithinWorkArea(x, y);
        _moved = Math.Abs(screen.X - _grabOffset.X) > 2 || Math.Abs(screen.Y - _grabOffset.Y) > 2;
    }

    private double GetDpiScaleX() => GetDpiScale();

    private double GetDpiScaleY() => GetDpiScale();

    /// <summary>
    /// Facteur d'échelle déduit de la taille réelle de la fenêtre : la seule
    /// mesure fiable quand le système, WPF et l'écran ne s'accordent pas sur le DPI.
    /// </summary>
    private double GetDpiScale()
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero && Width > 0)
        {
            GetWindowRect(handle, out NativeRect rect);
            double physical = rect.Right - rect.Left;
            if (physical > 0)
            {
                return physical / Width;
            }
        }
        double fallback = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return fallback > 0 ? fallback : 1;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    /// <summary>
    /// Zone utile du moniteur en DIP. <see cref="SystemParameters.WorkArea"/>
    /// reste à l'échelle système (96 ppp) : sur un écran à 150 %, la boule
    /// atterrissait hors de l'écran, invisible.
    /// </summary>
    private Rect WorkArea()
    {
        try
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            IntPtr monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
            var info = new MonitorInfo { cbSize = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
            {
                double scale = GetDpiScale();
                return new Rect(
                    info.rcWork.Left / scale,
                    info.rcWork.Top / scale,
                    (info.rcWork.Right - info.rcWork.Left) / scale,
                    (info.rcWork.Bottom - info.rcWork.Top) / scale);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // API indisponible : on garde l'ancien calcul.
        }
        return SystemParameters.WorkArea;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
    }

    private const uint MonitorDefaultToNearest = 0x00000002;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    private void PlaceWithinWorkArea(double x, double y)
    {
        Rect area = WorkArea();
        Left = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - Width));
        Top = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - Height));
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }
        _dragging = false;
        Root.ReleaseMouseCapture();
        Cursor = Cursors.Hand;
        if (_moved)
        {
            PlaceWithinWorkArea(Left, Top);
            _config.Ui.OrbX = Left;
            _config.Ui.OrbY = Top;
            _config.Save();
        }
        else
        {
            _open();
        }
    }
}
