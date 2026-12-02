using System.Windows;
using System.Windows.Input;
using Jarvis.Core;
using Microsoft.Web.WebView2.Core;

namespace Jarvis.Ui;

/// <summary>
/// La connexion au Moodle de l'établissement par son propre SSO (ÉduConnect,
/// CAS…). La page du lycée s'ouvre dans WebView2, l'élève s'identifie comme
/// d'habitude, et Moodle rend le jeton à Jarvis par le schéma
/// « jarvismoodle:// ». Aucun mot de passe ne traverse l'application.
/// </summary>
public partial class MoodleLoginWindow : Window
{
    private readonly MoodleClient _moodle;
    private bool _completing;

    public MoodleLoginWindow(MoodleClient moodle)
    {
        InitializeComponent();
        _moodle = moodle;
        Title = "Connexion à " + moodle.BaseUrl();
        AccountText.Text = moodle.BaseUrl();
        Loaded += OnLoaded;
    }

    /// <summary>Le nom du site, une fois le jeton accepté.</summary>
    public string SiteName { get; private set; } = "Moodle";

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await Browser.EnsureCoreWebView2Async();
        }
        catch (Exception ex)
        {
            Status.Text = "Impossible d'ouvrir le navigateur intégré : " + ex.Message;
            FallbackPanel.Visibility = Visibility.Visible;
            return;
        }

        Browser.CoreWebView2.Settings.AreDevToolsEnabled = false;
        Browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
        Browser.CoreWebView2.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            if (args.Uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                Browser.CoreWebView2.Navigate(args.Uri);
            }
        };

        Browser.NavigationStarting += (_, args) =>
        {
            if (MoodleClient.IsSsoCallback(args.Uri))
            {
                args.Cancel = true;
                _ = CompleteAsync(args.Uri);
            }
            else
            {
                Status.Text = "Identifie-toi comme d'habitude sur la page de ton lycée.";
            }
        };
        Browser.NavigationCompleted += (_, args) =>
        {
            if (!_completing)
            {
                Status.Text = args.IsSuccess
                    ? "Identifie-toi comme d'habitude : Jarvis reprend la main ensuite."
                    : "La page n'a pas pu se charger.";
            }
        };

        try
        {
            string url = _moodle.SsoLaunchUrl();
            Browser.Source = new Uri(url);
            Status.Text = "Identifie-toi comme d'habitude sur la page de ton lycée.";
        }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            FallbackPanel.Visibility = Visibility.Visible;
        }
    }

    private async Task CompleteAsync(string callbackUrl)
    {
        if (_completing)
        {
            return;
        }
        _completing = true;
        Status.Text = "Connexion réussie, lecture du site Moodle…";
        try
        {
            await _moodle.CompleteSsoAsync(callbackUrl);
            SiteName = await _moodle.SiteNameAsync();
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _completing = false;
            Status.Text = "Connexion impossible : " + ex.Message;
            FallbackPanel.Visibility = Visibility.Visible;
        }
    }

    private void OnToggleFallback(object sender, RoutedEventArgs e) =>
        FallbackPanel.Visibility = FallbackPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;

    private void OnValidateCallback(object sender, RoutedEventArgs e)
    {
        string text = CallbackBox.Text.Trim();
        if (text.Length == 0)
        {
            Status.Text = "Colle d'abord l'adresse de retour.";
            return;
        }
        _ = CompleteAsync(text);
    }

    private void OnTitleDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
