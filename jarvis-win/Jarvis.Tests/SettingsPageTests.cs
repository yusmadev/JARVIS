using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Jarvis.Core;
using Jarvis.Ui;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Les réglages, hors écran : chaque test construit la page sur un fil STA avec
/// une configuration jetable, puis vérifie deux choses — ce qui s'affiche après
/// un rechargement, et ce qui est réellement enregistré (le fichier de
/// configuration fait office de témoin : s'il n'existe pas, rien n'a été écrit).
/// </summary>
public sealed class SettingsPageTests
{
    // ---- Initialisation : aucune écriture parasite -------------------------

    [Fact]
    public void AfficherLesReglagesNEcritRienDansLaConfiguration()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();

            Assert.False(probe.ConfigWritten);

            // Les champs montrent la configuration telle quelle, sans la réécrire.
            Assert.Equal("Camille", SettingsProbe.Find<TextBox>(page, "NameField").Text);
            Assert.Equal("4e B", SettingsProbe.Find<TextBox>(page, "ClassField").Text);
            Assert.Equal(probe.Config.Ui.OrbSize, SettingsProbe.Find<Slider>(page, "SizeSlider").Value);
            Assert.Equal(probe.Config.Voice.Enabled, SettingsProbe.Find<CheckBox>(page, "VoiceToggle").IsChecked == true);
            Assert.Equal(probe.Config.Control.Enabled, SettingsProbe.Find<CheckBox>(page, "ControlToggle").IsChecked == true);
            Assert.Equal(probe.Config.Wake.Enabled, SettingsProbe.Find<CheckBox>(page, "WakeToggle").IsChecked == true);
            Assert.Equal(probe.Config.Moodle.Url, SettingsProbe.Find<TextBox>(page, "MoodleUrlField").Text);
            Assert.Equal(probe.Config.Voice.ElevenVoiceId, SettingsProbe.Find<TextBox>(page, "ElevenVoiceField").Text);
            Assert.Equal(HotkeyFormatter.Format(probe.Config.Hotkey.Modifiers, probe.Config.Hotkey.Key),
                SettingsProbe.Find<TextBox>(page, "HotkeyField").Text);
            Assert.Equal(page.Context.Brain.Root, SettingsProbe.Find<TextBlock>(page, "BrainPath").Text);
            Assert.NotNull(SettingsProbe.Find<ComboBox>(page, "VoiceBox").SelectedItem);
            Assert.Equal(EdgeTts.Voices[0].ShortName, probe.Config.Voice.VoiceName);
        });
    }

    [Fact]
    public void ChoisirLaVoixParDefautNEcritQuUneSeuleFois()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            probe.Config.Voice.VoiceName = "";

            probe.NewPage();
            Assert.True(probe.ConfigWritten);
            Assert.Equal(EdgeTts.Voices[0].ShortName, probe.Config.Voice.VoiceName);
            Assert.Contains(EdgeTts.Voices[0].ShortName, probe.SavedText("voice"), StringComparison.Ordinal);

            // Une fois le choix fait, rouvrir les réglages ne réécrit plus rien.
            File.Delete(probe.ConfigPath);
            probe.NewPage();
            Assert.False(probe.ConfigWritten);
        });
    }

    [Fact]
    public void RechargerLesReglagesNEcritRienEtReprendLaConfiguration()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();

            // Modification extérieure, comme le fait le démarrage ou la fenêtre principale.
            probe.Config.StudentName = "Léa";
            probe.Config.Moodle.Url = "https://moodle.exemple.fr";
            probe.Config.Voice.ElevenVoiceId = "voix-9";
            probe.Config.Wake.Enabled = false;
            probe.Config.Hotkey.Modifiers = 0x0002;
            probe.Config.Hotkey.Key = 0x41;

            page.Reload();
            page.RefreshEnt();
            page.RefreshWake();
            page.RefreshHotkeyDisplay();

            Assert.False(probe.ConfigWritten);
            Assert.Equal("https://moodle.exemple.fr", SettingsProbe.Find<TextBox>(page, "MoodleUrlField").Text);
            Assert.Equal("voix-9", SettingsProbe.Find<TextBox>(page, "ElevenVoiceField").Text);
            Assert.False(SettingsProbe.Find<CheckBox>(page, "WakeToggle").IsChecked == true);
            Assert.Equal(HotkeyFormatter.Format(0x0002, 0x41), SettingsProbe.Find<TextBox>(page, "HotkeyField").Text);
            Assert.Contains("Ctrl", SettingsProbe.Find<TextBox>(page, "HotkeyField").Text, StringComparison.Ordinal);
            Assert.Equal("Raccourci modifié depuis Windows ; la combinaison affichée est active.",
                SettingsProbe.Find<TextBlock>(page, "HotkeyStatus").Text);

            // L'identité n'est pas relue par Reload, comme avant la découpe.
            Assert.Equal("Camille", SettingsProbe.Find<TextBox>(page, "NameField").Text);
        });
    }

    [Fact]
    public void RechargerLesReglagesRemplaceUneSaisieNonEnregistree()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            SettingsProbe.Find<TextBox>(page, "MoodleUrlField").Text = "brouillon non enregistré";
            probe.Secrets.Set("groq", "gsk-1");

            page.Reload();

            Assert.Equal(probe.Config.Moodle.Url, SettingsProbe.Find<TextBox>(page, "MoodleUrlField").Text);
            Assert.Equal("gsk-1", SettingsProbe.Find<PasswordBox>(page, "GroqField").Password);
            Assert.False(probe.ConfigWritten);
        });
    }

    [Fact]
    public void ChaqueSectionRelitSesPropresValeurs()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();

            // Chaque section recharge ce qui la concerne, sans passer par la page.
            probe.Secrets.Set("openrouter", "sk-or-42");
            new KeysSection(page, page.Context).Reload();
            Assert.Equal("sk-or-42", SettingsProbe.Find<PasswordBox>(page, "OpenRouterField").Password);

            probe.Config.Moodle.Url = "https://moodle.relu.fr";
            new MoodleSection(page, page.Context).Reload();
            Assert.Equal("https://moodle.relu.fr", SettingsProbe.Find<TextBox>(page, "MoodleUrlField").Text);

            probe.Config.Voice.ElevenVoiceId = "voix-relue";
            new VoiceSection(page, page.Context).Reload();
            Assert.Equal("voix-relue", SettingsProbe.Find<TextBox>(page, "ElevenVoiceField").Text);

            Assert.False(probe.ConfigWritten);
        });
    }

    // ---- Actions qui écrivent la configuration ----------------------------

    [Fact]
    public void ChangerLePrenomEnregistreLePrenomEtLaClasse()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            var name = SettingsProbe.Find<TextBox>(page, "NameField");
            var className = SettingsProbe.Find<TextBox>(page, "ClassField");

            name.Text = "  Léa  ";
            className.Text = "  5e A ";
            name.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, name));

            Assert.Equal("Léa", probe.Config.StudentName);
            Assert.Equal("5e A", probe.Config.ClassName);
            Assert.True(probe.ConfigWritten);
            Assert.Equal("Léa", probe.SavedText("studentName"));
            Assert.Equal("5e A", probe.SavedText("className"));
        });
    }

    [Fact]
    public void ChangerLaTailleDeLaBouleEnregistreEtPrevientLApplication()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();

            SettingsProbe.Find<Slider>(page, "SizeSlider").Value = 72;

            Assert.Equal(72, probe.Config.Ui.OrbSize);
            Assert.Equal(1, probe.Appearances);
            // Le curseur donne la place disponible, la boule en occupe 84 % : la
            // valeur annonce le diamètre réellement dessiné (72 → 60 px).
            Assert.Equal($"{OrbView.VisibleDiameter(72):0} px",
                SettingsProbe.Find<TextBlock>(page, "SizeValue").Text);
            Assert.True(probe.ConfigWritten);
        });
    }

    [Fact]
    public void CouperLeControleDeLOrdinateurEnregistreLeChoix()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            probe.Config.Control.Enabled = true;
            SettingsPage page = probe.NewPage();
            CheckBox toggle = SettingsProbe.Find<CheckBox>(page, "ControlToggle");

            toggle.IsChecked = false;
            toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.False(probe.Config.Control.Enabled);

            toggle.IsChecked = true;
            toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(probe.Config.Control.Enabled);
            Assert.True(probe.ConfigWritten);
        });
    }

    [Fact]
    public void ChangerLeDebitEtLaSensibiliteEnregistreLaVoix()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();

            SettingsProbe.Find<Slider>(page, "RateSlider").Value = 3;
            Assert.Equal(3, probe.Config.Voice.Rate);
            Assert.Equal("Rapide · 1,5×", SettingsProbe.Find<TextBlock>(page, "RateValue").Text);
            // Le message de confidentialité suit le moteur : ici les voix
            // naturelles (Microsoft), seules à envoyer le texte.
            Assert.Contains("Microsoft", SettingsProbe.Find<TextBlock>(page, "VoicePrivacy").Text);

            // Kokoro lit hors ligne : le message ne doit plus parler d'envoi.
            SettingsProbe.Find<ComboBox>(page, "EngineBox").SelectedIndex = 3;
            Assert.DoesNotContain("Microsoft", SettingsProbe.Find<TextBlock>(page, "VoicePrivacy").Text);
            Assert.Contains("cet ordinateur", SettingsProbe.Find<TextBlock>(page, "VoicePrivacy").Text);

            var barge = SettingsProbe.Find<Slider>(page, "BargeSlider");
            barge.Value = 1.7;
            Assert.Equal(1.7, probe.Config.Voice.BargeSensitivity, 6);
            Assert.Equal(barge.Value.ToString("0.0") + "×", SettingsProbe.Find<TextBlock>(page, "BargeValue").Text);
            Assert.True(probe.ConfigWritten);
        });
    }

    [Fact]
    public void ChoisirUneAutreVoixEnregistreSonIdentifiant()
    {
        WpfHost.Run(() =>
        {
            Assert.True(EdgeTts.Voices.Count > 1, "Il faut au moins deux voix naturelles pour ce test.");
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();

            SettingsProbe.Find<ComboBox>(page, "VoiceBox").SelectedIndex = 1;

            Assert.Equal(EdgeTts.Voices[1].ShortName, probe.Config.Voice.VoiceName);
            Assert.Equal(EdgeTts.Voices[1].Note, SettingsProbe.Find<TextBlock>(page, "VoiceNote").Text);
            Assert.True(probe.ConfigWritten);
        });
    }

    [Fact]
    public void ChoisirElevenLabsEnregistreLeMoteurEtOuvreSonPanneau()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();

            SettingsProbe.Find<ComboBox>(page, "EngineBox").SelectedIndex = 2;

            Assert.Equal(VoiceEngines.ElevenLabs, probe.Config.Voice.Engine);
            Assert.True(probe.Config.Voice.NeuralChosen);
            // Changer de moteur abandonne la voix de l'ancien : celle des voix
            // naturelles ne se lit pas avec ElevenLabs.
            Assert.NotEqual(EdgeTts.Voices[0].ShortName, probe.Config.Voice.VoiceName);
            Assert.Equal(Visibility.Visible, SettingsProbe.Find<FrameworkElement>(page, "ElevenPanel").Visibility);
            Assert.Equal(Visibility.Collapsed, SettingsProbe.Find<FrameworkElement>(page, "WindowsVoicePanel").Visibility);
            Assert.True(probe.ConfigWritten);
        });
    }

    [Fact]
    public void ChangerLAdresseMoodleEnregistreLAdresse()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            var url = SettingsProbe.Find<TextBox>(page, "MoodleUrlField");

            url.Text = "  https://moodle.exemple.fr  ";
            url.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, url));

            Assert.Equal("https://moodle.exemple.fr", probe.Config.Moodle.Url);
            Assert.True(probe.ConfigWritten);
        });
    }

    [Fact]
    public void ChangerLaVoixElevenLabsEnregistreLIdentifiant()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            var voice = SettingsProbe.Find<TextBox>(page, "ElevenVoiceField");

            voice.Text = "  voix-7  ";
            voice.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, voice));

            Assert.Equal("voix-7", probe.Config.Voice.ElevenVoiceId);
            Assert.True(probe.ConfigWritten);
        });
    }

    [Fact]
    public void EnregistrerLesClesEcritLesSecretsVideLesChampsEtPrevientLApplication()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            SettingsProbe.Find<PasswordBox>(page, "GroqField").Password = "  gsk-1  ";
            SettingsProbe.Find<PasswordBox>(page, "OpenRouterField").Password = "sk-or-2";

            SettingsProbe.Find<Button>(page, "SaveKeys").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.Equal("gsk-1", probe.Secrets.Get("groq"));
            Assert.Equal("sk-or-2", probe.Secrets.Get("openrouter"));
            Assert.Equal("", probe.Secrets.Get("unorouter"));
            Assert.Equal("", SettingsProbe.Find<PasswordBox>(page, "GroqField").Password);
            Assert.Equal("", SettingsProbe.Find<PasswordBox>(page, "OpenRouterField").Password);
            Assert.Equal(1, probe.KeyChanges);
            Assert.StartsWith("Clé Groq déjà chiffrée", SettingsProbe.Find<TextBlock>(page, "GroqHint").Text, StringComparison.Ordinal);
            Assert.StartsWith("Clé OpenRouter déjà chiffrée", SettingsProbe.Find<TextBlock>(page, "OpenRouterHint").Text, StringComparison.Ordinal);
            // Une clé absente garde son invitation.
            Assert.StartsWith("Colle ici ta clé UnoRouter", SettingsProbe.Find<TextBlock>(page, "UnoRouterHint").Text, StringComparison.Ordinal);
            Assert.False(probe.ConfigWritten);
        });
    }

    [Fact]
    public void EnregistrerLaCleElevenLabsEcritLeSecretEtMetAJourLIndication()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            SettingsProbe.Find<PasswordBox>(page, "ElevenField").Password = "  xi-1  ";

            SettingsProbe.Find<Button>(page, "ElevenSave").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.Equal("xi-1", probe.Secrets.Get("elevenlabs"));
            Assert.Equal("", SettingsProbe.Find<PasswordBox>(page, "ElevenField").Password);
            Assert.Equal("Clé chiffrée enregistrée.", SettingsProbe.Find<TextBlock>(page, "ElevenStatus").Text);
            Assert.StartsWith("Clé ElevenLabs déjà chiffrée", SettingsProbe.Find<TextBlock>(page, "ElevenHint").Text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void CouperLeMotDactivationEnregistreLeChoix()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            probe.Config.Wake.Enabled = true;
            SettingsPage page = probe.NewPage();
            CheckBox toggle = SettingsProbe.Find<CheckBox>(page, "WakeToggle");
            Assert.True(toggle.IsChecked);

            // Sens inverse : aucune installation de module n'est déclenchée.
            toggle.IsChecked = false;
            toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.False(probe.Config.Wake.Enabled);
            Assert.Equal(new List<bool> { false }, probe.WakeToggles);
            Assert.True(probe.ConfigWritten);
        });
    }

    // ---- Chemins sans écriture -------------------------------------------

    [Fact]
    public void RelireLEntNeTouchePasAuxChampsDejaRemplis()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            probe.Config.Ent.FirstName = "Camille";
            probe.Config.Ent.ClassName = "4e B";
            SettingsPage page = probe.NewPage();

            page.RefreshEnt();
            page.RefreshEnt();

            Assert.Equal("Camille", SettingsProbe.Find<TextBox>(page, "NameField").Text);
            Assert.Equal("4e B", SettingsProbe.Find<TextBox>(page, "ClassField").Text);
            Assert.StartsWith("Pas encore connecté", SettingsProbe.Find<TextBlock>(page, "EntStatus").Text, StringComparison.Ordinal);
            Assert.Contains("Mon Bureau Numérique", SettingsProbe.Find<TextBlock>(page, "EntCurrent").Text, StringComparison.Ordinal);
            Assert.Equal(Visibility.Collapsed, SettingsProbe.Find<FrameworkElement>(page, "EntDisconnect").Visibility);
            Assert.False(probe.ConfigWritten);
        });
    }

    [Fact]
    public void LaSectionMemoireNeSynchronisePasSansEntEtNecritRien()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            var sync = SettingsProbe.Find<Button>(page, "BrainSync");
            Assert.True(sync.IsEnabled);

            sync.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            // Sans ENT, la synchronisation échoue en le disant, sans bloquer le bouton.
            Assert.True(sync.IsEnabled);
            Assert.StartsWith("Synchronisation impossible", SettingsProbe.Find<TextBlock>(page, "BrainStatus").Text, StringComparison.Ordinal);
            Assert.False(probe.ConfigWritten);
        });
    }

    [Fact]
    public void LeRapportDeDiagnosticSeCopieSansLever()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            string errorFile = Path.Combine(AppConfig.Folder, "ent-error.txt");
            File.WriteAllText(errorFile, "401 non autorisé");
            try
            {
                SettingsProbe.Find<Button>(page, "CopyReport").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            finally
            {
                File.Delete(errorFile);
            }

            // Le presse-papiers peut refuser hors session : les deux issues écrivent un état.
            Assert.False(string.IsNullOrWhiteSpace(SettingsProbe.Find<TextBlock>(page, "ReportStatus").Text));
            Assert.False(probe.ConfigWritten);
        });
    }

    [Fact]
    public void LaPageAfficheeEnregistreLeSeuilDuMotDactivationEtCaptureLeRaccourci()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            var threshold = SettingsProbe.Find<Slider>(page, "WakeThreshold");

            // Tant que la page n'est pas affichée, le seuil ne part pas dans la configuration.
            threshold.Value = 0.42;
            Assert.False(probe.ConfigWritten);
            Assert.NotEqual(0.42, probe.Config.Wake.Threshold, 6);

            Window window = Offscreen(page);
            try
            {
                threshold.Value = 0.44;
                Assert.Equal(0.44, probe.Config.Wake.Threshold, 6);
                Assert.True(probe.ConfigWritten);

                // Le champ du raccourci capture bien le clavier (aucun modificateur
                // enfoncé ici : la page demande Ctrl, Alt ou Maj).
                var field = SettingsProbe.Find<TextBox>(page, "HotkeyField");
                var keys = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(page)!, 0, Key.A)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                };
                field.RaiseEvent(keys);

                Assert.True(keys.Handled);
                Assert.False(string.IsNullOrWhiteSpace(SettingsProbe.Find<TextBlock>(page, "HotkeyStatus").Text));
                if (probe.HotkeyCalls.Count == 0)
                {
                    Assert.Equal("Choisis une touche avec Ctrl, Alt ou Maj.",
                        SettingsProbe.Find<TextBlock>(page, "HotkeyStatus").Text);
                }
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>Une fenêtre réelle mais hors de l'écran : c'est ce qui rend <c>IsLoaded</c> vrai.</summary>
    private static Window Offscreen(SettingsPage page)
    {
        var window = new Window
        {
            Content = page,
            Width = 900,
            Height = 700,
            Left = -20000,
            Top = -20000,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStyle = WindowStyle.None,
        };
        window.Show();
        // Laisse passer la passe de chargement avant de toucher aux contrôles.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        return window;
    }
}
