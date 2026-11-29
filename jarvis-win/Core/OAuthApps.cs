namespace Jarvis.Core;

/// <summary>
/// Les applications OAuth que Jarvis sait ouvrir. Un service sans
/// <c>ClientId</c> mais avec <c>RegisterUrl</c> s'enregistre tout seul : c'est le
/// cas de Todoist, donc rien à créer pour l'utilisateur.
/// </summary>
public static class OAuthApps
{
    /// <summary>
    /// Identifiant de l'application Notion. Notion n'accepte pas d'application
    /// créée à la volée : il faut créer une intégration publique sur notion.so,
    /// puis coller ici son identifiant et son secret avant de distribuer Jarvis.
    /// </summary>
    public const string NotionClientId = "";

    public const string NotionClientSecret = "";

    /// <summary>
    /// Todoist : lecture et ajout de tâches. Todoist refuse d'enregistrer un
    /// client avec plusieurs permissions (HTTP 400 invalid_scope) : on demande
    /// « data:read_write », la seule portée qui couvre lecture et ajout sans
    /// donner le droit de supprimer.
    /// </summary>
    public static readonly OAuthApp Todoist = new(
        "todoist",
        "Todoist",
        "https://app.todoist.com/oauth/authorize",
        "https://todoist.com/oauth/access_token",
        ["data:read_write"],
        ClientId: null,
        RegisterUrl: "https://todoist.com/oauth/register",
        ScopeSeparator: ",");

    /// <summary>Notion : lecture seule des pages partagées avec l'intégration.</summary>
    public static readonly OAuthApp Notion = new(
        "notion",
        "Notion",
        "https://api.notion.com/v1/oauth/authorize",
        "https://api.notion.com/v1/oauth/token",
        [],
        ClientId: NotionClientId,
        ClientSecret: NotionClientSecret,
        ScopeSeparator: ",",
        JsonTokenRequest: true,
        ExtraParameters: [("owner", "user")]);
}
