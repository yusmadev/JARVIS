namespace Jarvis.Ui;

/// <summary>
/// La taille de la boule, la taille du texte, les animations. Le thème suit
/// Windows et n'a pas de réglage : on affiche seulement lequel est actif.
/// </summary>
internal sealed class AppearanceSection(SettingsPage page, SettingsContext context)
{
    private bool _loading = true;

    public void Bind()
    {
        page.SizeSlider.Value = context.Config.Ui.OrbSize;
        page.SizeValue.Text = SizeText();
        page.TextSizeSlider.Value = context.Config.Ui.TextScale;
        page.TextSizeValue.Text = TextText();
        page.MotionToggle.IsChecked = context.Config.Ui.ReduceMotion;
        page.ThemeValue.Text = ThemePalette.Label;

        // Windows peut changer de thème pendant que les réglages sont ouverts.
        ThemePalette.Changed += () => page.Dispatcher.BeginInvoke(
            new Action(() => page.ThemeValue.Text = ThemePalette.Label));

        page.SizeSlider.ValueChanged += (_, _) =>
        {
            page.SizeValue.Text = SizeText();
            if (_loading)
            {
                return;
            }
            context.Config.Ui.OrbSize = (int)page.SizeSlider.Value;
            context.Config.Save();
            context.AppearanceChanged();
        };
        page.TextSizeSlider.ValueChanged += (_, _) =>
        {
            page.TextSizeValue.Text = TextText();
            if (_loading)
            {
                return;
            }
            context.Config.Ui.TextScale = Math.Round(page.TextSizeSlider.Value, 2);
            context.Config.Save();
        };
        page.MotionToggle.Click += (_, _) =>
        {
            context.Config.Ui.ReduceMotion = page.MotionToggle.IsChecked == true;
            context.Config.Save();
            Motion.ForceReduce = context.Config.Ui.ReduceMotion;
        };
        _loading = false;
    }

    /// <summary>
    /// Le curseur donne la place, la boule en occupe 84 % : on annonce le
    /// diamètre réellement dessiné, sinon le réglage ment de 16 %.
    /// </summary>
    private string SizeText() => $"{OrbView.VisibleDiameter(page.SizeSlider.Value):0} px";

    private string TextText() => $"{page.TextSizeSlider.Value * 100:0} %";
}
