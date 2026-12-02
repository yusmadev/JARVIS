using System.Windows;
using System.Windows.Media;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// « Hey Jarvis » : installation du module, interrupteur, seuil de détection,
/// note en direct et test au micro de trois secondes.
/// </summary>
internal sealed class WakeSection(SettingsPage page, SettingsContext context)
{
    private WakeMeter? _meter;

    public void Bind()
    {
        page.WakeToggle.IsChecked = context.Config.Wake.Enabled;
        page.WakeToggle.Click += async (_, _) => await ToggleAsync();
        page.WakeTest.Click += async (_, _) => await TestAsync();
        page.WakeThreshold.Value = Math.Clamp(context.Config.Wake.Threshold, 0.15, 0.9);
        page.WakeThresholdText.Text = context.Config.Wake.Threshold.ToString("0.00");
        page.WakeThreshold.ValueChanged += (_, _) => SaveThreshold();
        page.WakeListen.Click += (_, _) => ToggleMeter();
        page.Unloaded += (_, _) => StopMeter();
        page.WakeInstall.Click += async (_, _) => await InstallAsync();
        Refresh();
    }

    public void Refresh()
    {
        page.WakeToggle.IsChecked = context.Config.Wake.Enabled;
        bool installed = WakeWord.Installed;
        page.WakeInstall.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        // Le test n'a de sens qu'avec le module : tant qu'il manque, on le dit
        // par une pastille et le bouton reste éteint, au lieu d'échouer au clic.
        page.WakeTest.IsEnabled = installed;
        page.WakeListen.IsEnabled = installed;
        page.WakeSoon.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;

        if (!installed)
        {
            page.WakeStatus.Text = "Le module d'écoute (~4 Mo) n'est pas encore téléchargé.";
            return;
        }
        if (context.Wake is null)
        {
            page.WakeStatus.Text = "Module installé.";
            return;
        }
        if (context.Wake.Running)
        {
            page.WakeStatus.Text = "J'écoute en fond : dis « Hey Jarvis » pour parler.";
        }
        else if (!context.Config.Wake.Enabled)
        {
            page.WakeStatus.Text = "Désactivé ; le raccourci clavier reste disponible.";
        }
        else
        {
            page.WakeStatus.Text = context.Wake.LastError.Length > 0
                ? context.Wake.LastError
                : "Le module va démarrer…";
        }
    }

    private async Task ToggleAsync()
    {
        bool wanted = page.WakeToggle.IsChecked == true;
        if (wanted && !WakeWord.Installed)
        {
            page.WakeToggle.IsEnabled = false;
            page.WakeStatus.Text = "Téléchargement du module d'écoute…";
            try
            {
                await WakeWord.InstallAsync(new Progress<string>(text => page.WakeStatus.Text = text));
            }
            catch (Exception ex)
            {
                page.WakeStatus.Text = "Téléchargement impossible : " + ex.Message;
                page.WakeToggle.IsChecked = false;
                page.WakeToggle.IsEnabled = true;
                return;
            }
            page.WakeToggle.IsEnabled = true;
        }

        context.Config.Wake.Enabled = wanted;
        context.Config.Save();
        context.WakeToggled?.Invoke(wanted);
        Refresh();
    }

    private async Task InstallAsync()
    {
        page.WakeInstall.IsEnabled = false;
        page.WakeStatus.Text = "Téléchargement du module d'écoute…";
        try
        {
            await WakeWord.InstallAsync(new Progress<string>(text => page.WakeStatus.Text = text));
            page.WakeStatus.Text = "Module installé. Coche la case pour m'écouter en fond.";
        }
        catch (Exception ex)
        {
            page.WakeStatus.Text = "Téléchargement impossible : " + ex.Message;
        }
        finally
        {
            page.WakeInstall.IsEnabled = true;
            Refresh();
        }
    }

    private void SaveThreshold()
    {
        if (!page.IsLoaded)
        {
            return;
        }
        context.Config.Wake.Threshold = Math.Round(page.WakeThreshold.Value, 2);
        page.WakeThresholdText.Text = context.Config.Wake.Threshold.ToString("0.00");
        context.Config.Save();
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
            page.WakeTestStatus.Text = "Télécharge d'abord le module d'écoute.";
            return;
        }

        // Un seul client à la fois sur le micro : l'écoute de fond s'arrête.
        if (context.Wake?.Running == true)
        {
            await Task.Run(() => context.Wake.Stop());
        }

        page.WakeListen.Content = "Arrêter l'écoute";
        page.WakeMeterBar.Visibility = Visibility.Visible;
        page.WakeMeterBar.Value = 0;
        page.WakeMeterScore.Text = "Score en direct : parle, le chiffre monte.";
        _meter = WakeWord.StartMeter(score => page.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_meter is null)
            {
                return;
            }
            double threshold = Math.Clamp(context.Config.Wake.Threshold, 0.15, 0.9);
            page.WakeMeterBar.Value = Math.Clamp(score, 0, 1);
            page.WakeMeterScore.Text = $"Score {score:0.00} · seuil {threshold:0.00}" +
                                       (score >= threshold ? " · mot entendu" : "");
            page.WakeMeterBar.Foreground = score >= threshold
                ? new SolidColorBrush(Color.FromRgb(0x1F, 0xA8, 0x8C))
                : (Brush)page.FindResource("Accent");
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
        page.WakeListen.Content = "Écouter en direct";
        page.WakeMeterBar.Visibility = Visibility.Collapsed;
        if (context.Config.Wake.Enabled && context.Wake?.Running != true)
        {
            context.Wake?.Start();
        }
        Refresh();
    }

    /// <summary>
    /// Test au micro : coupe l'écoute en fond, enregistre trois secondes et affiche
    /// la meilleure note obtenue pour « Hey Jarvis ».
    /// </summary>
    private async Task TestAsync()
    {
        if (_meter is not null)
        {
            StopMeter();
        }
        if (!WakeWord.Installed)
        {
            page.WakeTestStatus.Text = "Télécharge d'abord le module d'écoute.";
            return;
        }

        bool wasListening = context.Wake?.Running == true;
        page.WakeTest.IsEnabled = false;
        page.WakeToggle.IsEnabled = false;
        page.WakeTestStatus.Text = "Écoute de 3 s… dis « Hey Jarvis » deux fois.";
        try
        {
            if (context.Wake is not null)
            {
                await Task.Run(() => context.Wake.Stop());
                if (context.Wake.Running)
                {
                    page.WakeTestStatus.Text = "Le micro est resté pris par l'écoute en fond ; réessaie dans un instant.";
                    return;
                }
            }

            float score = await WakeWord.MeasureAsync(TimeSpan.FromSeconds(3));
            double threshold = Math.Clamp(context.Config.Wake.Threshold, 0.15, 0.9);
            page.WakeTestStatus.Text = score >= threshold
                ? $"Note {score:0.00} sur un seuil de {threshold:0.00} : le mot est reconnu."
                : $"Note {score:0.00} sur un seuil de {threshold:0.00} : le mot n'est pas reconnu. " +
                  "Rapproche-toi du micro et réessaie.";
        }
        catch (Exception ex)
        {
            page.WakeTestStatus.Text = "Test impossible : " + ex.Message;
        }
        finally
        {
            page.WakeTest.IsEnabled = true;
            page.WakeToggle.IsEnabled = true;
            if (wasListening && context.Config.Wake.Enabled)
            {
                context.Wake?.Start();
            }
            Refresh();
        }
    }
}
