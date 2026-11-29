using System.Net.Http;
using System.Reflection;
using System.Windows;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// La présentation du logiciel : ce qu'il fait, les gestes, où vont les
/// données. Elle s'ouvre depuis les réglages, et sert aussi de « à propos ».
/// </summary>
public partial class PresentationWindow : Window
{
    private readonly AppConfig _config;
    private readonly SecretStore _secrets;

    public PresentationWindow(AppConfig config, SecretStore secrets)
    {
        InitializeComponent();
        _config = config;
        _secrets = secrets;
        HotkeyText.Text = "• " + HotkeyFormatter.Format(config.Hotkey.Modifiers, config.Hotkey.Key) +
                          " : parler à Jarvis (réglable).";
        VersionText.Text = "Jarvis " + (Assembly.GetExecutingAssembly()
            .GetName().Version?.ToString(3) ?? "2") +
            " — assistant scolaire pour Windows. Compte : " +
            (new Supabase(secrets).SignedIn ? "connecté" : "non connecté") + ".";
        CloseButton.Click += (_, _) => Close();
        OpenAccount.Click += async (_, _) => await OpenAsync();
    }

    /// <summary>La connexion Google s'ouvre dans le navigateur, sans quitter la présentation.</summary>
    private async Task OpenAsync()
    {
        OpenAccount.IsEnabled = false;
        try
        {
            await new Supabase(_secrets).SignInWithGoogleAsync();
            VersionText.Text = "Jarvis — compte : connecté.";
            Close();
        }
        catch (Exception ex) when (ex is SupabaseException or OAuthException or HttpRequestException
                                       or TaskCanceledException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception)
        {
            VersionText.Text = "Connexion impossible : " + ex.Message;
        }
        finally
        {
            OpenAccount.IsEnabled = true;
        }
    }
}
