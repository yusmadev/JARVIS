using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// Les notes et les absences que l'ENT publie, lues directement au lieu de
/// passer par la discussion : c'étaient les seules données scolaires sans écran.
/// </summary>
public partial class NotesPage : UserControl
{
    private readonly EntService _ent;
    private readonly Action _loginRequested;
    private Action? _stateAction;

    public NotesPage(EntService ent, Action loginRequested)
    {
        InitializeComponent();
        _ent = ent;
        _loginRequested = loginRequested;
    }

    internal bool PreviewMode { get; set; }

    public async Task RefreshAsync()
    {
        if (PreviewMode)
        {
            return;
        }
        StatePanel.Visibility = Visibility.Visible;
        StateButton.Visibility = Visibility.Collapsed;
        Lists.Visibility = Visibility.Collapsed;
        StateText.Text = "Chargement de tes notes…";
        StateText.Visibility = Visibility.Collapsed;
        Loading.Show();
        _stateAction = null;

        try
        {
            if (!_ent.Connected)
            {
                ShowState("Connecte Mon Bureau Numérique pour voir tes notes et tes absences.",
                    "Se connecter", _loginRequested);
                return;
            }

            IReadOnlyList<EntRecord> notes = await _ent.EvaluationsAsync();
            IReadOnlyList<EntRecord> absences = await _ent.AbsencesAsync();
            // Un rendu de contrôle a pu s'afficher pendant l'attente.
            if (PreviewMode)
            {
                return;
            }
            Render(notes, absences);
            Lists.Visibility = Visibility.Visible;
            Loading.Hide();
            StatePanel.Visibility = Visibility.Collapsed;
        }
        catch (EntAuthException ex)
        {
            if (!PreviewMode)
            {
                ShowState(ex.Message, "Se connecter", _loginRequested);
            }
        }
        catch (Exception ex)
        {
            if (!PreviewMode)
            {
                ShowState($"Impossible de lire les notes : {ex.Message}", "Réessayer",
                    () => _ = RefreshAsync());
            }
        }
    }

    /// <summary>Affiche un jeu de données sans appeler l'ENT (rendu de contrôle).</summary>
    internal void Preview(IReadOnlyList<EntRecord> notes, IReadOnlyList<EntRecord> absences)
    {
        PreviewMode = true;
        Render(notes, absences);
        Lists.Visibility = Visibility.Visible;
        StatePanel.Visibility = Visibility.Collapsed;
    }

    private void Render(IReadOnlyList<EntRecord> notes, IReadOnlyList<EntRecord> absences)
    {
        NotesList.ItemsSource = notes.Select(Line).ToList();
        AbsenceList.ItemsSource = absences.Select(Line).ToList();
        Motion.CardsIn(NotesList);
        Motion.CardsIn(AbsenceList);
        NotesHead.Text = $"Notes · {notes.Count}";
        AbsenceHead.Text = $"Absences et retards · {absences.Count}";
        NotesEmpty.Visibility = notes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AbsenceEmpty.Visibility = absences.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static NoteLine Line(EntRecord record) => new(
        record.Subject,
        record.Title,
        Day(record.When),
        record.Detail,
        record.Detail.Length > 0);

    /// <summary>La date telle que l'ENT la donne (ISO), ramenée au jour lisible.</summary>
    private static string Day(string when)
    {
        if (DateTime.TryParse(when, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime date))
        {
            return date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }
        return when.Length > 10 ? when[..10] : when;
    }

    private void ShowState(string message, string? action, Action? callback)
    {
        Loading.Hide();
        StateText.Visibility = Visibility.Visible;
        StateText.Text = message;
        StatePanel.Visibility = Visibility.Visible;
        Lists.Visibility = Visibility.Collapsed;
        StateButton.Content = action ?? "";
        StateButton.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        _stateAction = callback;
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => _ = RefreshAsync();

    private void OnStateAction(object sender, RoutedEventArgs e) => _stateAction?.Invoke();
}

/// <summary>Une ligne affichable : la date est mise en forme, le détail peut manquer.</summary>
public sealed record NoteLine(string Subject, string Title, string When, string Detail, bool HasDetail);
