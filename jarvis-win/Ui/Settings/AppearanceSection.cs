namespace Jarvis.Ui;

/// <summary>La taille de la boule : le seul réglage d'apparence, appliqué aussitôt.</summary>
internal sealed class AppearanceSection(SettingsPage page, SettingsContext context)
{
    private bool _loading = true;

    public void Bind()
    {
        page.SizeSlider.Value = context.Config.Ui.OrbSize;
        page.SizeLabel.Text = $"Taille  {(int)page.SizeSlider.Value} px";
        page.SizeSlider.ValueChanged += (_, _) =>
        {
            page.SizeLabel.Text = $"Taille  {(int)page.SizeSlider.Value} px";
            if (_loading)
            {
                return;
            }
            context.Config.Ui.OrbSize = (int)page.SizeSlider.Value;
            context.Config.Save();
            context.AppearanceChanged();
        };
        _loading = false;
    }
}
