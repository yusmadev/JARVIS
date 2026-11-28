using System.Windows;
using System.Diagnostics;
using System.Windows.Navigation;
using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>Configuration initiale : enregistre les clés et peut ouvrir le SSO ENT.</summary>
public partial class SetupWindow : Window
{
    private readonly AppConfig _config;
    private readonly SecretStore _secrets;
    private readonly EntService _ent;
    private readonly Action _openEntLogin;
    private readonly Action _refresh;
    private bool _completed;

    public SetupWindow(AppConfig config, SecretStore secrets, EntService ent, Action openEntLogin, Action refresh)
    {
        InitializeComponent();
        FitToWorkArea();
        _config = config;
        _secrets = secrets;
        _ent = ent;
        _openEntLogin = openEntLogin;
        _refresh = refresh;

        GroqField.Password = secrets.Get("groq");
        OpenRouterField.Password = secrets.Get("openrouter");
        UnoRouterField.Password = secrets.Get("unorouter");
        EntButton.Click += (_, _) =>
        {
            Hide();
            _openEntLogin();
            EntStatus.Text = _ent.Connected ? "ENT connecté." : "Tu peux réessayer plus tard dans Jarvis.";
            Show();
            Activate();
        };
        PresentationButton.Click += (_, _) =>
            new PresentationWindow(config, secrets) { Owner = this }.ShowDialog();
        FinishButton.Click += (_, _) => Complete(requireKey: true);
        LaterButton.Click += (_, _) => Complete(requireKey: false);
        RefreshEnt();
    }

    /// <summary>Un petit écran ne laisse pas forcément 700 DIP de haut : la fenêtre s'y adapte.</summary>
    private void FitToWorkArea()
    {
        Rect area = SystemParameters.WorkArea;
        MaxWidth = Math.Max(360, area.Width - 32);
        MaxHeight = Math.Max(320, area.Height - 32);
        Width = Math.Min(Width, MaxWidth);
        Height = Math.Min(Height, MaxHeight);
    }

    public bool Completed => _completed;

    private void Complete(bool requireKey)
    {
        string groq = GroqField.Password.Trim();
        string openRouter = OpenRouterField.Password.Trim();
        string unoRouter = UnoRouterField.Password.Trim();
        if (requireKey && string.IsNullOrWhiteSpace(groq) &&
            string.IsNullOrWhiteSpace(openRouter) && string.IsNullOrWhiteSpace(unoRouter))
        {
            Validation.Text = "Colle au moins une clé ci-dessus, ou choisis « Continuer sans clé ».";
            return;
        }
        if (!string.IsNullOrWhiteSpace(groq)) _secrets.Set("groq", groq);
        if (!string.IsNullOrWhiteSpace(openRouter)) _secrets.Set("openrouter", openRouter);
        if (!string.IsNullOrWhiteSpace(unoRouter)) _secrets.Set("unorouter", unoRouter);
        _config.SetupCompleted = true;
        _config.Save();
        _completed = true;
        _refresh();
        Close();
    }

    private void RefreshEnt()
    {
        EntStatus.Text = _ent.Connected ? "ENT connecté." : "Non connecté — configuration facultative.";
    }

    private void OpenProviderKeyPage(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_completed && !_config.SetupCompleted)
        {
            _config.SetupCompleted = true;
            _config.Save();
        }
        base.OnClosing(e);
    }
}
