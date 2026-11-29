using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// Les réglages, en sections : identité, clés, ENT, Moodle, voix, apparence,
/// ordinateur, mémoire, mot d'activation, diagnostic, raccourci. Cette page ne
/// fait que créer les sections et relayer ce dont l'application a besoin ;
/// chaque section vit dans un fichier de <c>Ui/Settings/</c>.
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
        // vides, puis l'identité imposé ce que l'élève a saisi lui-même. Une
        // identité posée avant l'ENT écraserait ce que l'ENT venait d'apporter.
        _ent.Bind();
        new IdentitySection(this, _context).Bind();
        new PersonaSection(this, _context).Bind();
        new LinksSection(this, _context).Bind();
        _account.Bind();
        _keys.Bind();
        _moodle.Bind();
        _voice.Bind();
        new AppearanceSection(this, _context).Bind();
        new ComputerSection(this, _context).Bind();
        new MemorySection(this, _context).Bind();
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
        // Comme avant la découpe : les champs de clés, de Moodle et de voix
        // ElevenLabs sont relus depuis la configuration, puis l'état affiché.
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

    internal void ScrollToBottom() => PageScroll.ScrollToEnd();

    internal void ScrollToKeys() => ScrollTo(UnoRouterField, 420);

    internal void ScrollToVoice() => ScrollTo(VoiceToggle, 26);

    internal void ScrollToEnt() => ScrollTo(EntHeading, 26);

    internal void ScrollToMoodle() => ScrollTo(MoodleUrlField, 120);

    internal void ScrollToWake() => ScrollTo(WakeToggle, 26);

    /// <summary>Amène un contrôle à <paramref name="offset"/> pixels du haut de la page.</summary>
    private void ScrollTo(FrameworkElement target, double offset)
    {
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
