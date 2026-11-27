using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le Moodle de l'établissement : une adresse et un jeton de service. Le jeton
/// est chiffré et n'est jamais réaffiché ; vider le champ le laisse en place.
/// </summary>
internal sealed class MoodleSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.MoodleUrlField.Text = context.Config.Moodle.Url;
        page.MoodleUrlField.LostFocus += (_, _) =>
        {
            context.Config.Moodle.Url = page.MoodleUrlField.Text.Trim();
            context.Config.Save();
        };
        page.MoodleSave.Click += async (_, _) => await SaveAsync();
    }

    /// <summary>Relit l'adresse enregistrée (elle a pu changer hors des réglages).</summary>
    public void Reload() => page.MoodleUrlField.Text = context.Config.Moodle.Url;

    private async Task SaveAsync()
    {
        context.Config.Moodle.Url = page.MoodleUrlField.Text.Trim();
        context.Config.Save();
        if (!string.IsNullOrWhiteSpace(page.MoodleTokenField.Password))
        {
            context.Secrets.Set(MoodleClient.TokenSecret, page.MoodleTokenField.Password.Trim());
        }
        page.MoodleTokenField.Clear();

        page.MoodleSave.IsEnabled = false;
        page.MoodleStatus.Text = "Test en cours…";
        try
        {
            var moodle = new MoodleClient(context.Config, context.Secrets);
            string name = await moodle.SiteNameAsync();
            page.MoodleStatus.Text = $"Connecté à {name} : les échéances Moodle sont lues.";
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
