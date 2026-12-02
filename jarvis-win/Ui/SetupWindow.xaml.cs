using System.Windows;
using System.Diagnostics;
using System.Windows.Navigation;
using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// Configuration initiale : le chemin normal ne demande aucune clé. Un clic
/// ouvre la connexion OpenRouter (OAuth, la clé revient toute seule), ou
/// installe le modèle local si Ollama tourne. Les champs de clés restent là,
/// repliés, pour ceux qui en ont déjà une.
/// </summary>
public partial class SetupWindow : Window
{
    private readonly AppConfig _config;
    private readonly SecretStore _secrets;
    private readonly EntService _ent;
    private readonly Action _openEntLogin;
    private readonly Action _refresh;
    private bool _completed;
    private bool _busy;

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
        StartButton.Click += async (_, _) => await SignInAsync();
        LocalButton.Click += async (_, _) => await UseLocalAsync();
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
        // « Terminer » accepte zéro clé : c'était le message inverse de la page.
        FinishButton.Click += (_, _) => Complete();
        LaterButton.Click += (_, _) => Complete();
        RefreshEnt();
        // Après l'affichage : la sonde met deux secondes au pire, et le statut
        // ne doit pas annoncer « Ollama absent » avant d'avoir la réponse.
        Loaded += async (_, _) => await CheckLocalAsync();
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

    /// <summary>Le chemin normal : le navigateur fait la connexion, la clé revient seule.</summary>
    private async Task SignInAsync()
    {
        if (_busy)
        {
            return;
        }
        _busy = true;
        StartButton.IsEnabled = false;
        Validation.Text = "Connexion dans le navigateur…";
        try
        {
            string key = await OpenRouterAuth.SignInAsync();
            _secrets.Set("openrouter", key);
            Validation.Text = "Connecté : Jarvis peut répondre.";
            Complete();
        }
        catch (Exception ex)
        {
            Validation.Text = "Connexion impossible : " + ex.Message +
                              " — tu peux réessayer, ou utiliser le modèle local.";
        }
        finally
        {
            _busy = false;
            StartButton.IsEnabled = true;
        }
    }

    /// <summary>Le second chemin sans compte : Ollama sur cet ordinateur.</summary>
    private async Task UseLocalAsync()
    {
        if (_busy)
        {
            return;
        }
        _busy = true;
        LocalButton.IsEnabled = false;
        try
        {
            if (!await Ollama.ProbeAsync())
            {
                LocalStatus.Text = "Ollama n'est pas lancé. Télécharge-le sur ollama.com (gratuit), " +
                                   "lance-le, puis reviens ici : aucune clé ne sera demandée.";
                return;
            }
            string model = _config.Llm.Models.TryGetValue("ollama", out string? name)
                ? name
                : "qwen2.5:0.5b";
            if (!await Ollama.HasModelAsync(model))
            {
                LocalStatus.Text = "Téléchargement du modèle (une seule fois)…";
                var progress = new Progress<string>(text => LocalStatus.Text = text);
                await Ollama.PullAsync(model, progress);
            }
            LocalStatus.Text = "Modèle local prêt : Jarvis répond sans compte.";
            Complete();
        }
        catch (Exception ex)
        {
            LocalStatus.Text = "Modèle local impossible : " + ex.Message;
        }
        finally
        {
            _busy = false;
            LocalButton.IsEnabled = true;
        }
    }

    private async Task CheckLocalAsync()
    {
        if (!await Ollama.ProbeAsync() || !IsLoaded)
        {
            LocalStatus.Text = "Sans compte : installe Ollama (ollama.com), puis clique ci-dessus.";
            LocalButton.Content = "Utiliser le modèle local";
            return;
        }
        string model = _config.Llm.Models.TryGetValue("ollama", out string? name)
            ? name
            : "qwen2.5:0.5b";
        bool present = await Ollama.HasModelAsync(model);
        if (!IsLoaded)
        {
            return;
        }
        LocalButton.Content = present ? "Utiliser le modèle local" : "Télécharger le modèle local";
        LocalStatus.Text = present
            ? "Ollama est lancé et le modèle est installé : aucun compte nécessaire."
            : "Ollama est lancé : le modèle se télécharge une fois, puis plus rien n'est demandé.";
    }

    private void Complete()
    {
        string groq = GroqField.Password.Trim();
        string openRouter = OpenRouterField.Password.Trim();
        string unoRouter = UnoRouterField.Password.Trim();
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

    // Fermer la fenêtre par la croix ne compte pas comme « terminé » :
    // l'assistant revient au prochain démarrage. Seuls les boutons du bas
    // écrivent la configuration.
}
