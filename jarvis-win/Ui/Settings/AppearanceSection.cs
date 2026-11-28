namespace Jarvis.Ui;

/// <summary>
/// La taille de la boule, la palette, la taille du texte et les animations.
/// La boule se redimensionne aussitôt ; la palette et l'échelle du texte sont
/// lues au démarrage, elles demandent donc un redémarrage.
/// </summary>
internal sealed class AppearanceSection(SettingsPage page, SettingsContext context)
{
    private bool _loading = true;

    public void Bind()
    {
        page.SizeSlider.Value = context.Config.Ui.OrbSize;
        page.SizeLabel.Text = Label();
        page.TextSizeSlider.Value = context.Config.Ui.TextScale;
        page.TextSizeLabel.Text = TextLabel();
        page.MotionToggle.IsChecked = context.Config.Ui.ReduceMotion;

        foreach ((string key, string label) in ThemePalette.Choices)
        {
            page.ThemeBox.Items.Add(new System.Windows.Controls.ComboBoxItem { Content = label });
        }
        page.ThemeBox.SelectedIndex = Array.FindIndex(ThemePalette.Choices,
            choice => choice.Key == context.Config.Ui.Theme) is int index && index >= 0
            ? index
            : 0;

        page.SizeSlider.ValueChanged += (_, _) =>
        {
            page.SizeLabel.Text = Label();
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
            page.TextSizeLabel.Text = TextLabel();
            if (_loading)
            {
                return;
            }
            context.Config.Ui.TextScale = Math.Round(page.TextSizeSlider.Value, 2);
            context.Config.Save();
        };
        page.ThemeBox.SelectionChanged += (_, _) =>
        {
            if (_loading || page.ThemeBox.SelectedIndex < 0)
            {
                return;
            }
            context.Config.Ui.Theme = ThemePalette.Choices[page.ThemeBox.SelectedIndex].Key;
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
    private string Label() => $"Taille  {OrbView.VisibleDiameter(page.SizeSlider.Value):0} px";

    private string TextLabel() => $"Taille du texte  {page.TextSizeSlider.Value * 100:0} %";
}
