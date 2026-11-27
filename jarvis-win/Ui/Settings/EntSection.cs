using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// La connexion à l'ENT : état, connexion, déconnexion, et recherche de
/// l'établissement quand le SSO par défaut n'est pas le bon.
/// </summary>
internal sealed class EntSection(SettingsPage page, SettingsContext context)
{
    private readonly EntSchoolFinder _schools = new();

    public void Bind()
    {
        page.EntConnect.Click += (_, _) => context.EntLogin();
        page.EntQuickConnect.Click += (_, _) => context.EntLogin();
        page.EntDisconnect.Click += (_, _) =>
        {
            context.Ent.Disconnect();
            Refresh();
        };
        page.EntSearchButton.Click += async (_, _) => await SearchAsync();
        page.EntSearch.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                _ = SearchAsync();
            }
        };
        Refresh();
    }

    public void Refresh()
    {
        string current = string.IsNullOrWhiteSpace(context.Config.Ent.SchoolName)
            ? "Mon Bureau Numérique (par défaut)"
            : context.Config.Ent.SchoolName;
        page.EntCurrent.Text = string.IsNullOrWhiteSpace(context.Config.Ent.EmsCode)
            ? $"ENT actuel : {current}"
            : $"ENT actuel : {current} · {context.Config.Ent.EmsCode}";

        if (!context.Ent.Connected)
        {
            page.EntQuickConnect.Content = "Se connecter à l'ENT · ÉduConnect";
            page.EntStatus.Text = "Pas encore connecté : l'emploi du temps et le cahier de textes en ont besoin.";
            page.EntConnect.Content = "Se connecter";
            page.EntDisconnect.Visibility = Visibility.Collapsed;
            return;
        }

        page.EntQuickConnect.Content = "ENT connecté · ouvrir l'ENT";
        EntProfile? profile = context.Ent.Profile;
        if (profile is null)
        {
            page.EntStatus.Text = "Connecté à l'ENT.";
        }
        else
        {
            string who = string.Join(" · ", new[] { profile.DisplayName, profile.ClassName }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
            string school = string.IsNullOrWhiteSpace(profile.SchoolName) ? "" : " — " + profile.SchoolName;
            page.EntStatus.Text = who.Length > 0 ? $"Connecté · {who}{school}" : "Connecté." + school;
        }
        page.EntConnect.Content = "Se reconnecter";
        page.EntDisconnect.Visibility = Visibility.Visible;

        // Le prénom et la classe viennent de l'ENT : on ne remplit que les champs vides.
        if (string.IsNullOrWhiteSpace(page.NameField.Text) && context.Config.Ent.FirstName.Length > 0)
        {
            page.NameField.Text = context.Config.Ent.FirstName;
        }
        if (string.IsNullOrWhiteSpace(page.ClassField.Text) && context.Config.Ent.ClassName.Length > 0)
        {
            page.ClassField.Text = context.Config.Ent.ClassName;
        }
    }

    private async Task SearchAsync()
    {
        string text = page.EntSearch.Text.Trim();
        page.EntResults.Children.Clear();
        if (text.Length < 3)
        {
            page.EntSearchStatus.Text = "Écris au moins trois lettres du nom de ton établissement.";
            return;
        }

        page.EntSearchButton.IsEnabled = false;
        page.EntSearchStatus.Text = "Recherche…";
        try
        {
            IReadOnlyList<EntSchool> schools = await _schools.SearchAsync(text);
            if (schools.Count == 0)
            {
                page.EntSearchStatus.Text = "Aucun établissement trouvé. Essaie le nom complet.";
                return;
            }

            page.EntSearchStatus.Text = schools.Count > 8
                ? "Choisis ton établissement ; ajoute la ville pour affiner la liste."
                : "Choisis ton établissement.";
            foreach (EntSchool school in schools)
            {
                page.EntResults.Children.Add(Choice(school));
            }
        }
        catch (Exception ex)
        {
            page.EntSearchStatus.Text = "Recherche impossible : " + ex.Message;
        }
        finally
        {
            page.EntSearchButton.IsEnabled = true;
        }
    }

    private Button Choice(EntSchool school)
    {
        var choice = new Button
        {
            Content = school.Label,
            Style = (Style)page.FindResource("QuietButton"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0),
        };
        choice.Click += (_, _) =>
        {
            context.Ent.Disconnect();
            context.Ent.Auth.UseSchool(school);
            Refresh();
            page.EntResults.Children.Clear();
            page.EntSearchStatus.Text = $"ENT réglé sur {school.Name}. Connexion…";
            context.EntLogin();
        };
        return choice;
    }
}
