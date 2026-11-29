using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le compte (Google, par Supabase), la liste des connexions et le démarrage
/// avec Windows : les trois choses qu'on veut voir d'un coup d'œil quand
/// quelque chose ne répond plus.
/// </summary>
internal sealed class AccountSection(SettingsPage page, SettingsContext context)
{
    private Supabase Client => new(context.Secrets);

    public void Bind()
    {
        page.AccountSignIn.Click += async (_, _) => await SignInAsync();
        page.AccountSignOut.Click += async (_, _) => await SignOutAsync();
        page.AccountSend.Click += async (_, _) => await SendProfileAsync();
        page.AccountFetch.Click += async (_, _) => await FetchProfileAsync();
        page.AccountPresentation.Click += (_, _) => OpenPresentation();
        page.ConnectionsCheck.Click += async (_, _) => await CheckAsync();
        page.StartupToggle.Click += (_, _) => SetStartup(page.StartupToggle.IsChecked == true);
        page.StartupToggle.IsChecked = Autostart.Enabled;
        Refresh();
    }

    public void Refresh()
    {
        if (Client.SignedIn)
        {
            string email = Client.Email;
            page.AccountStatus.Text = "Connecté" + (email.Length > 0 ? " (" + email + ")" : "") + ".";
        }
        else
        {
            page.AccountStatus.Text = Supabase.Configured
                ? "Aucun compte connecté — facultatif, Jarvis fonctionne sans compte."
                : "Le compte n'est pas encore ouvert dans cette version de Jarvis.";
        }
        page.AccountSignIn.IsEnabled = Supabase.Configured;
        page.AccountSignOut.IsEnabled = Client.SignedIn;
        page.AccountSend.IsEnabled = Client.SignedIn;
        page.AccountFetch.IsEnabled = Client.SignedIn;
        page.StartupToggle.IsChecked = Autostart.Enabled;
        BuildConnections();
    }

    /// <summary>Un seul geste : Google s'ouvre dans le navigateur, la session revient.</summary>
    private async Task SignInAsync()
    {
        page.AccountSignIn.IsEnabled = false;
        string original = page.AccountSignIn.Content?.ToString() ?? "";
        page.AccountSignIn.Content = "Connexion dans le navigateur…";
        try
        {
            SupabaseSession session = await Client.SignInWithGoogleAsync();
            page.AccountNote.Text = session.Email.Length > 0
                ? "Connecté avec " + session.Email + "."
                : "Compte connecté.";
        }
        catch (Exception ex) when (ex is SupabaseException or OAuthException or HttpRequestException
                                       or TaskCanceledException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception)
        {
            page.AccountNote.Text = "Connexion impossible : " + ex.Message;
        }
        finally
        {
            page.AccountSignIn.Content = original;
            page.AccountSignIn.IsEnabled = Supabase.Configured;
            Refresh();
        }
    }

    private async Task SendProfileAsync()
    {
        page.AccountNote.Text = "Envoi du profil…";
        try
        {
            await Client.SaveProfileAsync(context.Config);
            page.AccountNote.Text = "Profil enregistré dans ton compte.";
        }
        catch (Exception ex) when (ex is SupabaseException or HttpRequestException or TaskCanceledException)
        {
            page.AccountNote.Text = "Envoi impossible : " + ex.Message;
        }
    }

    private async Task FetchProfileAsync()
    {
        page.AccountNote.Text = "Lecture du profil…";
        try
        {
            bool found = await Client.LoadProfileAsync(context.Config);
            page.AccountNote.Text = found
                ? "Profil repris depuis ton compte : prénom, classe, ton et palette."
                : "Aucun profil enregistré dans ce compte : envoie le tien d'abord.";
            if (found)
            {
                context.AppearanceChanged();
            }
        }
        catch (Exception ex) when (ex is SupabaseException or HttpRequestException or TaskCanceledException)
        {
            page.AccountNote.Text = "Lecture impossible : " + ex.Message;
        }
    }

    private void OpenPresentation()
    {
        PresentationWindow window = new(context.Config, context.Secrets)
        {
            Owner = Window.GetWindow(page),
        };
        window.ShowDialog();
        Refresh();
    }

    private async Task SignOutAsync()
    {
        await Client.SignOutAsync();
        page.AccountNote.Text = "Déconnecté : le profil local reste tel quel.";
        Refresh();
    }

    private void SetStartup(bool enabled)
    {
        if (!Autostart.Set(enabled))
        {
            page.AccountNote.Text = "Windows a refusé la modification du démarrage automatique.";
        }
        page.StartupToggle.IsChecked = Autostart.Enabled;
    }

    /// <summary>Une ligne par service : un point, son nom, et son état.</summary>
    private void BuildConnections()
    {
        page.ConnectionsList.Children.Clear();
        Supabase supabase = Client;
        Add("Compte", supabase.SignedIn ? "connecté" : "facultatif", supabase.SignedIn);
        int keys = new[] { "groq", "openrouter", "unorouter", "cerebras", "mistral", "gemini" }
            .Count(context.Secrets.Has);
        Add("Modèle de langage", keys == 0 ? "aucune clé" : keys + (keys > 1 ? " clés" : " clé"), keys > 0);
        Add("Mon Bureau Numérique", context.Ent.Connected ? "connecté" : "non connecté", context.Ent.Connected);
        MoodleClient moodle = new(context.Config, context.Secrets);
        Add("Moodle", moodle.Configured ? "connecté" : "non connecté", moodle.Configured);
        bool feed = context.Config.Calendar.FeedUrl.Trim().Length > 0;
        Add("Agenda externe", feed ? "configuré" : "non configuré", feed);
        bool todoist = OAuth.IsConnected(context.Secrets, OAuthApps.Todoist.Key);
        Add("Todoist", todoist ? "connecté" : "non connecté", todoist);
        bool notion = OAuth.IsConnected(context.Secrets, OAuthApps.Notion.Key);
        Add("Notion", notion ? "connecté" : "non connecté", notion);
        bool brave = context.Secrets.Has("brave");
        Add("Recherche web (Brave)", brave ? "clé enregistrée" : "Wikipédia seulement", brave);
    }

    private void Add(string name, string state, bool ready)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var dot = new TextBlock
        {
            Text = "●",
            FontSize = 9,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)(Application.Current.TryFindResource(ready ? "Accent" : "Faint")
                                 ?? Brushes.Gray),
        };
        var label = new TextBlock
        {
            Text = name,
            Style = (Style)Application.Current.FindResource("Caption"),
            Foreground = (Brush)Application.Current.FindResource("Ink"),
        };
        var value = new TextBlock
        {
            Text = state,
            Style = (Style)Application.Current.FindResource("Caption"),
            Foreground = (Brush)Application.Current.FindResource("Faint"),
        };
        Grid.SetColumn(label, 1);
        Grid.SetColumn(value, 2);
        row.Children.Add(dot);
        row.Children.Add(label);
        row.Children.Add(value);
        page.ConnectionsList.Children.Add(row);
    }

    private async Task CheckAsync()
    {
        page.ConnectionsStatus.Text = "Vérification…";
        var report = new List<string>();
        Supabase supabase = Client;
        if (supabase.SignedIn)
        {
            try
            {
                string email = await supabase.UserEmailAsync();
                report.Add("compte : " + (email.Length > 0 ? email : "session valide"));
            }
            catch (Exception ex) when (ex is SupabaseException or HttpRequestException or TaskCanceledException)
            {
                report.Add("compte : " + ex.Message);
            }
        }
        int keys = new[] { "groq", "openrouter", "unorouter", "cerebras", "mistral", "gemini" }
            .Count(context.Secrets.Has);
        report.Add(keys > 0 ? keys + " clé(s) de modèle" : "aucune clé de modèle");
        report.Add(context.Ent.Connected ? "ENT connecté" : "ENT non connecté");
        page.ConnectionsStatus.Text = string.Join(" · ", report);
        BuildConnections();
    }
}
