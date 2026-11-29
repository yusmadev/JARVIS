using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le Moodle de l'établissement : une adresse et les identifiants habituels.
/// Le mot de passe n'est jamais conservé : il sert une fois à obtenir un jeton,
/// et c'est le jeton qui reste, chiffré.
/// </summary>
internal sealed class MoodleSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.MoodleUrlField.Text = context.Config.Moodle.Url;
        page.MoodleUserField.Text = context.Config.Moodle.Username;
        page.MoodleUrlField.LostFocus += (_, _) => SaveAddresses();
        page.MoodleUserField.LostFocus += (_, _) => SaveAddresses();
        page.MoodleSave.Click += async (_, _) => await ConnectAsync();
    }

    /// <summary>Relit ce qui est enregistré (l'adresse a pu changer ailleurs).</summary>
    public void Reload()
    {
        page.MoodleUrlField.Text = context.Config.Moodle.Url;
        page.MoodleUserField.Text = context.Config.Moodle.Username;
    }

    private void SaveAddresses()
    {
        context.Config.Moodle.Url = page.MoodleUrlField.Text.Trim();
        context.Config.Moodle.Username = page.MoodleUserField.Text.Trim();
        context.Config.Save();
    }

    private async Task ConnectAsync()
    {
        SaveAddresses();
        page.MoodleSave.IsEnabled = false;
        page.MoodleStatus.Text = "Connexion en cours…";
        try
        {
            var moodle = new MoodleClient(context.Config, context.Secrets);
            string password = page.MoodlePasswordField.Password;
            if (password.Length > 0)
            {
                await moodle.LoginAsync(page.MoodleUserField.Text, password);
            }
            page.MoodlePasswordField.Clear();
            if (!moodle.Configured)
            {
                page.MoodleStatus.Text = "Renseigne l'adresse, ton identifiant et ton mot de passe.";
                return;
            }
            string name = await moodle.SiteNameAsync();
            page.MoodleStatus.Text = $"Connecté à {name} : les échéances Moodle sont lues.";
            context.RaiseKeysChanged();
        }
        catch (Exception ex)
        {
            page.MoodleStatus.Text = "Connexion impossible : " + ex.Message;
        }
        finally
        {
            page.MoodleSave.IsEnabled = true;
        }
    }
}
