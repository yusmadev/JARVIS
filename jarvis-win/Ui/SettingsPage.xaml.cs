using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// Les réglages, en dix sections : Profil, Modèle et clés, Voix,
/// Personnalité, École, Ordinateur, Apparence, Plugins, Mémoire et données,
/// Diagnostic. Cette page crée les sections et relaye ce dont l'application a
/// besoin ; chaque section vit dans un fichier de <c>Ui/Settings/</c>.
/// </summary>
public partial class SettingsPage : UserControl
{
    private readonly SettingsContext _context;
    private readonly KeysSection _keys;
    private readonly EntSection _ent;
    private readonly MoodleSection _moodle;
    private readonly VoiceSection _voice;
    private readonly WakeSection _wake;
    private readonly HotkeySection _hotkey;
    private readonly DiagnosticSection _diagnostic;
    private readonly AccountSection _account;
    private readonly AppearanceSection _appearance;
    private readonly PluginsSection _plugins;
    private bool _switching;
    private string _pane = "Profil";

    /// <summary>L'ordre du menu, pour savoir dans quel sens glisse une section.</summary>
    private static readonly string[] Panes =
    [
        "Profil", "Modèle", "Voix", "Personnalité", "École",
        "Ordinateur", "Apparence", "Plugins", "Mémoire", "Diagnostic",
    ];

    public SettingsPage(AppConfig config, SecretStore secrets, Voice voice, EntService ent,
        Action entLogin, Action appearanceChanged, Func<uint, uint, bool> updateHotkey,
        WakeWord? wake = null, Action<bool>? wakeToggled = null, McpHost? mcp = null)
    {
        InitializeComponent();
        _context = new SettingsContext(config, secrets, voice, ent, entLogin, updateHotkey,
            appearanceChanged, wake, wakeToggled, mcp);
        _keys = new KeysSection(this, _context);
        _ent = new EntSection(this, _context);
        _moodle = new MoodleSection(this, _context);
        _voice = new VoiceSection(this, _context);
        _wake = new WakeSection(this, _context);
        _hotkey = new HotkeySection(this, _context);
        _diagnostic = new DiagnosticSection(this, _context);
        _account = new AccountSection(this, _context);

        _context.KeysChanged += () => KeysChanged?.Invoke();

        // L'ordre compte : l'ENT remplit le prénom et la classe quand ils sont
        // vides, puis l'identité impose ce que l'élève a saisi lui-même.
        _ent.Bind();
        new IdentitySection(this, _context).Bind();
        new PersonaSection(this, _context).Bind();
        new LinksSection(this, _context).Bind();
        _account.Bind();
        _keys.Bind();
        _moodle.Bind();
        _voice.Bind();
        _appearance = new AppearanceSection(this, _context);
        _appearance.Bind();
        new ComputerSection(this, _context).Bind();
        new MemorySection(this, _context).Bind();
        new CloudSection(this, _context).Bind();
        _plugins = new PluginsSection(this, _context);
        _plugins.Bind();
        new CoursesSection(this, _context).Bind();
        _wake.Bind();
        _diagnostic.Bind();
        _hotkey.Bind();
    }

    public event Action? KeysChanged;

    /// <summary>Les services et les rappels partagés par les sections (tests inclus).</summary>
    internal SettingsContext Context => _context;

    /// <summary>L'indication des clés, mise à jour quand une clé est enregistrée ailleurs.</summary>
    internal void UpdateKeyHints() => _keys.UpdateHints();

    /// <summary>Relit ce qui a pu changer en dehors des réglages (clés, ENT, voix).</summary>
    public void Reload()
    {
        _keys.Reload();
        _moodle.Reload();
        _voice.Reload();
        _ent.Refresh();
        _keys.UpdateHints();
        _voice.Refresh();
        _wake.Refresh();
        _account.Refresh();
    }

    public void RefreshEnt() => _ent.Refresh();

    public void RefreshWake() => _wake.Refresh();

    public void RefreshHotkeyDisplay() => _hotkey.RefreshFromSystem();

    // ---- Les dix sections -------------------------------------------------

    /// <summary>Les boutons du menu, dans l'ordre des sections.</summary>
    private RadioButton[] NavButtons =>
    [
        NavProfil, NavModele, NavVoix, NavPersonnalite, NavEcole,
        NavOrdinateur, NavApparence, NavPlugins, NavMemoire, NavDiagnostic,
    ];

    /// <summary>Un seul gestionnaire : chaque bouton porte sa section en Tag.</summary>
    private void OnSectionNav(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string pane })
        {
            Show(pane);
        }
    }

    // ---- Thème et plug-ins, relayés aux sections --------------------------

    private void OnThemeSystem(object sender, RoutedEventArgs e) => _appearance?.Mode("system");

    private void OnThemeLight(object sender, RoutedEventArgs e) => _appearance?.Mode("light");

    private void OnThemeDark(object sender, RoutedEventArgs e) => _appearance?.Mode("dark");

    private void OnPluginsAll(object sender, RoutedEventArgs e) => _plugins?.Show("all");

    private void OnPluginsConnectors(object sender, RoutedEventArgs e) => _plugins?.Show("connectors");

    private void OnPluginsSkills(object sender, RoutedEventArgs e) => _plugins?.Show("skills");

    /// <summary>Affiche une section et ramène la lecture en haut de celle-ci.</summary>
    internal void Show(string pane)
    {
        // Le XAML coche « Profil » pendant InitializeComponent, avant que les
        // panneaux soient construits : on laisse alors le panneau par défaut.
        if (!IsInitialized || PaneProfil is null)
        {
            return;
        }

        int target = Math.Max(0, Array.IndexOf(Panes, pane));
        string wanted = Panes[target];
        bool changed = wanted != _pane;
        int direction = Math.Sign(target - Math.Max(0, Array.IndexOf(Panes, _pane)));
        _pane = wanted;

        FrameworkElement[] panes =
        [
            PaneProfil, PaneModele, PaneVoix, PanePersonnalite, PaneEcole,
            PaneOrdinateur, PaneApparence, PanePlugins, PaneMemoire, PaneDiagnostic,
        ];
        for (int index = 0; index < panes.Length; index++)
        {
            panes[index].Visibility = index == target ? Visibility.Visible : Visibility.Collapsed;
        }

        // Le panneau arrive du côté où l'on va, et son trait de titre se
        // redessine : le changement de section ne « saute » plus d'un coup.
        if (changed)
        {
            Motion.PageIn(panes[target], direction == 0 ? 1 : direction);
            Motion.DrawRule(FindName(RuleName(wanted)) as Border);
        }

        // Le menu suit la section, sans rappeler les gestionnaires en boucle.
        if (!_switching)
        {
            _switching = true;
            foreach (RadioButton nav in NavButtons)
            {
                nav.IsChecked = (string?)nav.Tag == wanted;
            }
            _switching = false;
        }
        PageScroll.ScrollToTop();
    }

    /// <summary>Le trait sous le titre de chaque section, retrouvé par son nom XAML.</summary>
    private static string RuleName(string pane) => pane switch
    {
        "Modèle" => "TitleRuleModele",
        "Voix" => "TitleRuleVoix",
        "Personnalité" => "TitleRulePersonnalite",
        "École" => "TitleRuleEcole",
        "Ordinateur" => "TitleRuleOrdinateur",
        "Apparence" => "TitleRuleApparence",
        "Plugins" => "TitleRulePlugins",
        "Mémoire" => "TitleRuleMemoire",
        "Diagnostic" => "TitleRuleDiagnostic",
        _ => "TitleRule",
    };

    internal void ScrollToBottom()
    {
        Show("Diagnostic");
        Dispatcher.BeginInvoke(new Action(() => PageScroll.ScrollToEnd()));
    }

    internal void ScrollToKeys() => Jump("Modèle", UnoRouterField, 420);

    internal void ScrollToPlugins() => ScrollTo("Plugins", PluginsHost);

    internal void ScrollToCloud() => ScrollTo("Mémoire", CloudPush);

    /// <summary>
    /// Amène un contrôle à l'écran. Le panneau vient d'être rendu visible : sa
    /// hauteur n'est connue qu'au tour de mise en page suivant, d'où l'attente
    /// courte avant de calculer la position.
    /// </summary>
    private void ScrollTo(string pane, FrameworkElement target)
    {
        Show(pane);
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(120),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            PageScroll.UpdateLayout();
            Point position = target.TranslatePoint(new Point(0, 0), PageScroll);
            PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset + position.Y - 150);
        };
        timer.Start();
    }

    // Les raccourcis laissent le titre de la section au-dessus du contrôle :
    // on arrive dans un panneau, pas sur une page coupée en haut.
    internal void ScrollToVoice() => Jump("Voix", VoiceToggle, 150);

    internal void ScrollToEnt() => Jump("École", EntHeading, 150);

    internal void ScrollToMoodle() => Jump("École", MoodleUrlField, 150);

    internal void ScrollToWake() => Jump("Voix", WakeToggle, 150);

    /// <summary>Ouvre la bonne section puis amène le contrôle demandé à l'écran.</summary>
    private void Jump(string pane, FrameworkElement target, double offset)
    {
        Show(pane);
        PageScroll.UpdateLayout();
        Point position = target.TranslatePoint(new Point(0, 0), PageScroll);
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset + position.Y - offset);
    }

    /// <summary>Câblé dans le XAML des liens « Créer une clé ».</summary>
    private void OpenProviderKeyPage(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    /// <summary>Câblé dans le XAML du champ de raccourci.</summary>
    private void HotkeyField_PreviewKeyDown(object sender, KeyEventArgs e) => _hotkey.Capture(e);
}
