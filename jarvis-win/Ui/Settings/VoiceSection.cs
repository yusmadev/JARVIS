using System.Windows;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>Une voix proposée dans la liste : son identifiant, son nom et sa note.</summary>
internal sealed record VoiceChoice(string Id, string Label, string Note)
{
    public override string ToString() => Label;
}

/// <summary>
/// La voix : moteur (naturelles, Windows, ElevenLabs), voix choisie, débit,
/// sensibilité de l'interruption, et les tests d'écoute.
/// </summary>
internal sealed class VoiceSection(SettingsPage page, SettingsContext context)
{
    private bool _loading = true;

    public void Bind()
    {
        page.VoiceToggle.IsChecked = context.Config.Voice.Enabled;
        page.VoiceToggle.Click += (_, _) =>
        {
            context.Config.Voice.Enabled = page.VoiceToggle.IsChecked == true;
            context.Config.Save();
        };

        page.VoiceBox.SelectionChanged += (_, _) => Choose();
        page.VoiceTest.Click += async (_, _) => await TestAsync();
        page.RateSlider.Value = context.Config.Voice.Rate;
        page.RateSlider.ValueChanged += (_, _) => ChangeRate();
        page.RateValue.Text = RateText();
        BindBargeIn();
        BindEngine();
        BindEleven();
        BindKokoro();

        // Le débit et la liste des voix se lisent dans la configuration : on les
        // remplit avant d'accepter le moindre enregistrement.
        _loading = false;
        FillVoices();
        Refresh();
    }

    /// <summary>Relit l'identifiant de voix ElevenLabs enregistré.</summary>
    public void Reload() => page.ElevenVoiceField.Text = context.Config.Voice.ElevenVoiceId;

    /// <summary>La liste des voix du moteur choisi (naturelles ou Windows).</summary>
    public void FillVoices()
    {
        bool previous = _loading;
        _loading = true;
        var list = new List<VoiceChoice>();
        if (context.Config.Voice.Engine == VoiceEngines.Neural)
        {
            foreach (EdgeVoice voice in EdgeTts.Voices)
            {
                list.Add(new VoiceChoice(voice.ShortName, voice.Label, voice.Note));
            }
            page.VoiceHeading.Text = "Voix naturelles";
        }
        else if (context.Config.Voice.Engine == VoiceEngines.Kokoro)
        {
            // Kokoro 1.0 n'a qu'une voix française : pas de liste à parcourir.
            list.Add(new VoiceChoice(KokoroTts.VoiceId, "Kokoro — voix française",
                "locale, hors ligne, modèle de " + KokoroTts.ModelSize));
            page.VoiceHeading.Text = "Voix locale";
        }
        else
        {
            foreach (SystemVoice voice in SystemVoices.Installed())
            {
                list.Add(new VoiceChoice(voice.Id, voice.Label, voice.Note));
            }
            page.VoiceHeading.Text = "Voix Windows";
        }

        page.VoiceBox.ItemsSource = list;
        VoiceChoice? picked = list.FirstOrDefault(voice => voice.Id == context.Config.Voice.VoiceName)
            ?? list.FirstOrDefault();
        page.VoiceBox.SelectedItem = picked;
        page.VoiceNote.Text = picked?.Note ?? "";
        if (picked is not null && context.Config.Voice.VoiceName != picked.Id)
        {
            context.Config.Voice.VoiceName = picked.Id;
            context.Config.Save();
        }
        _loading = previous;
    }

    /// <summary>Montre le panneau du moteur choisi et l'état de la clé ElevenLabs.</summary>
    public void Refresh()
    {
        int engine = page.EngineBox.SelectedIndex;
        page.WindowsVoicePanel.Visibility = engine == 2 ? Visibility.Collapsed : Visibility.Visible;
        page.ElevenPanel.Visibility = engine == 2 ? Visibility.Visible : Visibility.Collapsed;
        page.KokoroPanel.Visibility = engine == 3 ? Visibility.Visible : Visibility.Collapsed;
        RefreshPrivacy(engine);

        if (engine == 3)
        {
            page.KokoroStatus.Text = !KokoroTts.Installed
                ? "Modèle absent : télécharge-le une fois. En attendant, la voix Windows lit."
                : !KokoroTts.Ready
                    ? "Modèle installé, mais la voix française manque (dossier « voices ») : réinstalle Jarvis."
                    : "Prêt : la voix lit hors ligne.";
            page.KokoroDownload.IsEnabled = !KokoroTts.Installed;
        }

        if (engine == 2)
        {
            bool key = !string.IsNullOrWhiteSpace(context.Secrets.Get("elevenlabs"));
            page.ElevenStatus.Text = context.Voice.LastError.Length > 0
                ? context.Voice.LastError
                : key
                    ? "Clé enregistrée : ElevenLabs lit les réponses."
                    : "Sans clé, la voix naturelle continue de lire les réponses.";
        }
    }

    private void Choose()
    {
        if (_loading || page.VoiceBox.SelectedItem is not VoiceChoice chosen)
        {
            return;
        }
        context.Config.Voice.VoiceName = chosen.Id;
        page.VoiceNote.Text = chosen.Note;
        context.Config.Save();
    }

    /// <summary>Le débit en clair : « Rapide · 1,5× » se lit mieux que « +3 / 4 ».</summary>
    private string RateText()
    {
        int rate = (int)page.RateSlider.Value;
        string word = rate <= -2 ? "Lent" : rate >= 2 ? "Rapide" : "Normal";
        double speed = 1 + rate * 0.15;
        return $"{word} · {speed:0.0}×".Replace('.', ',');
    }

    /// <summary>Le message de confidentialité suit le moteur choisi.</summary>
    private void RefreshPrivacy(int engine)
    {
        page.VoicePrivacy.Text = engine switch
        {
            3 => "Tout reste sur cet ordinateur : la voix locale lit hors ligne.",
            1 => "Tout reste sur cet ordinateur : la voix de Windows lit hors ligne.",
            2 => "Le texte est envoyé à ElevenLabs pendant la lecture. Rien n'est conservé.",
            _ => "Le texte est envoyé à Microsoft pendant la lecture. Rien n'est conservé.",
        };
    }

    private void ChangeRate()
    {
        page.RateValue.Text = RateText();
        if (_loading)
        {
            return;
        }
        context.Config.Voice.Rate = (int)page.RateSlider.Value;
        context.Config.Save();
    }

    private async Task TestAsync()
    {
        if (!context.Config.Voice.Enabled)
        {
            page.VoiceStatus.Text = "Active d'abord la voix (case au-dessus).";
            return;
        }
        page.VoiceStatus.Text = "Lecture du test…";
        context.Voice.Speak("Bonjour. Voici un test de la voix : quatre-vingt-trois élèves, " +
                            "l'emploi du temps de jeudi, et un contrôle de mathématiques.");
        await Task.Delay(8000);
        page.VoiceStatus.Text = "";
    }

    /// <summary>Le niveau du micro pendant que Jarvis parle, et le seuil courant.</summary>
    private void OnBargeLevel(double level, double threshold, bool spoken)
    {
        if (!page.Dispatcher.CheckAccess())
        {
            page.Dispatcher.BeginInvoke(new Action(() => OnBargeLevel(level, threshold, spoken)));
            return;
        }
        page.BargeBar.Value = Math.Min(level, page.BargeBar.Maximum);
        page.BargeLevel.Text = spoken
            ? $"Niveau du micro : {level:0} — seuil {threshold:0} : prise de parole détectée, Jarvis se coupe."
            : $"Niveau du micro pendant que Jarvis parle : {level:0} — seuil {threshold:0}.";
    }

    private void BindBargeIn()
    {
        page.BargeSlider.Value = Math.Clamp(context.Config.Voice.BargeSensitivity, 0.4, 2.5);
        page.BargeValue.Text = page.BargeSlider.Value.ToString("0.0") + "×";
        BargeIn.Sensitivity = page.BargeSlider.Value;
        page.BargeSlider.ValueChanged += (_, _) =>
        {
            if (_loading)
            {
                return;
            }
            context.Config.Voice.BargeSensitivity = page.BargeSlider.Value;
            BargeIn.Sensitivity = page.BargeSlider.Value;
            page.BargeValue.Text = page.BargeSlider.Value.ToString("0.0") + "×";
            context.Config.Save();
        };
        BargeIn.Monitored += OnBargeLevel;
        page.Unloaded += (_, _) => BargeIn.Monitored -= OnBargeLevel;
    }

    private void BindEngine()
    {
        page.EngineBox.SelectedIndex = context.Config.Voice.Engine switch
        {
            VoiceEngines.ElevenLabs => 2,
            VoiceEngines.Windows => 1,
            VoiceEngines.Kokoro => 3,
            _ => 0,
        };
        page.EngineBox.SelectionChanged += (_, _) =>
        {
            if (_loading)
            {
                return;
            }
            string engine = page.EngineBox.SelectedIndex switch
            {
                3 => VoiceEngines.Kokoro,
                2 => VoiceEngines.ElevenLabs,
                1 => VoiceEngines.Windows,
                _ => VoiceEngines.Neural,
            };
            if (engine != context.Config.Voice.Engine)
            {
                // Une voix de Windows ne se lit pas avec ElevenLabs : on repart
                // de la voix par défaut du nouveau moteur.
                context.Config.Voice.VoiceName = "";
            }
            context.Config.Voice.Engine = engine;
            context.Config.Voice.NeuralChosen = true;
            context.Config.Save();
            FillVoices();
            Refresh();
        };
    }

    /// <summary>Le téléchargement du modèle local, une seule fois.</summary>
    private void BindKokoro()
    {
        page.KokoroDownload.Click += async (_, _) => await DownloadKokoroAsync();
    }

    private async Task DownloadKokoroAsync()
    {
        page.KokoroDownload.IsEnabled = false;
        page.KokoroStatus.Text = "Téléchargement de la voix locale…";
        var progress = new Progress<string>(text => page.KokoroStatus.Text = text);
        try
        {
            await KokoroTts.DownloadAsync(progress);
            page.KokoroStatus.Text = "Modèle installé : la voix lit hors ligne.";
            FillVoices();
        }
        catch (Exception ex)
        {
            page.KokoroStatus.Text = "Téléchargement impossible : " + ex.Message;
        }
        finally
        {
            page.KokoroDownload.IsEnabled = !KokoroTts.Installed;
        }
    }

    private void BindEleven()
    {
        page.ElevenVoiceField.Text = context.Config.Voice.ElevenVoiceId;
        page.ElevenVoiceField.LostFocus += (_, _) =>
        {
            context.Config.Voice.ElevenVoiceId = page.ElevenVoiceField.Text.Trim();
            context.Config.Save();
        };
        page.ElevenSave.Click += (_, _) => SaveElevenKey();
        page.ElevenTest.Click += async (_, _) => await TestElevenAsync();
        context.Voice.ErrorChanged += () => page.Dispatcher.BeginInvoke(new Action(Refresh));
    }

    private void SaveElevenKey()
    {
        if (string.IsNullOrWhiteSpace(page.ElevenField.Password))
        {
            page.ElevenStatus.Text = "Colle d'abord une clé ElevenLabs.";
            return;
        }
        context.Secrets.Set("elevenlabs", page.ElevenField.Password.Trim());
        page.ElevenField.Clear();
        page.ElevenStatus.Text = "Clé chiffrée enregistrée.";
        page.UpdateKeyHints();
        Refresh();
    }

    private async Task TestElevenAsync()
    {
        if (!context.Config.Voice.Enabled)
        {
            page.ElevenStatus.Text = "Active d'abord la voix (case au-dessus).";
            return;
        }
        page.ElevenStatus.Text = "Test en cours…";
        context.Voice.Speak("Bonjour, c'est Jarvis. Écoute ma voix.");
        await Task.Delay(4000);
        Refresh();
    }
}
