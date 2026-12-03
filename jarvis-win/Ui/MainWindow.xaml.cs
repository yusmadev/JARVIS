using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

public partial class MainWindow : Window
{
    private readonly AppConfig _config;
    private ChatPage _chatPage = null!;
    private SchedulePage _schedulePage = null!;
    private HomeworkPage _homeworkPage = null!;
    private NotesPage _notesPage = null!;
    private RevisionPage _revisionPage = null!;
    private SettingsPage _settingsPage = null!;
    private bool _allowClose;
    private bool _maximizedToWorkArea;
    private Rect _restoreBounds;
    private int _pageIndex;
    private bool _railHidden;
    private readonly double _preferredWidth;
    private readonly double _preferredHeight;

    public MainWindow(AppConfig config, SecretStore secrets, Voice voice, ChatService chat,
        RevisionStore revision, EntService ent, Action micToggle, Action appearanceChanged,
        Action entLogin, Func<uint, uint, bool> updateHotkey, WakeWord? wake = null,
        Action<bool>? wakeToggled = null, McpHost? mcp = null,
        Func<CancellationToken, Task<string?>>? quizListen = null)
    {
        InitializeComponent();
        _config = config;
        _preferredWidth = Width;
        _preferredHeight = Height;
        // La version n'est plus dans la barre de titre (information de
        // développeur) : elle reste dans les propriétés du fichier et dans
        // Réglages → Diagnostic.
        _chatPage = new ChatPage(chat, micToggle, revision, ShowSettings);
        _schedulePage = new SchedulePage(ent, entLogin);
        _homeworkPage = new HomeworkPage(config, ent, entLogin);
        _notesPage = new NotesPage(ent, entLogin);
        _revisionPage = new RevisionPage(revision, voice, quizListen);
        _settingsPage = new SettingsPage(config, secrets, voice, ent, entLogin, appearanceChanged,
            updateHotkey, wake, wakeToggled, mcp);
        _settingsPage.KeysChanged += RefreshProvider;
        Host.Content = _chatPage;

        Loaded += (_, _) =>
        {
            FitToWorkArea();
            MoveIndicator(animate: false);
            Motion.DrawRule(_chatPage.FindName("TitleRule") as Border);
        };
        NavHost.SizeChanged += (_, _) => MoveIndicator(animate: false);

        RefreshProvider();
        ApplyLook();
    }

    // La boule vit uniquement sur le bureau : la fenêtre n'a plus rien à recolorer.
    public void ApplyLook()
    {
    }

    /// <summary>
    /// À 125 % ou 150 %, la zone de travail logique rétrécit : une fenêtre de
    /// 1180 × 780 DIP ne tient plus sur un écran 1080p. On la ramène dans
    /// l'espace disponible, sans jamais descendre sous les minima. Le facteur
    /// sert aux captures de contrôle ; l'application utilise celui du système.
    /// </summary>
    internal void FitToWorkArea(double targetScale = 0)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        if (targetScale <= 0)
        {
            targetScale = dpi.DpiScaleX;
        }
        // WorkArea est déjà en DIP au facteur du moment : on le ramène au
        // facteur demandé pour simuler un autre pourcentage d'affichage.
        double ratio = dpi.DpiScaleX / targetScale;
        double width = SystemParameters.WorkArea.Width * ratio;
        double height = SystemParameters.WorkArea.Height * ratio;
        Width = Math.Min(_preferredWidth, Math.Max(MinWidth, width - 32));
        Height = Math.Min(_preferredHeight, Math.Max(MinHeight, height - 32));
    }

    public void ShowChat()
    {
        ChatNav.IsChecked = true;
        Host.Content = _chatPage;
        Present();
        _chatPage.FocusInput();
    }

    public void ShowSettings()
    {
        SettingsNav.IsChecked = true;
        Host.Content = _settingsPage;
        _settingsPage.Reload();
        Present();
    }

    public void RefreshHotkeyDisplay() => _settingsPage.RefreshHotkeyDisplay();

    public void RefreshWake() => _settingsPage.RefreshWake();

    /// <summary>Après une connexion à l'ENT : rafraîchit les pages qui en dépendent.</summary>
    internal void PreviewSettingsVoice()
    {
        ShowSettings();
        _settingsPage.Show("Voix");
    }

    internal void PreviewSettingsKeys()
    {
        ShowSettings();
        _settingsPage.ScrollToKeys();
    }

    internal void PreviewSettingsEnt()
    {
        ShowSettings();
        _settingsPage.ScrollToEnt();
    }

    internal void PreviewSettingsBottom()
    {
        ShowSettings();
        _settingsPage.ScrollToBottom();
    }

    internal void PreviewSettingsMoodle()
    {
        ShowSettings();
        _settingsPage.ScrollToMoodle();
    }

    internal void PreviewSettingsWake()
    {
        ShowSettings();
        _settingsPage.ScrollToWake();
    }

    internal void PreviewSettingsProfil()
    {
        ShowSettings();
        _settingsPage.Show("Profil");
    }

    internal void PreviewSettingsMicro()
    {
        ShowSettings();
        _settingsPage.Show("Voix");
    }

    internal void PreviewSettingsEcole()
    {
        ShowSettings();
        _settingsPage.Show("École");
    }

    internal void PreviewSettingsServices()
    {
        ShowSettings();
        _settingsPage.Show("Mémoire");
    }

    internal void PreviewSettingsPlugins()
    {
        ShowSettings();
        _settingsPage.ScrollToPlugins();
    }

    internal void PreviewSettingsCloud()
    {
        ShowSettings();
        _settingsPage.ScrollToCloud();
    }

    internal void PreviewSettingsAvance()
    {
        ShowSettings();
        _settingsPage.Show("Diagnostic");
    }

    /// <summary>Le panneau de réflexion, tel qu'il s'affiche pendant une tâche.</summary>
    internal void PreviewThinking()
    {
        ShowChat();
        _chatPage.PreviewThinking();
    }

    /// <summary>Le rail masqué, tel qu'il apparaît après Ctrl+B.</summary>
    internal void PreviewRailHidden()
    {
        ShowChat();
        if (!_railHidden)
        {
            ToggleRail();
        }
    }

    internal void PreviewSchedule(IReadOnlyList<EntDay> days)
    {
        ScheduleNav.IsChecked = true;
        Host.Content = _schedulePage;
        _schedulePage.Preview(days);
    }

    internal void PreviewRevision()
    {
        RevisionNav.IsChecked = true;
        Host.Content = _revisionPage;
        _revisionPage.PreviewSample();
    }

    internal void PreviewQuiz()
    {
        RevisionNav.IsChecked = true;
        Host.Content = _revisionPage;
        _revisionPage.PreviewQuiz(System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "jarvis-preview", "quiz"));
    }

    /// <summary>Le squelette d'attente, tel qu'il s'affiche pendant l'appel à l'ENT.</summary>
    internal void PreviewLoading()
    {
        HomeworkNav.IsChecked = true;
        Host.Content = _homeworkPage;
        _homeworkPage.PreviewLoading();
    }

    internal void PreviewHomework(IReadOnlyList<EntHomework> items)
    {
        HomeworkNav.IsChecked = true;
        Host.Content = _homeworkPage;
        _homeworkPage.Preview(items);
    }

    internal void PreviewNotes(IReadOnlyList<EntRecord> notes, IReadOnlyList<EntRecord> absences)
    {
        NotesNav.IsChecked = true;
        Host.Content = _notesPage;
        _notesPage.Preview(notes, absences);
    }

    public void OnEntConnected()
    {
        _settingsPage.RefreshEnt();
        _schedulePage.ForceReload();
        if (ReferenceEquals(Host.Content, _homeworkPage))
        {
            _ = _homeworkPage.RefreshAsync();
        }
        if (ReferenceEquals(Host.Content, _notesPage))
        {
            _ = _notesPage.RefreshAsync();
        }
    }

    /// <summary>
    /// Envoie un texte. <paramref name="open"/> est faux pour « Hey Jarvis » : la
    /// réponse est parlée et ajoutée à la discussion sans ouvrir la fenêtre.
    /// </summary>
    public Task SendAsync(string text, bool open = true, bool speak = true)
    {
        if (open)
        {
            ShowChat();
        }
        return _chatPage.SendAsync(text, speak);
    }

    public void NotifyMic(bool listening) => _chatPage.NotifyMic(listening);

    public void RefreshProvider()
    {
        ProviderText.Text = _chatPage.ProviderLabel();
        // La couleur dépend de la présence d'un fournisseur configuré, pas du
        // texte : au démarrage, le libellé n'est encore ni « Groq » ni « hors
        // ligne », et le point restait gris alors que les clés étaient bonnes.
        Dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,
            _chatPage.HasProvider() ? "Success" : "Muted");
    }

    public void AllowClose() => _allowClose = true;

    /// <summary>
    /// Raccourcis de la fenêtre : Ctrl+1…6 pour les pages, Ctrl+, pour les
    /// réglages, Ctrl+F pour la recherche du fil. Sans eux, tout passait par
    /// la souris.
    /// </summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.B:
                // Le rail peut disparaître : le même raccourci le replie et le rouvre.
                ToggleRail();
                e.Handled = true;
                break;
            case Key.D1 or Key.NumPad1:
                ChatNav.IsChecked = true;
                e.Handled = true;
                break;
            case Key.D2 or Key.NumPad2:
                ScheduleNav.IsChecked = true;
                e.Handled = true;
                break;
            case Key.D3 or Key.NumPad3:
                HomeworkNav.IsChecked = true;
                e.Handled = true;
                break;
            case Key.D4 or Key.NumPad4:
                NotesNav.IsChecked = true;
                e.Handled = true;
                break;
            case Key.D5 or Key.NumPad5:
                RevisionNav.IsChecked = true;
                e.Handled = true;
                break;
            case Key.D6 or Key.NumPad6:
                SettingsNav.IsChecked = true;
                e.Handled = true;
                break;
            case Key.OemComma:
                ShowSettings();
                e.Handled = true;
                break;
            case Key.F:
                ChatNav.IsChecked = true;
                _chatPage.FocusSearch();
                e.Handled = true;
                break;
        }
    }

    /// <summary>La fenêtre vient de se replier sur la boule : l'application prévient l'élève.</summary>
    public event Action? HiddenToOrb;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            // Se replier sans le dire laissait croire que Jarvis s'était arrêté.
            HiddenToOrb?.Invoke();
        }
        base.OnClosing(e);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr handle = new WindowInteropHelper(this).Handle;
        int rounded = 2;
        _ = DwmSetWindowAttribute(handle, 33, ref rounded, sizeof(int));

        // Sur un petit écran (portable 1366 × 768 en 150 %), la fenêtre doit tenir.
        Rect area = SystemParameters.WorkArea;
        Width = Math.Min(Width, area.Width - 32);
        Height = Math.Min(Height, area.Height - 32);
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void Present()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Show();
        Activate();
    }

    private void OnTitleBarDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleWorkAreaMaximize();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) => ToggleWorkAreaMaximize();

    private void ToggleWorkAreaMaximize()
    {
        if (_maximizedToWorkArea)
        {
            _maximizedToWorkArea = false;
            WindowState = WindowState.Normal;
            Left = _restoreBounds.Left;
            Top = _restoreBounds.Top;
            Width = _restoreBounds.Width;
            Height = _restoreBounds.Height;
            return;
        }

        _restoreBounds = new Rect(Left, Top, Width, Height);
        WindowState = WindowState.Normal;
        Rect work = SystemParameters.WorkArea;
        Left = work.Left;
        Top = work.Top;
        Width = work.Width;
        Height = work.Height;
        _maximizedToWorkArea = true;
    }

    private void OnCloseToOrb(object sender, RoutedEventArgs e) => Hide();

    /// <summary>
    /// Change de page : la pastille glisse, la page entre dans le sens du
    /// changement et son trait rouge se redessine.
    /// </summary>
    private void ShowPage(FrameworkElement page, int index)
    {
        bool same = ReferenceEquals(Host.Content, page);
        int direction = index >= _pageIndex ? 1 : -1;
        _pageIndex = index;
        Host.Content = page;
        if (!same)
        {
            Motion.PageIn(Host, direction);
        }
        Motion.DrawRule(page.FindName("TitleRule") as Border);
        MoveIndicator(animate: true);
    }

    /// <summary>
    /// Replie ou rouvre le rail de navigation. Replié, la page prend toute la
    /// largeur et la pastille disparaît avec lui ; rouverte, elle reprend sa
    /// place sous l'onglet courant. L'état ne dure que la session : ce n'est pas
    /// un réglage du profil.
    /// </summary>
    private void OnRailToggle(object sender, RoutedEventArgs e) => ToggleRail();

    private void ToggleRail()
    {
        _railHidden = !_railHidden;
        RailColumn.Width = _railHidden ? new GridLength(0) : new GridLength(232);
        Sidebar.Visibility = _railHidden ? Visibility.Collapsed : Visibility.Visible;
        // Le menu masqué disparaît tout à fait : le hamburger de la barre de
        // titre et Ctrl+B le rouvrent, sans languette sur le bord.
        string label = _railHidden ? "Afficher le menu" : "Masquer le menu";
        RailToggle.ToolTip = label + " (Ctrl+B)";
        AutomationProperties.SetName(RailToggle, label);
        // MoveIndicator cache déjà la pastille quand le rail est masqué.
        MoveIndicator(animate: false);
    }

    private void MoveIndicator(bool animate)
    {
        if (_railHidden)
        {
            // La pastille n'a plus de rail où glisser.
            NavIndicator.Visibility = Visibility.Collapsed;
            return;
        }

        FrameworkElement? active =
            ChatNav.IsChecked == true ? ChatNav
            : ScheduleNav.IsChecked == true ? ScheduleNav
            : HomeworkNav.IsChecked == true ? HomeworkNav
            : NotesNav.IsChecked == true ? NotesNav
            : RevisionNav.IsChecked == true ? RevisionNav
            : SettingsNav.IsChecked == true ? SettingsNav
            : null;
        if (active is null)
        {
            return;
        }

        NavIndicator.Visibility = Visibility.Visible;
        Point origin = active.TranslatePoint(new Point(0, 0), NavHost);
        Motion.SlideTo(NavIndicator, origin.Y, animate);
    }

    private void OnChatNav(object sender, RoutedEventArgs e)
    {
        if (_chatPage is null)
        {
            return;
        }
        ShowPage(_chatPage, 0);
        _chatPage.FocusInput();
    }

    private void OnScheduleNav(object sender, RoutedEventArgs e)
    {
        if (_schedulePage is null)
        {
            return;
        }
        ShowPage(_schedulePage, 1);
        _schedulePage.ForceReload();
    }

    private void OnHomeworkNav(object sender, RoutedEventArgs e)
    {
        if (_homeworkPage is null)
        {
            return;
        }
        ShowPage(_homeworkPage, 2);
        _ = _homeworkPage.RefreshAsync();
    }

    private void OnNotesNav(object sender, RoutedEventArgs e)
    {
        if (_notesPage is null)
        {
            return;
        }
        ShowPage(_notesPage, 3);
        _ = _notesPage.RefreshAsync();
    }

    private void OnRevisionNav(object sender, RoutedEventArgs e)
    {
        if (_revisionPage is null)
        {
            return;
        }
        ShowPage(_revisionPage, 4);
        _revisionPage.Reload();
    }

    private void OnSettingsNav(object sender, RoutedEventArgs e)
    {
        if (_settingsPage is null)
        {
            return;
        }
        ShowPage(_settingsPage, 5);
        _settingsPage.Reload();
        _settingsPage.RefreshEnt();
    }
}
