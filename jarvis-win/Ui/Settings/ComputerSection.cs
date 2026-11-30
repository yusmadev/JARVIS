using System.Windows.Controls;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// L'interrupteur du contrôle de l'ordinateur et les trois permissions de
/// classe. Décoché, les outils Windows et les connecteurs MCP sont retirés du
/// modèle et refusés. Les cases du dessous disent, pour chaque famille
/// d'action, si elle s'exécute sans demander.
/// </summary>
internal sealed class ComputerSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.ControlToggle.IsChecked = context.Config.Control.Enabled;
        page.ReadToggle.IsChecked = context.Config.Control.ClassIsAlways("lecture");
        page.WriteToggle.IsChecked = context.Config.Control.ClassIsAlways("ecriture");
        page.DestructiveToggle.IsChecked = context.Config.Control.ClassIsAlways("destructif");
        Sync();

        page.ControlToggle.Click += (_, _) =>
        {
            context.Config.Control.Enabled = page.ControlToggle.IsChecked == true;
            context.Config.Save();
            Sync();
        };
        // Une case décochée remet la classe en « demander » : personne ne veut
        // un réglage qui bloque silencieusement sans le dire dans l'interface.
        page.ReadToggle.Click += (_, _) => Toggle("lecture", page.ReadToggle);
        page.WriteToggle.Click += (_, _) => Toggle("ecriture", page.WriteToggle);
        page.DestructiveToggle.Click += (_, _) => Toggle("destructif", page.DestructiveToggle);
    }

    private void Toggle(string risk, CheckBox box)
    {
        context.Config.Control.SetClass(risk,
            box.IsChecked == true ? ControlSettings.Always : ControlSettings.Ask);
        context.Config.Save();
    }

    /// <summary>Les trois cases ne servent à rien quand le contrôle est coupé.</summary>
    private void Sync()
    {
        bool enabled = context.Config.Control.Enabled;
        page.ReadToggle.IsEnabled = enabled;
        page.WriteToggle.IsEnabled = enabled;
        page.DestructiveToggle.IsEnabled = enabled;
    }
}
