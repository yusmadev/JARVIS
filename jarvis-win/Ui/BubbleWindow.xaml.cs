using System.Windows;
using System.Windows.Media;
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
        More.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Hide();
            OpenRequested?.Invoke();
        };
    }

    public event Action? OpenRequested;

    public void ShowText(string text, Rect orb, Rect area)
    {
        string preview = TextClean.Plain(text);
        Message.Text = preview;
        More.Visibility = Visibility.Collapsed;
        _area = area.Width > 0 ? area : SystemParameters.WorkArea;
        Show();
        Place(orb);
        // Trois lignes au plus : au-delà, le texte se termine par « … » et
        // « Voir plus » ouvre la discussion.
        if (TrimToThreeLines())
        {
            More.Visibility = Visibility.Visible;
        }
        Place(orb);
        // La bulle grandit depuis 0,6 : on voit d'où elle vient.
        Motion.Grow(BubbleCard);
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Réduit le texte à trois lignes, avec des points de suspension.</summary>
    private bool TrimToThreeLines()
    {
        const double threeLines = 62;
        string full = Message.Text;
        UpdateLayout();
        if (Message.DesiredSize.Height <= threeLines)
        {
            return false;
        }

        int cut = full.Length;
        while (cut > 40)
        {
            cut = Math.Max(40, (int)(cut * 0.9));
            Message.Text = full[..cut].TrimEnd() + "…";
            Message.Measure(new Size(Message.ActualWidth, double.PositiveInfinity));
            if (Message.DesiredSize.Height <= threeLines)
            {
                return true;
            }
        }
        return true;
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
        bool onRight = right + width <= area.Right;
        double x = onRight ? right : Math.Max(area.Left + 4, left);
        double y = Math.Max(area.Top + 4, Math.Min(orb.Bottom - height, area.Bottom - height - 4));
        Left = x;
        Top = y;

        // La queue regarde la boule, et le cadre ne sort jamais de l'écran.
        Tail.HorizontalAlignment = onRight ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Tail.Margin = onRight ? new Thickness(-8, 0, 0, 0) : new Thickness(0, 0, -8, 0);
        Tail.RenderTransformOrigin = new Point(0.5, 0.5);
        Tail.RenderTransform = new ScaleTransform(onRight ? 1 : -1, 1);
    }
}
