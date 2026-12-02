using System.Windows;
using System.Windows.Threading;

namespace Jarvis.Ui;

/// <summary>Rappel du soir : les devoirs à rendre demain, posé en bas à droite.</summary>
public partial class ReminderWindow : Window
{
    private readonly DispatcherTimer _timer;

    public ReminderWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
        _timer.Tick += (_, _) => Close();
        Later.Click += (_, _) => Close();
        Open.Click += (_, _) => { OpenRequested?.Invoke(); Close(); };
    }

    public event Action? OpenRequested;

    public void ShowReminder(string heading, string body)
    {
        Heading.Text = heading;
        Body.Text = body;
        Show();
        Place();
        // Le rappel glisse depuis le bas de l'écran.
        Motion.SlideIn(CardRoot, 24);
        _timer.Start();
    }

    private void Place()
    {
        Rect area = SystemParameters.WorkArea;
        UpdateLayout();
        Left = Math.Max(area.Left + 8, area.Right - ActualWidth - 8);
        Top = Math.Max(area.Top + 8, area.Bottom - ActualHeight - 8);
    }
}
