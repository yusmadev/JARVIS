using System.Windows;
using System.Windows.Input;
using Jarvis.Core.Ent;
using Microsoft.Web.WebView2.Core;

namespace Jarvis.Ui;

/// <summary>Fenêtre de connexion : le SSO de l'ENT dans WebView2, avec repli par URL.</summary>
public partial class EntLoginWindow : Window
{
    private readonly EntAuth _auth;
    private bool _completing;

    public EntLoginWindow(EntAuth auth)
    {
        InitializeComponent();
        _auth = auth;
        Title = "Connexion à " + auth.TargetName;
        Loaded += OnLoaded;
    }

    public EntProfile? Profile { get; private set; }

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
            if (EntAuth.IsCallback(args.Uri))
            {
                args.Cancel = true;
                _ = CompleteAsync(args.Uri);
            }
            else
            {
                Status.Text = "Connexion au service…";
            }
        };
        Browser.NavigationCompleted += (_, args) =>
        {
            if (!_completing)
            {
                Status.Text = args.IsSuccess
                    ? "Identifie-toi avec tes identifiants ÉduConnect."
                    : "La page n'a pas pu se charger.";
            }
        };

        try
        {
            string url = await _auth.BuildAuthorizeUrlAsync();
            Browser.Source = new Uri(url);
            Status.Text = "Identifie-toi avec tes identifiants ÉduConnect.";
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
        Status.Text = "Connexion réussie, récupération de ton emploi du temps…";
        try
        {
            Profile = await _auth.CompleteLoginAsync(callbackUrl);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _completing = false;
            Status.Text = ex.Message;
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
