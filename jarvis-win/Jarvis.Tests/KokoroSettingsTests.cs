using System.Windows;
using System.Windows.Controls;
using Jarvis.Core;
using Jarvis.Ui;
using Xunit;

namespace Jarvis.Tests;

/// <summary>Le moteur local s'ajoute sans toucher aux trois autres.</summary>
public class KokoroSettingsTests
{
    [Fact]
    public void ChoisirKokoroEnregistreLeMoteurSansCle()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();

            SettingsProbe.Find<ComboBox>(page, "EngineBox").SelectedIndex = 3;

            Assert.Equal(VoiceEngines.Kokoro, probe.Config.Voice.Engine);
            Assert.Equal(Visibility.Visible,
                SettingsProbe.Find<FrameworkElement>(page, "KokoroPanel").Visibility);
            Assert.Equal(Visibility.Collapsed,
                SettingsProbe.Find<FrameworkElement>(page, "ElevenPanel").Visibility);
            Assert.Equal(Visibility.Visible,
                SettingsProbe.Find<FrameworkElement>(page, "WindowsVoicePanel").Visibility);
        });
    }
}
