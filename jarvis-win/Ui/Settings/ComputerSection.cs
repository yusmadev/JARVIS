namespace Jarvis.Ui;

/// <summary>
/// L'interrupteur du contrôle de l'ordinateur. Décoché, les outils Windows et
/// les connecteurs MCP sont retirés du modèle et refusés s'ils sont appelés.
/// </summary>
internal sealed class ComputerSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.ControlToggle.IsChecked = context.Config.Control.Enabled;
        page.ControlToggle.Click += (_, _) =>
        {
            context.Config.Control.Enabled = page.ControlToggle.IsChecked == true;
            context.Config.Save();
        };
    }
}
