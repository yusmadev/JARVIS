using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Les clés des fournisseurs de modèles. Aucune n'est jamais réaffichée : les
/// champs restent vides et l'indication dit seulement si une clé existe déjà.
/// </summary>
internal sealed class KeysSection(SettingsPage page, SettingsContext context)
{
    /// <summary>Les fournisseurs proposés, avec le nom du secret correspondant.</summary>
    internal static readonly (string Name, string Key)[] Providers =
    [
        ("Groq", "groq"),
        ("Cerebras", "cerebras"),
        ("Mistral", "mistral"),
        ("Gemini", "gemini"),
        ("OpenRouter", "openrouter"),
        ("UnoRouter", "unorouter"),
        ("Brave", "brave"),
    ];

    public void Bind()
    {
        page.GroqField.Password = context.Secrets.Get("groq");
        page.CerebrasField.Password = context.Secrets.Get("cerebras");
        page.MistralField.Password = context.Secrets.Get("mistral");
        page.GeminiField.Password = context.Secrets.Get("gemini");
        page.BraveField.Password = context.Secrets.Get("brave");
        page.OpenRouterField.Password = context.Secrets.Get("openrouter");
        page.UnoRouterField.Password = context.Secrets.Get("unorouter");
        page.SaveKeys.Click += (_, _) => Save();
        page.OpenRouterLogin.Click += async (_, _) => await SignInAsync();
        page.LocalPull.Click += async (_, _) => await PullLocalAsync();
        _ = RefreshLocalAsync();
        page.KeysStatus.Text = "Colle une clé ci-dessus et choisis Enregistrer les clés.";
        UpdateHints();
        RefreshHealth();
    }

    /// <summary>Relit les clés enregistrées, comme le faisait la page d'avant la découpe.</summary>
    public void Reload()
    {
        page.GroqField.Password = context.Secrets.Get("groq");
        page.OpenRouterField.Password = context.Secrets.Get("openrouter");
    }

    /// <summary>Rien de ce qui est affiché ici ne révèle une clé : seulement sa présence.</summary>
    public void UpdateHints()
    {
        page.GroqHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("groq"))
            ? "Colle ici ta clé Groq — la seule vraiment utile : elle couvre le texte et la dictée."
            : "Clé Groq déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        page.OpenRouterHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("openrouter"))
            ? "Colle ici ta clé OpenRouter."
            : "Clé OpenRouter déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        page.CerebrasHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("cerebras"))
            ? "Cerebras n'offre plus de palier gratuit (essai payant, carte bancaire). Inutile pour Jarvis."
            : "Clé Cerebras déjà chiffrée — Cerebras n'a plus d'offre gratuite, cette clé ne sert qu'à un compte payant.";
        page.MistralHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("mistral"))
            ? "Colle ici ta clé Mistral (offre gratuite)."
            : "Clé Mistral déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        page.GeminiHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("gemini"))
            ? "Gemini : le palier gratuit est interdit pour une application distribuée en France (conditions Google). Clé payante uniquement."
            : "Clé Gemini déjà chiffrée — le palier gratuit reste interdit en France, seul un compte payant est utilisable.";
        page.BraveHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("brave"))
            ? "Colle ici ta clé Brave Search : 2 000 recherches par mois, gratuites. Sans clé, la recherche web passe par Wikipédia."
            : "Clé Brave déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        page.UnoRouterHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("unorouter"))
            ? "Colle ici ta clé UnoRouter. Plus de 100 modèles gratuits finissent par « :free »."
            : "Clé UnoRouter déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        page.ElevenHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("elevenlabs"))
            ? "Colle ici ta clé ElevenLabs."
            : "Clé ElevenLabs déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
    }

    /// <summary>L'état des fournisseurs, sans jamais exposer une clé.</summary>
    public void RefreshHealth()
    {
        var parts = new List<string>();
        foreach (LlmStatus status in LlmHealth.Snapshot(context.Config.Llm.Order))
        {
            parts.Add(status.Ready
                ? status.Label
                : $"{status.Label} (pause {Math.Ceiling(status.Wait.TotalMinutes)} min)");
        }
        page.ProviderHealth.Text = "Fournisseurs : " + string.Join(" · ", parts) + ".";
    }

    /// <summary>
    /// Le modèle local : Ollama absent, lancé sans modèle, ou prêt. C'est le
    /// seul chemin qui demande zéro clé, alors il doit dire la vérité.
    /// </summary>
    private async Task RefreshLocalAsync()
    {
        bool running = await Ollama.ProbeAsync();
        // La sonde part avant l'affichage : la page peut avoir été fermée (tests).
        if (!page.IsLoaded)
        {
            return;
        }
        if (!running)
        {
            page.LocalStatus.Text = "Ollama ne répond pas : installe-le depuis ollama.com, puis rouvre cette page.";
            page.LocalPull.IsEnabled = false;
            return;
        }
        string model = context.Config.Llm.Models.TryGetValue("ollama", out string? name)
            ? name
            : "qwen2.5:0.5b";
        bool present = await Ollama.HasModelAsync(model);
        page.LocalPull.IsEnabled = !present;
        page.LocalPull.Content = present ? "Modèle installé" : "Installer le modèle local";
        page.LocalStatus.Text = present
            ? "Modèle local prêt : Jarvis répond sans aucune clé."
            : "Ollama tourne : télécharge le modèle une fois, puis plus aucune clé n'est nécessaire.";
    }

    private async Task PullLocalAsync()
    {
        string model = context.Config.Llm.Models.TryGetValue("ollama", out string? name)
            ? name
            : "qwen2.5:0.5b";
        page.LocalPull.IsEnabled = false;
        page.LocalStatus.Text = "Téléchargement du modèle local…";
        var progress = new Progress<string>(text => page.LocalStatus.Text = text);
        try
        {
            await Ollama.PullAsync(model, progress);
            page.LocalStatus.Text = "Modèle local prêt : Jarvis répond sans aucune clé.";
            page.LocalPull.Content = "Modèle installé";
            context.RaiseKeysChanged();
        }
        catch (Exception ex)
        {
            page.LocalStatus.Text = "Téléchargement impossible : " + ex.Message;
        }
        finally
        {
            page.LocalPull.IsEnabled = true;
        }
    }

    private void Save()
    {
        Record("groq", page.GroqField);
        Record("cerebras", page.CerebrasField);
        Record("mistral", page.MistralField);
        Record("gemini", page.GeminiField);
        Record("brave", page.BraveField);
        Record("openrouter", page.OpenRouterField);
        Record("unorouter", page.UnoRouterField);
        page.GroqField.Clear();
        page.CerebrasField.Clear();
        page.MistralField.Clear();
        page.GeminiField.Clear();
        page.BraveField.Clear();
        page.OpenRouterField.Clear();
        page.UnoRouterField.Clear();
        page.KeysStatus.Text = "Clés chiffrées enregistrées sur cet ordinateur.";
        UpdateHints();
        context.RaiseKeysChanged();
    }

    /// <summary>Une clé laissée vide ne remplace pas celle qui est déjà enregistrée.</summary>
    private void Record(string name, System.Windows.Controls.PasswordBox field)
    {
        if (!string.IsNullOrWhiteSpace(field.Password))
        {
            context.Secrets.Set(name, field.Password.Trim());
        }
    }

    /// <summary>Connexion OAuth officielle : aucune clé à copier, aucun mot de passe confié.</summary>
    private async Task SignInAsync()
    {
        page.OpenRouterLogin.IsEnabled = false;
        page.OpenRouterLogin.Content = "Connexion dans le navigateur…";
        try
        {
            string key = await OpenRouterAuth.SignInAsync();
            context.Secrets.Set("openrouter", key);
            page.KeysStatus.Text = "Compte OpenRouter connecté : clé reçue et chiffrée.";
            UpdateHints();
            RefreshHealth();
            context.RaiseKeysChanged();
        }
        catch (Exception ex)
        {
            page.KeysStatus.Text = "Connexion OpenRouter impossible : " + ex.Message;
        }
        finally
        {
            page.OpenRouterLogin.IsEnabled = true;
            page.OpenRouterLogin.Content = "Se connecter avec OpenRouter";
        }
    }
}
