using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// Ce dont chaque section des réglages a besoin : les services déjà construits
/// par l'application et les quelques retours vers elle (connexion ENT, raccourci
/// global, apparence). Une section ne reçoit que ce contexte et la page qui
/// porte les contrôles.
/// </summary>
internal sealed class SettingsContext(
    AppConfig config,
    SecretStore secrets,
    Voice voice,
    EntService ent,
    Action entLogin,
    Func<uint, uint, bool> updateHotkey,
    Action appearanceChanged,
    WakeWord? wake,
    Action<bool>? wakeToggled,
    McpHost? mcp)
{
    public AppConfig Config { get; } = config;

    public SecretStore Secrets { get; } = secrets;

    public Voice Voice { get; } = voice;

    public EntService Ent { get; } = ent;

    /// <summary>Le coffre de notes : la section Mémoire le synchronise et l'ouvre.</summary>
    public Brain Brain { get; } = new(ent, new MoodleClient(config, secrets));

    public Action EntLogin { get; } = entLogin;

    public Func<uint, uint, bool> UpdateHotkey { get; } = updateHotkey;

    public Action AppearanceChanged { get; } = appearanceChanged;

    public WakeWord? Wake { get; } = wake;

    public Action<bool>? WakeToggled { get; } = wakeToggled;

    public McpHost? Mcp { get; } = mcp;

    /// <summary>Prévient l'application qu'une clé a changé (le fournisseur est relu).</summary>
    public event Action? KeysChanged;

    public void RaiseKeysChanged() => KeysChanged?.Invoke();
}
