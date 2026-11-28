using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// La fenêtre de compte : connexion ou création, sur le projet Supabase de
/// l'élève. Elle ne bloque rien : « Plus tard » referme sans compte.
/// </summary>
public partial class AccountWindow : Window
{
    private readonly AppConfig _config;
    private readonly Supabase _supabase;
    private bool _signup;
    private bool _busy;

    public AccountWindow(AppConfig config, SecretStore secrets)
    {
        InitializeComponent();
        _config = config;
        _supabase = new Supabase(config, secrets);
        EmailField.Text = config.Supabase.Email;
        Submit.Click += async (_, _) => await SubmitAsync();
        SwitchMode.Click += (_, _) =>
        {
            _signup = !_signup;
            ApplyMode();
        };
        Later.Click += (_, _) => Close();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !_busy)
            {
                e.Handled = true;
                _ = SubmitAsync();
            }
        };
        Loaded += (_, _) =>
        {
            if (EmailField.Text.Length == 0)
            {
                EmailField.Focus();
            }
            else
            {
                PasswordField.Focus();
            }
        };
    }

    /// <summary>La session ouverte, lue par les réglages une fois la fenêtre fermée.</summary>
    public SupabaseSession? Session { get; private set; }

    private void ApplyMode()
    {
        Heading.Text = _signup ? "Créer un compte Jarvis" : "Ton compte Jarvis";
        Submit.Content = _signup ? "Créer mon compte" : "Se connecter";
        SwitchMode.Content = _signup ? "J'ai déjà un compte" : "Créer un compte";
        NamePanel.Visibility = _signup ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = "";
    }

    private async Task SubmitAsync()
    {
        if (_busy)
        {
            return;
        }
        string email = EmailField.Text.Trim();
        string password = PasswordField.Password;
        if (email.Length == 0 || !email.Contains('@'))
        {
            Status.Text = "Indique une adresse de courriel valide.";
            EmailField.Focus();
            return;
        }
        if (password.Length < 6)
        {
            Status.Text = "Le mot de passe doit faire au moins six caractères.";
            PasswordField.Focus();
            return;
        }

        _busy = true;
        Submit.IsEnabled = false;
        Status.Text = _signup ? "Création du compte…" : "Connexion…";
        try
        {
            Session = _signup
                ? await _supabase.SignUpAsync(email, password)
                : await _supabase.SignInAsync(email, password);

            _config.Supabase.Email = Session.Email.Length > 0 ? Session.Email : email;
            if (_config.StudentName.Trim().Length == 0)
            {
                string name = NameField.Text.Trim();
                if (name.Length == 0)
                {
                    name = Session.Name;
                }
                if (name.Length > 0)
                {
                    _config.StudentName = name;
                }
            }
            _config.Save();
            Status.Text = "Connecté.";
            DialogResult = true;
            Close();
        }
        catch (SupabaseException ex)
        {
            Status.Text = ex.Message;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Status.Text = "Supabase injoignable : vérifie l'adresse du projet et ta connexion.";
        }
        finally
        {
            _busy = false;
            Submit.IsEnabled = true;
        }
    }
}
