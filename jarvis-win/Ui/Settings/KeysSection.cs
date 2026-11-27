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
        ("OpenRouter", "openrouter"),
        ("UnoRouter", "unorouter"),
    ];

    public void Bind()
    {
        page.GroqField.Password = context.Secrets.Get("groq");
        page.OpenRouterField.Password = context.Secrets.Get("openrouter");
        page.UnoRouterField.Password = context.Secrets.Get("unorouter");
        page.SaveKeys.Click += (_, _) => Save();
        page.OpenRouterLogin.Click += async (_, _) => await SignInAsync();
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
            ? "Colle ici ta clé Groq."
            : "Clé Groq déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
        page.OpenRouterHint.Text = string.IsNullOrWhiteSpace(context.Secrets.Get("openrouter"))
            ? "Colle ici ta clé OpenRouter."
            : "Clé OpenRouter déjà chiffrée — colle une nouvelle clé uniquement pour la remplacer.";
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

    private void Save()
    {
        Record("groq", page.GroqField);
        Record("openrouter", page.OpenRouterField);
        Record("unorouter", page.UnoRouterField);
        page.GroqField.Clear();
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
