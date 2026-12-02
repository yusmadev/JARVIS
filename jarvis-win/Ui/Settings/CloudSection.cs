using System.Diagnostics;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// La carte « Sauvegarde en ligne » : envoyer les réglages et le profil dans
/// le projet Supabase, les relire, ou ouvrir le tableau de bord.
/// </summary>
internal sealed class CloudSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        page.CloudStatus.Text = context.Config.Cloud.Token.Length == 0
            ? "Rien d'envoyé pour l'instant."
            : "Ce PC a une ligne à lui, protégée par un jeton local.";

        page.CloudPush.Click += async (_, _) => await PushAsync();
        page.CloudPull.Click += async (_, _) => await PullAsync();
        page.CloudOpen.Click += (_, _) => Open();
    }

    private async Task PushAsync()
    {
        page.CloudPush.IsEnabled = false;
        page.CloudStatus.Text = "Envoi…";
        page.CloudStatus.Text = await Cloud.PushAsync(context.Config);
        page.CloudPush.IsEnabled = true;
    }

    private async Task PullAsync()
    {
        page.CloudPull.IsEnabled = false;
        page.CloudStatus.Text = "Lecture…";
        (bool ok, string message) = await Cloud.PullAsync(context.Config);
        page.CloudStatus.Text = message;
        page.CloudPull.IsEnabled = true;
        if (!ok)
        {
            return;
        }

        // Le profil et l'apparence ont pu changer : on redessine et le thème
        // restauré s'applique tout de suite, sans redémarrer.
        ThemePalette.Apply(context.Config);
        context.AppearanceChanged();
        page.Reload();
        Motion.Fade(page, 0.25);
    }

    private void Open()
    {
        CloudSettings cloud = context.Config.Cloud;
        if (!cloud.Ready)
        {
            page.CloudStatus.Text = "Aucune adresse Supabase.";
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(cloud.Url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            page.CloudStatus.Text = "Ouverture impossible : " + ex.Message;
        }
    }
}
