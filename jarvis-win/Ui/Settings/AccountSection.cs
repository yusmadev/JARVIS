using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le compte (Supabase), la liste des connexions et le démarrage avec Windows :
/// les trois choses qu'on veut voir d'un coup d'œil quand quelque chose ne
/// répond plus.
/// </summary>
internal sealed class AccountSection(SettingsPage page, SettingsContext context)
{
    private Supabase Client => new(context.Config, context.Secrets);

    public void Bind()
    {
        page.SupabaseUrlField.Text = context.Config.Supabase.Url;
        page.AccountSignIn.Click += (_, _) => OpenAccount();
        page.AccountSignOut.Click += async (_, _) => await SignOutAsync();
        page.AccountSave.Click += (_, _) => SaveProject();
        page.AccountPresentation.Click += (_, _) => OpenPresentation();
        page.ConnectionsCheck.Click += async (_, _) => await CheckAsync();
        page.StartupToggle.Click += (_, _) => SetStartup(page.StartupToggle.IsChecked == true);
        page.StartupToggle.IsChecked = Autostart.Enabled;
        Refresh();
    }

    public void Refresh()
    {
        page.SupabaseUrlField.Text = context.Config.Supabase.Url;
        if (Client.SignedIn)
        {
            string email = Client.Email;
            page.AccountStatus.Text = "Connecté" + (email.Length > 0 ? " (" + email + ")" : "") + ".";
            page.AccountSignOut.IsEnabled = true;
        }
        else
        {
            page.AccountStatus.Text = Client.Configured
                ? "Aucun compte connecté — facultatif."
                : "Projet Supabase non configuré : renseigne l'adresse et la clé publique ci-dessous.";
            page.AccountSignOut.IsEnabled = false;
        }
        page.StartupToggle.IsChecked = Autostart.Enabled;
        BuildConnections();
    }

    private void OpenAccount()
    {
        if (!Client.Configured)
        {
            page.AccountNote.Text = "Renseigne d'abord l'adresse du projet et sa clé publique.";
            return;
        }
        AccountWindow window = new(context.Config, context.Secrets)
        {
            Owner = Window.GetWindow(page),
        };
        if (window.ShowDialog() == true)
        {
            page.AccountNote.Text = "Compte connecté.";
            page.AccountSignIn.Content = "Changer de compte";
        }
        Refresh();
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
        page.AccountSignIn.Content = "Se connecter";
        Refresh();
    }

    private void SaveProject()
    {
        string url = page.SupabaseUrlField.Text.Trim();
        if (url.Length > 0 &&
            (!Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed) || parsed.Scheme != Uri.UriSchemeHttps))
        {
            page.AccountNote.Text = "L'adresse doit commencer par https://";
            return;
        }
        context.Config.Supabase.Url = url.TrimEnd('/');
        context.Config.Save();
        string key = page.SupabaseKeyField.Password.Trim();
        if (key.Length > 0)
        {
            context.Secrets.Set(Supabase.AnonSecret, key);
        }
        page.SupabaseKeyField.Password = "";
        page.AccountNote.Text = Client.Configured
            ? "Projet enregistré."
            : "Adresse enregistrée. Ajoute la clé publique pour activer le compte.";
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
        Add("Moodle", moodle.Configured ? "configuré" : "non configuré", moodle.Configured);
        bool feed = context.Config.Calendar.FeedUrl.Trim().Length > 0;
        Add("Agenda externe", feed ? "configuré" : "non configuré", feed);
        Add("Todoist", context.Secrets.Has(Todoist.TokenSecret) ? "jeton enregistré" : "non configuré",
            context.Secrets.Has(Todoist.TokenSecret));
        Add("Notion", context.Secrets.Has(Notion.TokenSecret) ? "jeton enregistré" : "non configuré",
            context.Secrets.Has(Notion.TokenSecret));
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
            Foreground = (Brush)Application.Current.FindResource(ready ? "Faint" : "Faint"),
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
