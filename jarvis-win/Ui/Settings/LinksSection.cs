using System.IO;
using System.Net.Http;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Les deux liens sortants facultatifs : l'agenda ICS (une adresse, pas de
/// compte) et le jeton Todoist (chiffré comme les autres clés).
/// </summary>
internal sealed class LinksSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.CalendarField.Text = context.Config.Calendar.FeedUrl;
        page.LinksSave.Click += async (_, _) => await SaveAsync();
    }

    private async Task SaveAsync()
    {
        string url = page.CalendarField.Text.Trim();
        context.Config.Calendar.FeedUrl = url;
        context.Config.Save();

        string token = page.TodoistField.Password.Trim();
        if (token.Length > 0)
        {
            context.Secrets.Set(Todoist.TokenSecret, token);
        }

        string notionToken = page.NotionField.Password.Trim();
        if (notionToken.Length > 0)
        {
            context.Secrets.Set(Notion.TokenSecret, notionToken);
        }

        var report = new List<string>();
        if (url.Length > 0)
        {
            try
            {
                IReadOnlyList<CalendarEvent> events = await CalendarFeed.LoadAsync(url, 14);
                report.Add($"{events.Count} rendez-vous dans les 14 jours");
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UriFormatException
                                           or InvalidOperationException or TaskCanceledException)
            {
                report.Add("agenda illisible : " + ex.Message);
            }
        }
        if (token.Length > 0 || new Todoist(context.Secrets).Configured)
        {
            try
            {
                IReadOnlyList<TodoistTask> tasks = await new Todoist(context.Secrets).TasksAsync();
                report.Add($"{tasks.Count} tâche(s) Todoist");
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException
                                           or TaskCanceledException)
            {
                report.Add("Todoist : " + ex.Message);
            }
        }
        if (notionToken.Length > 0 || new Notion(context.Secrets).Configured)
        {
            try
            {
                IReadOnlyList<NotionPage> pages = await new Notion(context.Secrets).SearchAsync("");
                report.Add($"{pages.Count} page(s) Notion");
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException
                                           or TaskCanceledException)
            {
                report.Add("Notion : " + ex.Message);
            }
        }
        page.LinksStatus.Text = report.Count == 0
            ? "Rien à tester : ajoute une adresse ou un jeton."
            : string.Join(" · ", report);
        page.TodoistField.Password = "";
        page.NotionField.Password = "";
    }
}
