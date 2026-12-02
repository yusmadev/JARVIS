using System.Windows;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;

namespace Jarvis.Ui;

/// <summary>
/// La fenêtre de connexion, une seule pour les deux services : la page du site
/// s'ouvre dans WebView2, l'élève s'identifie comme d'habitude, et le retour
/// (schéma « skoapp-prod:// » ou « jarvismoodle:// ») est capté au passage.
/// Le repli « coller l'URL de retour » sert quand le navigateur intégré ne
/// reçoit pas ce retour.
/// </summary>
public partial class LoginWindow : Window
{
    private readonly ILoginFlow _flow;
    private bool _completing;

    public LoginWindow(ILoginFlow flow)
    {
        InitializeComponent();
        _flow = flow;
        Title = "Connexion à " + flow.Title;
        TitleText.Text = "Connexion à " + flow.Title;
        AccountText.Text = flow.Account;
        CallbackHint.Text = "Si la page reste bloquée après la connexion, copie l'adresse " +
            "qui commence par " + flow.CallbackScheme + " et colle-la ici.";
        Loaded += OnLoaded;
    }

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
            if (_flow.IsCallback(args.Uri))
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
                    ? _flow.Prompt
                    : "La page n'a pas pu se charger.";
            }
        };

        try
        {
            string url = await _flow.StartUrlAsync();
            Browser.Source = new Uri(url);
            Status.Text = _flow.Prompt;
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
        Status.Text = _flow.DoneText;
        try
        {
            await _flow.CompleteAsync(callbackUrl);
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
