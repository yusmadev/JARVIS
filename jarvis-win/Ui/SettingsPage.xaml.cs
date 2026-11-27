using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.Windows.Navigation;
using System.Windows.Input;
using System.Windows.Media;
using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

public partial class SettingsPage : UserControl
{
    private readonly AppConfig _config;
    private readonly SecretStore _secrets;
    private readonly Voice _voice;
    private readonly EntService _ent;
    private readonly Brain _brain;
    private readonly Action _appearanceChanged;
    private readonly Func<uint, uint, bool> _updateHotkey;
    private readonly WakeWord? _wake;
    private readonly Action<bool>? _wakeToggled;
    private readonly McpHost? _mcp;
    private readonly Action _entLogin;
    private readonly EntSchoolFinder _schools = new();
    private bool _loading = true;
    private sealed record VoiceChoice(string Id, string Label, string Note)
    {
        public override string ToString() => Label;
    }

    private static readonly (string Name, string Key)[] Providers =
    [
        ("Groq", "groq"), ("OpenRouter", "openrouter"),
        ("UnoRouter", "unorouter"),
    ];

    public SettingsPage(AppConfig config, SecretStore secrets, Voice voice, EntService ent,
        Action entLogin, Action appearanceChanged, Func<uint, uint, bool> updateHotkey,
        WakeWord? wake = null, Action<bool>? wakeToggled = null, McpHost? mcp = null)
    {
        InitializeComponent();
        _config = config;
        _secrets = secrets;
        _voice = voice;
        _ent = ent;
        _brain = new Brain(ent, new MoodleClient(config, secrets));
        _appearanceChanged = appearanceChanged;
        _updateHotkey = updateHotkey;
        _wake = wake;
        _wakeToggled = wakeToggled;
        _mcp = mcp;
        _entLogin = entLogin;

        // La version affichée est celle du binaire, jamais un texte figé.
        AboutText.Text = $"Jarvis {typeof(SettingsPage).Assembly.GetName().Version?.ToString(3)}, .NET 10, WPF. " +
                         "Le texte lu par une voix naturelle est envoyé à Microsoft le temps de la synthèse ; " +
                         "tes notes et l'historique restent sur cet ordinateur.";
        EntConnect.Click += (_, _) => entLogin();
        EntQuickConnect.Click += (_, _) => entLogin();
        UpdateKeyHints();
        EntDisconnect.Click += (_, _) =>
        {
            ent.Disconnect();
            RefreshEnt();
        };
        EntSearchButton.Click += async (_, _) => await SearchEntAsync();
        EntSearch.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                _ = SearchEntAsync();
            }
        };
        RefreshEnt();
        BindWake();
        UpdateHotkeyDisplay();
        KeysStatus.Text = "Colle une clé ci-dessus et choisis Enregistrer les clés.";

        NameField.Text = config.StudentName;

        // Rien de ce qui suit ne révèle une clé : seulement sa présence.
        ClassField.Text = config.ClassName;
        NameField.LostFocus += (_, _) => SaveIdentity();
        ClassField.LostFocus += (_, _) => SaveIdentity();

        CopyReport.Click += (_, _) => CopyDiagnostic();
        OpenLog.Click += (_, _) =>
        {
            try
            {
                // Le fichier n'existe qu'après la première panne ou le premier démarrage.
                if (!File.Exists(Log.Path))
                {
                    Log.Write("journal ouvert depuis les réglages");
                }
                Process.Start(new ProcessStartInfo(Log.Path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ReportStatus.Text = "Journal indisponible : " + ex.Message;
            }
        };

        MoodleUrlField.Text = config.Moodle.Url;
        MoodleUrlField.LostFocus += (_, _) =>
        {
            _config.Moodle.Url = MoodleUrlField.Text.Trim();
            _config.Save();
        };
        MoodleSave.Click += async (_, _) => await SaveMoodleAsync();

        GroqField.Password = secrets.Get("groq");
        OpenRouterField.Password = secrets.Get("openrouter");
        UnoRouterField.Password = secrets.Get("unorouter");
        SaveKeys.Click += (_, _) => SaveKeysNow();

        VoiceToggle.IsChecked = config.Voice.Enabled;
        VoiceToggle.Click += (_, _) =>
        {
            config.Voice.Enabled = VoiceToggle.IsChecked == true;
            config.Save();
        };

        OpenRouterLogin.Click += async (_, _) =>
        {
            OpenRouterLogin.IsEnabled = false;
            OpenRouterLogin.Content = "Connexion dans le navigateur…";
            try
            {
                string key = await OpenRouterAuth.SignInAsync();
                _secrets.Set("openrouter", key);
                KeysStatus.Text = "Compte OpenRouter connecté : clé reçue et chiffrée.";
                UpdateKeyHints();
                RefreshHealth();
                KeysChanged?.Invoke();
            }
            catch (Exception ex)
            {
                KeysStatus.Text = "Connexion OpenRouter impossible : " + ex.Message;
            }
            finally
            {
                OpenRouterLogin.IsEnabled = true;
                OpenRouterLogin.Content = "Se connecter avec OpenRouter";
            }
        };
        RefreshHealth();

        BargeSlider.Value = Math.Clamp(config.Voice.BargeSensitivity, 0.4, 2.5);
        BargeValue.Text = BargeSlider.Value.ToString("0.0") + "×";
        BargeIn.Sensitivity = BargeSlider.Value;
        BargeSlider.ValueChanged += (_, _) =>
        {
            if (_loading)
            {
                return;
            }
            config.Voice.BargeSensitivity = BargeSlider.Value;
            BargeIn.Sensitivity = BargeSlider.Value;
            BargeValue.Text = BargeSlider.Value.ToString("0.0") + "×";
            config.Save();
        };
        BargeIn.Monitored += OnBargeLevel;
        Unloaded += (_, _) => BargeIn.Monitored -= OnBargeLevel;

        FillVoices();
        VoiceBox.SelectionChanged += (_, _) =>
        {
            if (_loading || VoiceBox.SelectedItem is not VoiceChoice chosen)
            {
                return;
            }
            config.Voice.VoiceName = chosen.Id;
            VoiceNote.Text = chosen.Note;
            config.Save();
        };
        VoiceTest.Click += async (_, _) =>
        {
            if (!_config.Voice.Enabled)
            {
                VoiceStatus.Text = "Active d'abord la voix (case au-dessus).";
                return;
            }
            VoiceStatus.Text = "Lecture du test…";
            _voice.Speak("Bonjour. Voici un test de la voix : quatre-vingt-trois élèves, " +
                         "l'emploi du temps de jeudi, et un contrôle de mathématiques.");
            await Task.Delay(8000);
            VoiceStatus.Text = "";
        };

        RateSlider.Value = config.Voice.Rate;
        RateSlider.ValueChanged += (_, _) =>
        {
            RateLabel.Text = $"Débit  {(int)RateSlider.Value:+0;-0;0}";
            if (_loading)
            {
                return;
            }
            config.Voice.Rate = (int)RateSlider.Value;
            config.Save();
        };
        RateLabel.Text = $"Débit  {(int)RateSlider.Value:+0;-0;0}";

        BindEngine();

        ControlToggle.IsChecked = config.Control.Enabled;
        ControlToggle.Click += (_, _) =>
        {
            config.Control.Enabled = ControlToggle.IsChecked == true;
            config.Save();
        };

        BrainPath.Text = _brain.Root;
        BrainStatus.Text = "Se met à jour au démarrage et toutes les 30 minutes.";
        BrainSync.Click += async (_, _) =>
        {
            BrainSync.IsEnabled = false;
            BrainStatus.Text = "Synchronisation…";
            bool ok = await _brain.SyncAsync();
            BrainStatus.Text = ok
                ? "Notes à jour : " + DateTime.Now.ToString("HH:mm") + "."
                : "Synchronisation impossible : " + _brain.LastError;
            BrainSync.IsEnabled = true;
        };
        BrainOpen.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(_brain.Root);
                Process.Start(new ProcessStartInfo("explorer.exe", _brain.Root) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                BrainStatus.Text = "Dossier indisponible : " + ex.Message;
            }
        };

        var skills = new Skills();
        SkillsPath.Text = $"{skills.All.Count} compétence(s) — {Skills.Folder}";
        SkillsOpen.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(Skills.Folder);
                Process.Start(new ProcessStartInfo("explorer.exe", Skills.Folder) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ConnectorStatus.Text = "Dossier indisponible : " + ex.Message;
            }
        };
        McpOpen.Click += (_, _) =>
        {
            try
            {
                McpSettings.EnsureFile();
                Process.Start(new ProcessStartInfo(McpSettings.FilePath) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ConnectorStatus.Text = "Fichier indisponible : " + ex.Message;
            }
        };
        McpTest.Click += async (_, _) =>
        {
            McpTest.IsEnabled = false;
            ConnectorStatus.Text = "Connexion aux serveurs…";
            try
            {
                string report;
                if (_mcp is not null)
                {
                    // Les connecteurs déjà lancés par Jarvis : pas de deuxième copie.
                    report = await _mcp.TestAsync();
                }
                else
                {
                    using var host = new McpHost(McpSettings.Load());
                    report = await host.RefreshAsync();
                }
                if (!_config.Control.Enabled)
                {
                    report += Environment.NewLine +
                              "Contrôle de l'ordinateur coupé : ces outils ne sont pas proposés au modèle.";
                }
                ConnectorStatus.Text = report;
            }
            catch (Exception ex)
            {
                ConnectorStatus.Text = "Test impossible : " + ex.Message;
            }
            finally
            {
                McpTest.IsEnabled = true;
            }
        };

        ElevenVoiceField.Text = config.Voice.ElevenVoiceId;
        ElevenVoiceField.LostFocus += (_, _) =>
        {
            config.Voice.ElevenVoiceId = ElevenVoiceField.Text.Trim();
            config.Save();
        };
        ElevenSave.Click += (_, _) => SaveElevenKey();
        ElevenTest.Click += async (_, _) =>
        {
            if (!_config.Voice.Enabled)
            {
                ElevenStatus.Text = "Active d'abord la voix (case au-dessus).";
                return;
            }
            ElevenStatus.Text = "Test en cours…";
            _voice.Speak("Bonjour, c'est Jarvis. Écoute ma voix.");
            await Task.Delay(4000);
            RefreshVoice();
        };
        _voice.ErrorChanged += () => Dispatcher.BeginInvoke(new Action(RefreshVoice));

        SizeSlider.Value = config.Ui.OrbSize;
        SizeLabel.Text = $"Taille  {(int)SizeSlider.Value} px";
        SizeSlider.ValueChanged += (_, _) =>
        {
            SizeLabel.Text = $"Taille  {(int)SizeSlider.Value} px";
            if (_loading)
            {
                return;
            }
            config.Ui.OrbSize = (int)SizeSlider.Value;
            config.Save();
            _appearanceChanged();
        };

        _loading = false;
        RefreshVoice();
    }

    /// <summary>Le niveau du micro pendant que Jarvis parle, et le seuil courant.</summary>
    private void OnBargeLevel(double level, double threshold, bool spoken)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => OnBargeLevel(level, threshold, spoken)));
            return;
        }
        BargeBar.Value = Math.Min(level, BargeBar.Maximum);
        BargeLevel.Text = spoken
            ? $"Niveau du micro : {level:0} — seuil {threshold:0} : prise de parole détectée, Jarvis se coupe."
            : $"Niveau du micro pendant que Jarvis parle : {level:0} — seuil {threshold:0}.";
    }

    /// <summary>L'état des fournisseurs, sans jamais exposer une clé.</summary>
    private void RefreshHealth()
    {
        var parts = new List<string>();
        foreach (LlmStatus status in LlmHealth.Snapshot(_config.Llm.Order))
        {
            parts.Add(status.Ready
                ? status.Label
                : $"{status.Label} (pause {Math.Ceiling(status.Wait.TotalMinutes)} min)");
        }
        ProviderHealth.Text = "Fournisseurs : " + string.Join(" · ", parts) + ".";
    }

    internal void ScrollToBottom() => PageScroll.ScrollToEnd();

    internal void ScrollToKeys()
    {
        PageScroll.UpdateLayout();
        Point position = UnoRouterField.TranslatePoint(new Point(0, 0), PageScroll);
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset + position.Y - 420);
    }

    internal void ScrollToVoice()
    {
        PageScroll.UpdateLayout();
        Point position = VoiceToggle.TranslatePoint(new Point(0, 0), PageScroll);
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset + position.Y - 26);
    }

    internal void ScrollToEnt()
    {
        PageScroll.UpdateLayout();
        Point position = EntHeading.TranslatePoint(new Point(0, 0), PageScroll);
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset + position.Y - 26);
    }

    internal void ScrollToMoodle()
    {
        PageScroll.UpdateLayout();
        Point position = MoodleUrlField.TranslatePoint(new Point(0, 0), PageScroll);
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset + position.Y - 120);
    }

    internal void ScrollToWake()
    {
        PageScroll.UpdateLayout();
        Point position = WakeToggle.TranslatePoint(new Point(0, 0), PageScroll);
        PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset + position.Y - 26);
    }

    private void BindEngine()
    {
        EngineBox.SelectedIndex = _config.Voice.Engine switch
        {
            VoiceEngines.ElevenLabs => 2,
            VoiceEngines.Windows => 1,
            _ => 0,
        };
        EngineBox.SelectionChanged += (_, _) =>
        {
            if (_loading)
            {
                return;
            }
            string engine = EngineBox.SelectedIndex switch
            {
                2 => VoiceEngines.ElevenLabs,
                1 => VoiceEngines.Windows,
                _ => VoiceEngines.Neural,
            };
            if (engine != _config.Voice.Engine)
            {
                _config.Voice.VoiceName = "";
            }
            _config.Voice.Engine = engine;
            _config.Voice.NeuralChosen = true;
            _config.Save();
            FillVoices();
            RefreshVoice();
        };
    }

    /// <summary>La liste des voix du moteur choisi (naturelles ou Windows).</summary>
    private void FillVoices()
    {
        bool loading = _loading;
        _loading = true;
        var list = new List<VoiceChoice>();
        if (_config.Voice.Engine == VoiceEngines.Neural)
        {
            foreach (EdgeVoice voice in EdgeTts.Voices)
            {
                list.Add(new VoiceChoice(voice.ShortName, voice.Label, voice.Note));
            }
            VoiceHeading.Text = "Voix naturelles";
        }
        else
        {
            foreach (SystemVoice voice in SystemVoices.Installed())
            {
                list.Add(new VoiceChoice(voice.Id, voice.Label, voice.Note));
            }
            VoiceHeading.Text = "Voix Windows";
        }

        VoiceBox.ItemsSource = list;
        VoiceChoice? picked = list.FirstOrDefault(voice => voice.Id == _config.Voice.VoiceName)
            ?? list.FirstOrDefault();
        VoiceBox.SelectedItem = picked;
        VoiceNote.Text = picked?.Note ?? "";
        if (picked is not null && _config.Voice.VoiceName != picked.Id)
        {
            _config.Voice.VoiceName = picked.Id;
            _config.Save();
        }
        _loading = loading;
    }

    private async Task SaveMoodleAsync()
    {
        _config.Moodle.Url = MoodleUrlField.Text.Trim();
        _config.Save();
        if (!string.IsNullOrWhiteSpace(MoodleTokenField.Password))
        {
            _secrets.Set(MoodleClient.TokenSecret, MoodleTokenField.Password.Trim());
        }
        MoodleTokenField.Clear();

        MoodleSave.IsEnabled = false;
        MoodleStatus.Text = "Test en cours…";
        try
        {
            var moodle = new MoodleClient(_config, _secrets);
            string name = await moodle.SiteNameAsync();
            MoodleStatus.Text = $"Connecté à {name} : les échéances Moodle sont lues.";
        }
        catch (Exception ex)
        {
            MoodleStatus.Text = "Connexion impossible : " + ex.Message;
        }
        finally
        {
            MoodleSave.IsEnabled = true;
        }
    }

    private void RefreshVoice()
    {
        int engine = EngineBox.SelectedIndex;
        WindowsVoicePanel.Visibility = engine == 2 ? Visibility.Collapsed : Visibility.Visible;
        ElevenPanel.Visibility = engine == 2 ? Visibility.Visible : Visibility.Collapsed;

        if (engine == 2)
        {
            bool key = !string.IsNullOrWhiteSpace(_secrets.Get("elevenlabs"));
            ElevenStatus.Text = _voice.LastError.Length > 0
                ? _voice.LastError
                : key
                    ? "Clé enregistrée : ElevenLabs lit les réponses."
                    : "Sans clé, la voix naturelle continue de lire les réponses.";
        }
    }

    private void BindWake()
    {
        WakeToggle.IsChecked = _config.Wake.Enabled;
        WakeToggle.Click += async (_, _) =>
        {
            bool wanted = WakeToggle.IsChecked == true;
            if (wanted && !WakeWord.Installed)
            {
                WakeToggle.IsEnabled = false;
                WakeStatus.Text = "Téléchargement du module d'écoute…";
                try
                {
                    await WakeWord.InstallAsync(new Progress<string>(text => WakeStatus.Text = text));
                }
                catch (Exception ex)
                {
                    WakeStatus.Text = "Téléchargement impossible : " + ex.Message;
                    WakeToggle.IsChecked = false;
                    WakeToggle.IsEnabled = true;
                    return;
                }
                WakeToggle.IsEnabled = true;
            }

            _config.Wake.Enabled = wanted;
            _config.Save();
            _wakeToggled?.Invoke(wanted);
            RefreshWake();
        };

        WakeTest.Click += async (_, _) => await TestWakeAsync();

        // Seuil réglable et score en direct : le moyen de vérifier « Hey Jarvis »
        // en parlant, au lieu d'un test de trois secondes qui dit seulement oui ou non.
        WakeThreshold.Value = Math.Clamp(_config.Wake.Threshold, 0.15, 0.9);
        WakeThresholdText.Text = _config.Wake.Threshold.ToString("0.00");
        WakeThreshold.ValueChanged += WakeThreshold_Changed;
        WakeListen.Click += (_, _) => ToggleMeter();
        Unloaded += (_, _) => StopMeter();

        WakeInstall.Click += async (_, _) =>
        {
            WakeInstall.IsEnabled = false;
            WakeStatus.Text = "Téléchargement du module d'écoute…";
            try
            {
                await WakeWord.InstallAsync(new Progress<string>(text => WakeStatus.Text = text));
                WakeStatus.Text = "Module installé. Coche la case pour m'écouter en fond.";
            }
            catch (Exception ex)
            {
                WakeStatus.Text = "Téléchargement impossible : " + ex.Message;
            }
            finally
            {
                WakeInstall.IsEnabled = true;
                RefreshWake();
            }
        };
        RefreshWake();
    }

    internal void RefreshWake()
    {
        if (WakeToggle is null)
        {
            return;
        }
        WakeToggle.IsChecked = _config.Wake.Enabled;
        bool installed = WakeWord.Installed;
        WakeInstall.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;

        if (!installed)
        {
            WakeStatus.Text = "Le module d'écoute (~4 Mo) n'est pas encore téléchargé.";
            return;
        }
        if (_wake is null)
        {
            WakeStatus.Text = "Module installé.";
            return;
        }
        if (_wake.Running)
        {
            WakeStatus.Text = "J'écoute en fond : dis « Hey Jarvis » pour parler.";
        }
        else if (!_config.Wake.Enabled)
        {
            WakeStatus.Text = "Désactivé ; le raccourci clavier reste disponible.";
        }
        else
        {
            WakeStatus.Text = _wake.LastError.Length > 0
                ? _wake.LastError
                : "Le module va démarrer…";
        }
    }

    private WakeMeter? _meter;

    private void WakeThreshold_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _config is null)
        {
            return;
        }
        _config.Wake.Threshold = Math.Round(WakeThreshold.Value, 2);
        WakeThresholdText.Text = _config.Wake.Threshold.ToString("0.00");
        _config.Save();
    }

    /// <summary>Ouvre ou ferme le suivi du score en direct.</summary>
    private async void ToggleMeter()
    {
        if (_meter is not null)
        {
            StopMeter();
            return;
        }
        if (!WakeWord.Installed)
        {
            WakeTestStatus.Text = "Télécharge d'abord le module d'écoute.";
            return;
        }

        // Un seul client à la fois sur le micro : l'écoute de fond s'arrête.
        if (_wake?.Running == true)
        {
            await Task.Run(() => _wake.Stop());
        }

        WakeListen.Content = "Arrêter l'écoute";
        WakeMeterBar.Visibility = Visibility.Visible;
        WakeMeterBar.Value = 0;
        WakeMeterScore.Text = "Score en direct : parle, le chiffre monte.";
        _meter = WakeWord.StartMeter(score => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_meter is null)
            {
                return;
            }
            double threshold = Math.Clamp(_config.Wake.Threshold, 0.15, 0.9);
            WakeMeterBar.Value = Math.Clamp(score, 0, 1);
            WakeMeterScore.Text = $"Score {score:0.00} · seuil {threshold:0.00}" +
                                  (score >= threshold ? " · mot entendu" : "");
            WakeMeterBar.Foreground = score >= threshold
                ? new SolidColorBrush(Color.FromRgb(0x1F, 0xA8, 0x8C))
                : (Brush)FindResource("Accent");
        })));
    }

    private void StopMeter()
    {
        WakeMeter? meter = _meter;
        _meter = null;
        if (meter is null)
        {
            return;
        }
        meter.Dispose();
        WakeListen.Content = "Écouter en direct";
        WakeMeterBar.Visibility = Visibility.Collapsed;
        if (_config.Wake.Enabled && _wake?.Running != true)
        {
            _wake?.Start();
        }
        RefreshWake();
    }

    /// <summary>
    /// Test au micro : coupe l'écoute en fond, enregistre trois secondes et affiche
    /// la meilleure note obtenue pour « Hey Jarvis ».
    /// </summary>
    private async Task TestWakeAsync()
    {
        if (_meter is not null)
        {
            StopMeter();
        }
        if (!WakeWord.Installed)
        {
            WakeTestStatus.Text = "Télécharge d'abord le module d'écoute.";
            return;
        }

        bool wasListening = _wake?.Running == true;
        WakeTest.IsEnabled = false;
        WakeToggle.IsEnabled = false;
        WakeTestStatus.Text = "Écoute de 3 s… dis « Hey Jarvis » deux fois.";
        try
        {
            if (_wake is not null)
            {
                await Task.Run(() => _wake.Stop());
                if (_wake.Running)
                {
                    WakeTestStatus.Text = "Le micro est resté pris par l'écoute en fond ; réessaie dans un instant.";
                    return;
                }
            }

            float score = await WakeWord.MeasureAsync(TimeSpan.FromSeconds(3));
            double threshold = Math.Clamp(_config.Wake.Threshold, 0.15, 0.9);
            WakeTestStatus.Text = score >= threshold
                ? $"Note {score:0.00} sur un seuil de {threshold:0.00} : le mot est reconnu."
                : $"Note {score:0.00} sur un seuil de {threshold:0.00} : le mot n'est pas reconnu. " +
                  "Rapproche-toi du micro et réessaie.";
        }
        catch (Exception ex)
        {
            WakeTestStatus.Text = "Test impossible : " + ex.Message;
        }
        finally
        {
            WakeTest.IsEnabled = true;
            WakeToggle.IsEnabled = true;
            if (wasListening && _config.Wake.Enabled)
            {
                _wake?.Start();
            }
            RefreshWake();
        }
    }

    public void RefreshEnt()
    {
        string current = string.IsNullOrWhiteSpace(_config.Ent.SchoolName)
            ? "Mon Bureau Numérique (par défaut)"
            : _config.Ent.SchoolName;
        EntCurrent.Text = string.IsNullOrWhiteSpace(_config.Ent.EmsCode)
            ? $"ENT actuel : {current}"
            : $"ENT actuel : {current} · {_config.Ent.EmsCode}";

        if (_ent.Connected)
        {
            EntQuickConnect.Content = "ENT connecté · ouvrir l'ENT";
            EntProfile? profile = _ent.Profile;
            if (profile is null)
            {
                EntStatus.Text = "Connecté à l'ENT.";
            }
            else
            {
                string who = string.Join(" · ", new[] { profile.DisplayName, profile.ClassName }
                    .Where(part => !string.IsNullOrWhiteSpace(part)));
                string school = string.IsNullOrWhiteSpace(profile.SchoolName) ? "" : " — " + profile.SchoolName;
                EntStatus.Text = who.Length > 0 ? $"Connecté · {who}{school}" : "Connecté." + school;
            }
            EntConnect.Content = "Se reconnecter";
            EntDisconnect.Visibility = Visibility.Visible;
            if (string.IsNullOrWhiteSpace(NameField.Text) && _config.Ent.FirstName.Length > 0)
            {
                NameField.Text = _config.Ent.FirstName;
            }
            if (string.IsNullOrWhiteSpace(ClassField.Text) && _config.Ent.ClassName.Length > 0)
            {
                ClassField.Text = _config.Ent.ClassName;
            }
        }
        else
        {
            EntQuickConnect.Content = "Se connecter à l'ENT · ÉduConnect";
            EntStatus.Text = "Pas encore connecté : l'emploi du temps et le cahier de textes en ont besoin.";
            EntConnect.Content = "Se connecter";
            EntDisconnect.Visibility = Visibility.Collapsed;
        }
    }

    private async Task SearchEntAsync()
    {
        string text = EntSearch.Text.Trim();
        EntResults.Children.Clear();
        if (text.Length < 3)
        {
            EntSearchStatus.Text = "Écris au moins trois lettres du nom de ton établissement.";
            return;
        }

        EntSearchButton.IsEnabled = false;
        EntSearchStatus.Text = "Recherche…";
        try
        {
            IReadOnlyList<EntSchool> schools = await _schools.SearchAsync(text);
            if (schools.Count == 0)
            {
                EntSearchStatus.Text = "Aucun établissement trouvé. Essaie le nom complet.";
                return;
            }

            EntSearchStatus.Text = schools.Count > 8
                ? "Choisis ton établissement ; ajoute la ville pour affiner la liste."
                : "Choisis ton établissement.";
            foreach (EntSchool school in schools)
            {
                var choice = new Button
                {
                    Content = school.Label,
                    Style = (Style)FindResource("QuietButton"),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 4, 0, 0),
                };
                choice.Click += (_, _) =>
                {
                    _ent.Disconnect();
                    _ent.Auth.UseSchool(school);
                    RefreshEnt();
                    EntResults.Children.Clear();
                    EntSearchStatus.Text = $"ENT réglé sur {school.Name}. Connexion…";
                    _entLogin();
                };
                EntResults.Children.Add(choice);
            }
        }
        catch (Exception ex)
        {
            EntSearchStatus.Text = "Recherche impossible : " + ex.Message;
        }
        finally
        {
            EntSearchButton.IsEnabled = true;
        }
    }

    public void Reload()
    {
        _loading = true;
        GroqField.Password = _secrets.Get("groq");
        OpenRouterField.Password = _secrets.Get("openrouter");
        ElevenVoiceField.Text = _config.Voice.ElevenVoiceId;
        MoodleUrlField.Text = _config.Moodle.Url;
        _loading = false;
        RefreshEnt();
        UpdateKeyHints();
        RefreshVoice();
        RefreshWake();
    }

    public void RefreshHotkeyDisplay()
    {
        UpdateHotkeyDisplay();
        HotkeyStatus.Text = "Raccourci modifié depuis Windows ; la combinaison affichée est active.";
    }

    private void HotkeyField_PreviewKeyDown(object sender, KeyEventArgs e)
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
            HotkeyStatus.Text = "Choisis une touche avec Ctrl, Alt ou Maj.";
            return;
        }

        uint winModifiers = 0;
        if ((modifiers & ModifierKeys.Alt) != 0) winModifiers |= 0x0001;
        if ((modifiers & ModifierKeys.Control) != 0) winModifiers |= 0x0002;
        if ((modifiers & ModifierKeys.Shift) != 0) winModifiers |= 0x0004;
        if ((modifiers & ModifierKeys.Windows) != 0) winModifiers |= 0x0008;

        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (_updateHotkey(winModifiers, virtualKey))
        {
            HotkeyStatus.Text = "Raccourci enregistré.";
            UpdateHotkeyDisplay();
        }
        else
        {
            HotkeyStatus.Text = "Raccourci indisponible ; l'ancien raccourci est conservé.";
            UpdateHotkeyDisplay();
        }
    }

    private void UpdateHotkeyDisplay()
    {
        HotkeyField.Text = HotkeyFormatter.Format(_config.Hotkey.Modifiers, _config.Hotkey.Key);
    }

    private void SaveIdentity()
    {
        _config.StudentName = NameField.Text.Trim();
        _config.ClassName = ClassField.Text.Trim();
        _config.Save();
    }

    private void SaveElevenKey()
    {
        if (string.IsNullOrWhiteSpace(ElevenField.Password))
        {
            ElevenStatus.Text = "Colle d'abord une clé ElevenLabs.";
            return;
        }
        _secrets.Set("elevenlabs", ElevenField.Password.Trim());
        ElevenField.Clear();
        ElevenStatus.Text = "Clé chiffrée enregistrée.";
        UpdateKeyHints();
        RefreshVoice();
    }

    private void SaveKeysNow()
    {
        if (!string.IsNullOrWhiteSpace(GroqField.Password)) _secrets.Set("groq", GroqField.Password.Trim());
        if (!string.IsNullOrWhiteSpace(OpenRouterField.Password)) _secrets.Set("openrouter", OpenRouterField.Password.Trim());
        if (!string.IsNullOrWhiteSpace(UnoRouterField.Password)) _secrets.Set("unorouter", UnoRouterField.Password.Trim());
        GroqField.Clear();
        OpenRouterField.Clear();
        UnoRouterField.Clear();
        KeysStatus.Text = "Clés chiffrées enregistrées sur cet ordinateur.";
        UpdateKeyHints();
        KeysChanged?.Invoke();
    }

    /// <summary>Un rapport lisible à coller dans un message d'aide, sans aucune clé.</summary>
    private void CopyDiagnostic()
    {
        var report = new StringBuilder();
        report.AppendLine($"Jarvis {typeof(SettingsPage).Assembly.GetName().Version?.ToString(3)}");
        report.AppendLine($"Système : {Environment.OSVersion.VersionString} — .NET {Environment.Version}");
        string providers = string.Join(", ", Providers
            .Where(provider => _secrets.Get(provider.Key).Length > 0)
            .Select(provider => provider.Name));
        report.AppendLine($"Fournisseur : {(providers.Length == 0 ? "aucune clé" : providers)}");
        string school = string.IsNullOrWhiteSpace(_config.Ent.SchoolName) ? "" : " (" + _config.Ent.SchoolName + ")";
        report.AppendLine($"ENT : {(_ent.Connected ? "connecté" : "non connecté")}{school}");
        string engine = _config.Voice.Engine switch
        {
            VoiceEngines.ElevenLabs => "ElevenLabs",
            VoiceEngines.Neural => "voix naturelles (Edge)",
            _ => "Windows",
        };
        string voice = SystemVoices.Pick(_config.Voice.VoiceName)?.Label ?? "aucune voix installée";
        report.AppendLine($"Voix : {(_config.Voice.Enabled ? "activée" : "désactivée")}, {engine}, {voice}");
        string moodleState = string.IsNullOrWhiteSpace(_config.Moodle.Url)
            ? "non réglé"
            : _config.Moodle.Url + (_secrets.Get(MoodleClient.TokenSecret).Length > 0 ? " (jeton présent)" : " (sans jeton)");
        report.AppendLine($"Moodle : {moodleState}");
        report.AppendLine($"Mot d'activation : {(_config.Wake.Enabled ? "activé" : "désactivé")}, "
            + $"module {(WakeWord.Installed ? "installé" : "absent")}");

        string folder = AppConfig.Folder;
        report.AppendLine("Données : " + folder);
        string errorFile = Path.Combine(folder, "ent-error.txt");
        if (File.Exists(errorFile))
        {
            string text;
            try
            {
                text = File.ReadAllText(errorFile).Trim();
            }
            catch (IOException)
            {
                text = "(illisible)";
            }
            report.AppendLine("Dernière erreur ENT :");
            report.AppendLine(text.Length <= 600 ? text : text[..597] + "…");
        }

        try
        {
            Clipboard.SetText(report.ToString());
            ReportStatus.Text = "Rapport copié.";
        }
        catch (Exception)
        {
            ReportStatus.Text = "Le presse-papiers a refusé le texte.";
        }
    }

    private void UpdateKeyHints()
    {
        GroqHint.Text = string.IsNullOrWhiteSpace(_secrets.Get("groq"))
            ? "Colle ici ta clé Groq." : "Clé Groq déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        OpenRouterHint.Text = string.IsNullOrWhiteSpace(_secrets.Get("openrouter"))
            ? "Colle ici ta clé OpenRouter." : "Clé OpenRouter déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        UnoRouterHint.Text = string.IsNullOrWhiteSpace(_secrets.Get("unorouter"))
            ? "Colle ici ta clé UnoRouter. Plus de 100 modèles gratuits finissent par « :free »."
            : "Clé UnoRouter déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        ElevenHint.Text = string.IsNullOrWhiteSpace(_secrets.Get("elevenlabs"))
            ? "Colle ici ta clé ElevenLabs."
            : "Clé ElevenLabs déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
    }

    private void OpenProviderKeyPage(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    public event Action? KeysChanged;
}
