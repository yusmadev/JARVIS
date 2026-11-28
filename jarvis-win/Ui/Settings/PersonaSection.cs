using System.Windows.Input;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// La personnalité de Jarvis : ton, longueur, humour, emoji, surnom et
/// créativité. Ces réglages ne touchent qu'au prompt envoyé au modèle : ils ne
/// changent ni les outils, ni les données de l'école.
/// </summary>
internal sealed class PersonaSection(SettingsPage page, SettingsContext context)
{
    private bool _loading = true;

    public void Bind()
    {
        PersonaSettings persona = context.Config.Persona;
        page.ToneBox.SelectedIndex = persona.Tone switch
        {
            "prof" => 1,
            "direct" => 2,
            "detendu" => 3,
            _ => 0,
        };
        page.LengthBox.SelectedIndex = persona.Length switch
        {
            "court" => 0,
            "long" => 2,
            _ => 1,
        };
        page.HumorToggle.IsChecked = persona.Humor;
        page.EmojiToggle.IsChecked = persona.Emoji;
        page.NicknameField.Text = persona.Nickname;
        page.TemperatureSlider.Value = Math.Clamp(context.Config.Llm.Temperature, 0, 1);
        ShowTemperature();

        page.ToneBox.SelectionChanged += (_, _) => Save();
        page.LengthBox.SelectionChanged += (_, _) => Save();
        page.HumorToggle.Click += (_, _) => Save();
        page.EmojiToggle.Click += (_, _) => Save();
        page.NicknameField.LostFocus += (_, _) => Save();
        page.NicknameField.KeyDown += OnNicknameKey;
        page.TemperatureSlider.ValueChanged += (_, _) =>
        {
            ShowTemperature();
            if (_loading)
            {
                return;
            }
            context.Config.Llm.Temperature = Math.Round(page.TemperatureSlider.Value, 2);
            context.Config.Save();
        };
        _loading = false;
    }

    /// <summary>Entrée valide le surnom sans quitter les réglages.</summary>
    private void OnNicknameKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }
        Save();
        Keyboard.ClearFocus();
        e.Handled = true;
    }

    private void ShowTemperature() =>
        page.TemperatureValue.Text = page.TemperatureSlider.Value.ToString("0.00");

    private void Save()
    {
        if (_loading)
        {
            return;
        }
        PersonaSettings persona = context.Config.Persona;
        persona.Tone = page.ToneBox.SelectedIndex switch
        {
            1 => "prof",
            2 => "direct",
            3 => "detendu",
            _ => "frere",
        };
        persona.Length = page.LengthBox.SelectedIndex switch
        {
            0 => "court",
            2 => "long",
            _ => "normal",
        };
        persona.Humor = page.HumorToggle.IsChecked == true;
        persona.Emoji = page.EmojiToggle.IsChecked == true;
        persona.Nickname = page.NicknameField.Text.Trim();
        context.Config.Save();
    }
}
