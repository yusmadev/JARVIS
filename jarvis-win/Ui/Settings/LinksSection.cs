using System.IO;
using System.Net.Http;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Les deux services qui s'ouvrent depuis un navigateur : l'agenda (une adresse
/// ICS, sans compte) et Todoist ou Notion, connectés par OAuth — aucune clé à
/// recopier, aucun mot de passe confié à l'application.
/// </summary>
internal sealed class LinksSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.CalendarField.Text = context.Config.Calendar.FeedUrl;
        page.LinksSave.Click += async (_, _) => await TestCalendarAsync();
        page.TodoistConnect.Click += async (_, _) => await ConnectAsync(OAuthApps.Todoist,
            page.TodoistConnect, page.TodoistStatus, "Todoist");
        page.TodoistDisconnect.Click += (_, _) => Disconnect(OAuthApps.Todoist, page.TodoistStatus);
        page.NotionConnect.Click += async (_, _) => await ConnectAsync(OAuthApps.Notion,
            page.NotionConnect, page.NotionStatus, "Notion");
        page.NotionDisconnect.Click += (_, _) => Disconnect(OAuthApps.Notion, page.NotionStatus);
        Refresh();
    }

    /// <summary>L'état des deux connexions, sans jamais afficher un jeton.</summary>
    public void Refresh()
    {
        bool todoist = OAuth.IsConnected(context.Secrets, OAuthApps.Todoist.Key);
        page.TodoistStatus.Text = todoist
            ? "Connecté : Jarvis lit tes tâches et peut en ajouter."
            : "Non connecté.";
        page.TodoistDisconnect.IsEnabled = todoist;

        bool notion = OAuth.IsConnected(context.Secrets, OAuthApps.Notion.Key);
        page.NotionStatus.Text = notion
            ? "Connecté : Jarvis retrouve les pages partagées avec l'intégration."
            : OAuthApps.NotionClientId.Length == 0
                ? "Bientôt disponible : l'application Notion de Jarvis n'est pas encore enregistrée."
                : "Non connecté.";
        page.NotionConnect.IsEnabled = OAuthApps.NotionClientId.Length > 0;
        page.NotionDisconnect.IsEnabled = notion;
    }

    private async Task ConnectAsync(OAuthApp app, System.Windows.Controls.Button button,
        System.Windows.Controls.TextBlock status, string label)
    {
        button.IsEnabled = false;
        string original = button.Content?.ToString() ?? "";
        button.Content = "Autorisation dans le navigateur…";
        try
        {
            await OAuth.SignInAsync(app, context.Secrets);
            status.Text = label + " connecté.";
            context.RaiseKeysChanged();
        }
        catch (Exception ex) when (ex is OAuthException or HttpRequestException or TaskCanceledException
                                       or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            status.Text = "Connexion " + label + " impossible : " + ex.Message;
        }
        finally
        {
            button.Content = original;
            button.IsEnabled = true;
            Refresh();
        }
    }

    private void Disconnect(OAuthApp app, System.Windows.Controls.TextBlock status)
    {
        OAuth.Disconnect(context.Secrets, app.Key);
        status.Text = "Déconnecté. Les jetons ont été effacés de cet ordinateur.";
        context.RaiseKeysChanged();
        Refresh();
    }

    private async Task TestCalendarAsync()
    {
        string url = page.CalendarField.Text.Trim();
        context.Config.Calendar.FeedUrl = url;
        context.Config.Save();
        if (url.Length == 0)
        {
            page.LinksStatus.Text = "Aucune adresse d'agenda enregistrée.";
            return;
        }
        try
        {
            IReadOnlyList<CalendarEvent> events = await CalendarFeed.LoadAsync(url, 14);
            page.LinksStatus.Text = $"{events.Count} rendez-vous dans les 14 jours.";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UriFormatException
                                       or InvalidOperationException or TaskCanceledException)
        {
            page.LinksStatus.Text = "Agenda illisible : " + ex.Message;
        }
    }
}
