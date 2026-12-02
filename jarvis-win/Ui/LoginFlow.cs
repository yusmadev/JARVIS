using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// Une connexion qui se fait dans la page web du service : Mon Bureau
/// Numérique ou Moodle. La fenêtre est la même pour les deux ; seul ce qui
/// change (l'adresse de départ, la forme du retour) tient dans cette interface.
/// </summary>
public interface ILoginFlow
{
    /// <summary>Le nom du service, pour le titre de la fenêtre.</summary>
    string Title { get; }

    /// <summary>Ce qui s'affiche à côté du titre : l'établissement ou l'adresse du site.</summary>
    string Account { get; }

    /// <summary>La consigne affichée pendant la saisie.</summary>
    string Prompt { get; }

    /// <summary>Le début de l'adresse de retour, pour le repli « coller l'URL ».</summary>
    string CallbackScheme { get; }

    /// <summary>Ce qui s'affiche une fois le service revenu.</summary>
    string DoneText { get; }

    /// <summary>L'adresse à ouvrir dans le navigateur intégré.</summary>
    Task<string> StartUrlAsync();

    /// <summary>Cette adresse est-elle le retour du service ?</summary>
    bool IsCallback(string url);

    /// <summary>Termine la connexion ; lève une exception si le service refuse.</summary>
    Task CompleteAsync(string callbackUrl);
}

/// <summary>La connexion à Mon Bureau Numérique ; garde le profil reçu.</summary>
internal sealed class EntLoginFlow(EntAuth auth) : ILoginFlow
{
    public string Title => "Mon Bureau Numérique";

    public string Account => auth.TargetName;

    public string Prompt => "Identifie-toi avec tes identifiants ÉduConnect.";

    public string CallbackScheme => "skoapp-prod://";

    public string DoneText => "Connexion réussie, récupération de ton emploi du temps…";

    /// <summary>Le profil, une fois la connexion terminée.</summary>
    public EntProfile? Profile { get; private set; }

    public Task<string> StartUrlAsync() => auth.BuildAuthorizeUrlAsync();

    public bool IsCallback(string url) => EntAuth.IsCallback(url);

    public async Task CompleteAsync(string callbackUrl) =>
        Profile = await auth.CompleteLoginAsync(callbackUrl);
}

/// <summary>La connexion au Moodle du lycée ; garde le nom du site.</summary>
internal sealed class MoodleLoginFlow(MoodleClient moodle) : ILoginFlow
{
    public string Title => "Moodle";

    public string Account => moodle.BaseUrl();

    public string Prompt => "Identifie-toi comme d'habitude sur la page de ton lycée : Jarvis reprend la main ensuite.";

    public string CallbackScheme => MoodleClient.SsoScheme + "://";

    public string DoneText => "Connexion réussie, lecture du site Moodle…";

    /// <summary>Le nom du site, une fois le jeton accepté.</summary>
    public string SiteName { get; private set; } = "Moodle";

    public Task<string> StartUrlAsync() => Task.FromResult(moodle.SsoLaunchUrl());

    public bool IsCallback(string url) => MoodleClient.IsSsoCallback(url);

    public async Task CompleteAsync(string callbackUrl) =>
        SiteName = await moodle.CompleteSsoAsync(callbackUrl);
}
