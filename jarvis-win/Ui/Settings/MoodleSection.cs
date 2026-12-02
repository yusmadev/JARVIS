using System.Windows;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le Moodle de l'établissement : une adresse, puis la connexion du lycée.
/// C'est le chemin normal — un compte ÉduConnect ou CAS n'a pas de mot de passe
/// Moodle. La connexion directe par mot de passe reste proposée pour les
/// établissements qui l'autorisent ; le mot de passe n'est jamais conservé.
/// </summary>
internal sealed class MoodleSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.MoodleUrlField.Text = context.Config.Moodle.Url;
        page.MoodleUserField.Text = context.Config.Moodle.Username;
        page.MoodleUrlField.LostFocus += (_, _) => SaveAddresses();
        page.MoodleUserField.LostFocus += (_, _) => SaveAddresses();
        page.MoodleSso.Click += async (_, _) => await ConnectSsoAsync();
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

    /// <summary>La page du lycée s'ouvre : ÉduConnect, CAS, ce que le site demande.</summary>
    private async Task ConnectSsoAsync()
    {
        SaveAddresses();
        var moodle = new MoodleClient(context.Config, context.Secrets);
        if (moodle.BaseUrl().Length == 0)
        {
            page.MoodleStatus.Text = "Renseigne d'abord l'adresse de ton Moodle.";
            return;
        }
        page.MoodleSso.IsEnabled = false;
        page.MoodleStatus.Text = "Ouverture de la page de connexion…";
        try
        {
            var flow = new MoodleLoginFlow(moodle);
            var window = new LoginWindow(flow) { Owner = Window.GetWindow(page) };
            if (window.ShowDialog() == true)
            {
                page.MoodleStatus.Text = $"Connecté à {flow.SiteName} : les échéances Moodle sont lues.";
                context.RaiseKeysChanged();
            }
            else
            {
                page.MoodleStatus.Text = "Connexion annulée : rien n'a été enregistré.";
            }
        }
        catch (Exception ex) when (ex is MoodleException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception or UriFormatException)
        {
            page.MoodleStatus.Text = "Connexion impossible : " + ex.Message;
        }
        finally
        {
            page.MoodleSso.IsEnabled = true;
        }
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
