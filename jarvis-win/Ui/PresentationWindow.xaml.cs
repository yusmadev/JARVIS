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
            (new Supabase(config, secrets).SignedIn ? "connecté" : "non connecté") + ".";
        CloseButton.Click += (_, _) => Close();
        OpenAccount.Click += (_, _) => Open();
    }

    /// <summary>Ouvre la fenêtre de compte par-dessus, sans fermer la présentation.</summary>
    private void Open()
    {
        AccountWindow account = new AccountWindow(_config, _secrets) { Owner = this };
        bool? signedIn = account.ShowDialog();
        if (signedIn == true)
        {
            VersionText.Text = "Jarvis — compte : connecté.";
            Close();
        }
    }
}
