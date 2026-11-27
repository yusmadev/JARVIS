using System.Windows.Input;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le raccourci global du micro. Le champ capture la combinaison : Windows
/// l'accepte ou non, et l'ancien raccourci reste actif en cas de refus.
/// </summary>
internal sealed class HotkeySection(SettingsPage page, SettingsContext context)
{
    public void Bind() => Refresh();

    /// <summary>Appelé aussi depuis l'event XAML : la capture vit donc sur la page.</summary>
    public void Capture(KeyEventArgs e)
    {
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        ModifierKeys modifiers = Keyboard.Modifiers;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows)) == 0 ||
            key is Key.None or Key.System or Key.Tab or Key.Clear)
        {
            page.HotkeyStatus.Text = "Choisis une touche avec Ctrl, Alt ou Maj.";
            return;
        }

        uint winModifiers = 0;
        if ((modifiers & ModifierKeys.Alt) != 0) winModifiers |= 0x0001;
        if ((modifiers & ModifierKeys.Control) != 0) winModifiers |= 0x0002;
        if ((modifiers & ModifierKeys.Shift) != 0) winModifiers |= 0x0004;
        if ((modifiers & ModifierKeys.Windows) != 0) winModifiers |= 0x0008;

        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        bool accepted = context.UpdateHotkey(winModifiers, virtualKey);
        page.HotkeyStatus.Text = accepted
            ? "Raccourci enregistré."
            : "Raccourci indisponible ; l'ancien raccourci est conservé.";
        Refresh();
    }

    public void Refresh()
    {
        page.HotkeyField.Text = HotkeyFormatter.Format(context.Config.Hotkey.Modifiers, context.Config.Hotkey.Key);
    }

    /// <summary>Le raccourci a été changé depuis Windows : on réaffiche la combinaison active.</summary>
    public void RefreshFromSystem()
    {
        Refresh();
        page.HotkeyStatus.Text = "Raccourci modifié depuis Windows ; la combinaison affichée est active.";
    }
}
