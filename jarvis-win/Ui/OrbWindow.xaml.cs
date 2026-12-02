using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
    private MenuItem? _timerItem;
    private bool _timerOn;
    private DateTime _openedAt = DateTime.MinValue;
    private bool _pressed;
    private Point _pressPoint;

    /// <summary>
    /// Le clic est lu au niveau de Windows, pas seulement par WPF : le tout
    /// premier clic sur une fenêtre qui n'a pas encore le focus sert d'abord
    /// à l'activer, et WPF le laissait parfois tomber. Le message brut arrive
    /// toujours, même fenêtre inactive, donc l'ouverture ne dépend plus de
    /// l'activation.
    /// </summary>
    private IntPtr OnOrbMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        switch (msg)
        {
            case 0x0201: // WM_LBUTTONDOWN
                _pressed = true;
                GetCursorPos(out Pointeur depart);
                _pressPoint = new Point(depart.X, depart.Y);
                break;
            case 0x0202: // WM_LBUTTONUP
                GetCursorPos(out Pointeur arrivee);
                // Windows consomme parfois l'appui pour activer la fenêtre : le
                // relâchement, lui, arrive toujours. Sans appui connu, le
                // relâchement vaut clic (sans glisser, il n'y a pas de capture).
                bool pose = !_pressed
                    || (Math.Abs(arrivee.X - _pressPoint.X) <= 5 && Math.Abs(arrivee.Y - _pressPoint.Y) <= 5);
                _pressed = false;
                // Un vrai glisser déplace la boule : seul un clic posé ouvre.
                if (pose)
                {
                    OpenFromOrb();
                }
                break;
            case 0x0204: // WM_RBUTTONUP : le menu reste à WPF
                _pressed = false;
                break;
        }
        return IntPtr.Zero;
    }

    private void OpenFromOrb()
    {
        // WPF et Windows voient le même clic : une seule ouverture.
        if ((DateTime.UtcNow - _openedAt).TotalMilliseconds < 400)
        {
            return;
        }
        _openedAt = DateTime.UtcNow;
        _open();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Pointeur
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Pointeur point);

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

        // La boule ne prend jamais le focus : elle apparaissait au démarrage
        // en volant le clavier à l'application en cours. Le clic n'a donc plus
        // d'activation à faire, et donc plus de clic à perdre.
        ShowActivated = false;

        ApplyLook();
        BuildMenu();

        // Posé une fois pour toutes : il ne devenait « main » qu'après le
        // premier glisser, donc une boule cliquable s'annonçait en flèche.
        Root.Cursor = Cursors.Hand;

        // Fond de 150 ms à l'apparition et à la disparition, coupé si les
        // animations du système sont désactivées.
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                return;
            }
            BeginAnimation(OpacityProperty, null);
            if (!Motion.Enabled)
            {
                Opacity = 1;
                return;
            }
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1,
                TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            });
        };

        Root.MouseLeftButtonDown += OnMouseDown;
        Root.MouseMove += OnMouseMove;
        Root.MouseLeftButtonUp += OnMouseUp;
        Root.MouseRightButtonUp += (_, e) =>
        {
            Root.ContextMenu!.PlacementTarget = Root;
            Root.ContextMenu.IsOpen = true;
            e.Handled = true;
        };

        Loaded += (_, _) => StartTopmostWatch();


    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLongPtr(handle, GwlExStyle).ToInt32();
        // Jamais activable : une fenêtre inactive se fait confisquer le premier
        // clic par Windows (activation), ce qui rendait un clic sur quatre
        // silencieux au démarrage. La boule n'utilise pas le clavier.
        exStyle = (exStyle | WsExToolWindow | WsExNoActivate) & ~WsExAppWindow;
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(exStyle));
        HwndSource.FromHwnd(handle)?.AddHook(OnOrbMessage);

        // Placée avant d'être affichée : la boule ne saute plus de sa position
        // de création à celle enregistrée pendant les premières images, où un
        // clic arrivé entre les deux tombait à côté.
        RestorePosition();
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

    /// <summary>La boule s'efface en 150 ms, puis disparaît.</summary>
    public new void Hide()
    {
        if (!IsVisible)
        {
            return;
        }
        if (!Motion.Enabled)
        {
            base.Hide();
            return;
        }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
        };
        fade.Completed += (_, _) =>
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            base.Hide();
        };
        BeginAnimation(OpacityProperty, fade);
    }

    public void ApplyLook()
    {
        // 48 px minimum : à 40, les yeux font moins de quatre pixels de large
        // et la boule n'exprime plus rien.
        _config.Ui.OrbSize = Math.Clamp(_config.Ui.OrbSize, 48, 120);
        // OrbSize est le diamètre visible ; 16 DIP de marge laissent respirer l'ombre.
        Width = _config.Ui.OrbSize + 32;
        Height = _config.Ui.OrbSize + 32;
        Orb.Margin = new Thickness(16);
        Orb.InvalidateVisual();
    }

    public void SetState(OrbState state)
    {
        // Une panne secoue la boule : on voit que quelque chose ne répond pas.
        if (state == OrbState.Alert && Orb.State != OrbState.Alert)
        {
            Motion.Shake(Root);
        }
        // Le réveil fait rebondir la boule une fois.
        if (state == OrbState.Listening && Orb.State == OrbState.Idle)
        {
            Motion.Bounce(Root);
        }
        Orb.State = state;
    }

    public void SetProgress(double progress)
    {
        // Fin du minuteur : la boule rebondit pour signaler que c'est fini.
        if (Orb.Progress > 0.01 && progress <= 0.001)
        {
            Motion.Bounce(Root);
        }
        Orb.Progress = progress;
        Orb.InvalidateVisual();

        // Le temps restant, en clair, dans la pastille sous la boule.
        if (progress < 0)
        {
            TimerPill.Visibility = Visibility.Collapsed;
            return;
        }
        var remaining = TimeSpan.FromSeconds(Math.Max(0, progress) * 25 * 60);
        TimerText.Text = $"{(int)remaining.TotalMinutes}:{remaining.Seconds:00}";
        TimerPill.Visibility = Visibility.Visible;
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
        // Une seule entrée, cochée quand le minuteur tourne : deux lignes
        // affichées en permanence ne disaient pas laquelle était active.
        _timerItem = Item("Minuteur 25 min", ToggleTimer);
        _timerItem.IsCheckable = true;
        menu.Items.Add(_timerItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Réglages", _settings));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Quitter", _quit));
        Root.ContextMenu = menu;
    }

    private void ToggleTimer()
    {
        _timerOn = !_timerOn;
        if (_timerItem is not null)
        {
            _timerItem.IsChecked = _timerOn;
        }
        _focus(_timerOn);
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

        // Une position enregistrée sur un écran débranché revient au coin ;
        // une position valide sur un second écran doit y rester. L'ancien code
        // prenait la zone du moniteur courant, donc celle du principal au
        // démarrage : la boule du second écran revenait dans le coin à chaque
        // lancement.
        Rect target = WorkAreaAt(x + Width / 2, y + Height / 2);
        if (x < target.Left - Width || x > target.Right || y < target.Top - Height || y > target.Bottom)
        {
            x = target.Right - Width - 16;
            y = target.Bottom - Height - 16;
        }
        PlaceWithinWorkArea(x, y);
    }

    /// <summary>
    /// La zone utile du moniteur qui porte ce point, ou celle du moniteur
    /// courant s'il est introuvable.
    /// </summary>
    private Rect WorkAreaAt(double x, double y)
    {
        try
        {
            double scale = GetDpiScale();
            var point = new NativePoint
            {
                X = (int)Math.Round(x * scale),
                Y = (int)Math.Round(y * scale),
            };
            IntPtr monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
            var info = new MonitorInfo { cbSize = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
            {
                return new Rect(
                    info.rcWork.Left / scale,
                    info.rcWork.Top / scale,
                    (info.rcWork.Right - info.rcWork.Left) / scale,
                    (info.rcWork.Bottom - info.rcWork.Top) / scale);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // API indisponible : le moniteur courant fait l'affaire.
        }
        return WorkArea();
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
        Root.Cursor = Cursors.SizeAll;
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
        // Seuil en DIP, pas en pixels physiques : à 2 px physiques (1,3 DIP à
        // 150 %), une main qui tremble ouvrait un glisser et n'ouvrait plus la
        // fenêtre.
        _moved |= Math.Abs((screen.X - _grabOffset.X) / GetDpiScaleX()) > 4 ||
                  Math.Abs((screen.Y - _grabOffset.Y) / GetDpiScaleY()) > 4;
        // La boule s'incline d'au plus 5° dans le sens du glisser.
        Motion.Tilt(Root, Math.Clamp((x - _dragStartLeft) / 3, -5, 5));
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
    private struct NativePoint
    {
        public int X;
        public int Y;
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

    private const int WsExNoActivate = 0x08000000;

    private const uint MonitorDefaultToNearest = 0x00000002;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    private void PlaceWithinWorkArea(double x, double y)
    {
        // Le moniteur visé, pas celui de la position actuelle : la boule peut
        // traverser un second écran d'un seul geste.
        Rect area = WorkAreaAt(x + Width / 2, y + Height / 2);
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
        Root.Cursor = Cursors.Hand;
        // Elle se redresse quand on la lâche.
        Motion.Tilt(Root, 0);
        if (_moved)
        {
            PlaceWithinWorkArea(Left, Top);
            _config.Ui.OrbX = Left;
            _config.Ui.OrbY = Top;
            _config.Save();
        }
        else
        {
            OpenFromOrb();
        }
    }
}
