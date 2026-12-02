using System.Diagnostics;
using System.IO;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le cerveau (coffre de notes Markdown), les compétences et les connecteurs MCP.
/// </summary>
internal sealed class MemorySection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.BrainPath.Text = context.Brain.Root;
        page.BrainStatus.Text = "Se met à jour au démarrage et toutes les 30 minutes.";
        page.BrainSync.Click += async (_, _) => await SyncAsync();
        page.BrainOpen.Click += (_, _) => Open(context.Brain.Root, page.BrainStatus);

        var skills = new Skills();
        int count = skills.All.Count;
        page.SkillsPath.Text = $"{count} compétence{(count > 1 ? "s" : "")} — {Skills.Folder}";
        page.SkillsOpen.Click += (_, _) => Open(Skills.Folder, page.ConnectorStatus);
        page.McpOpen.Click += (_, _) => OpenConfig();
        page.McpTest.Click += async (_, _) => await TestConnectorsAsync();
    }

    private async Task SyncAsync()
    {
        page.BrainSync.IsEnabled = false;
        page.BrainStatus.Text = "Synchronisation…";
        bool ok = await context.Brain.SyncAsync();
        page.BrainStatus.Text = ok
            ? "Notes à jour : " + DateTime.Now.ToString("HH:mm") + "."
            : "Synchronisation impossible : " + context.Brain.LastError;
        page.BrainSync.IsEnabled = true;
    }

    /// <summary>Ouvre un dossier dans l'explorateur, en le créant s'il n'existe pas.</summary>
    private static void Open(string folder, System.Windows.Controls.TextBlock status)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            status.Text = "Dossier indisponible : " + ex.Message;
        }
    }

    private void OpenConfig()
    {
        try
        {
            McpSettings.EnsureFile();
            Process.Start(new ProcessStartInfo(McpSettings.FilePath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            page.ConnectorStatus.Text = "Fichier indisponible : " + ex.Message;
        }
    }

    private async Task TestConnectorsAsync()
    {
        page.McpTest.IsEnabled = false;
        page.ConnectorStatus.Text = "Connexion aux serveurs…";
        try
        {
            string report;
            if (context.Mcp is not null)
            {
                // Les connecteurs déjà lancés par Jarvis : pas de deuxième copie.
                report = await context.Mcp.TestAsync();
            }
            else
            {
                using var host = new McpHost(McpSettings.Load());
                report = await host.RefreshAsync();
            }
            if (!context.Config.Control.Enabled)
            {
                report += Environment.NewLine +
                          "Contrôle de l'ordinateur coupé : ces outils ne sont pas proposés au modèle.";
            }
            page.ConnectorStatus.Text = report;
        }
        catch (Exception ex)
        {
            page.ConnectorStatus.Text = "Test impossible : " + ex.Message;
        }
        finally
        {
            page.McpTest.IsEnabled = true;
        }
    }
}
