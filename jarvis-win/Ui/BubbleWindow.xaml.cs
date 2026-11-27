using System.Windows;
using System.Windows.Threading;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// La bulle de bureau : une réponse courte, posée à côté de la boule, du côté
/// où il y a la place. Elle disparaît seule.
/// </summary>
public partial class BubbleWindow : Window
{
    private readonly DispatcherTimer _timer;

    public BubbleWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.5) };
        _timer.Tick += (_, _) => Hide();
        MouseLeftButtonUp += (_, _) => { Hide(); OpenRequested?.Invoke(); };
    }

    public event Action? OpenRequested;

    public void ShowText(string text, Rect orb, Rect area)
    {
        string preview = TextClean.Plain(text);
        Message.Text = preview.Length <= 260 ? preview : preview[..257] + "…";
        _area = area.Width > 0 ? area : SystemParameters.WorkArea;
        Show();
        Place(orb);
        _timer.Stop();
        _timer.Start();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (IsVisible)
        {
            Place(_anchor);
        }
    }

    private Rect _anchor;
    private Rect _area;

    private void Place(Rect orb)
    {
        _anchor = orb;
        Rect area = _area.Width > 0 ? _area : SystemParameters.WorkArea;
        UpdateLayout();
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        double right = orb.Right + 10;
        double left = orb.Left - width - 10;
        double x = right + width <= area.Right ? right : Math.Max(area.Left + 4, left);
        double y = Math.Max(area.Top + 4, Math.Min(orb.Bottom - height, area.Bottom - height - 4));
        Left = x;
        Top = y;
    }
}
