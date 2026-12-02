using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jarvis.Core;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// Le cahier de textes, groupé par urgence : en retard, aujourd'hui, demain,
/// cette semaine, plus tard. Cocher un devoir le marque fait dans Mon Bureau
/// Numérique (PATCH Skolengo) ; si l'ENT refuse, la coche reste locale et le
/// message dit pourquoi.
/// </summary>
public partial class HomeworkPage : UserControl
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private readonly AppConfig _config;
    private readonly EntService _ent;
    private readonly Action _loginRequested;
    private Action? _stateAction;
    private IReadOnlyList<EntHomework> _items = [];
    private Filter _filter = Filter.ToDo;

    public HomeworkPage(AppConfig config, EntService ent, Action loginRequested)
    {
        InitializeComponent();
        _config = config;
        _ent = ent;
        _loginRequested = loginRequested;
    }

    /// <summary>Ce que la liste montre : tout ce qui reste, les retards, ou le travail fait.</summary>
    private enum Filter
    {
        ToDo,
        Late,
        Done,
    }

    /// <summary>
    /// Les compteurs filtrent : « 5 à faire » montre tout ce qui reste,
    /// « dont 1 en retard » ne garde que les retards, « 0 faits » le travail fait.
    /// </summary>
    private void OnFilterClick(object sender, RoutedEventArgs e)
    {
        _filter = ReferenceEquals(sender, LateFilter) ? Filter.Late
            : ReferenceEquals(sender, DoneFilter) ? Filter.Done
            : Filter.ToDo;
        Render();
    }

    internal bool PreviewMode { get; set; }

    /// <summary>Affiche un jeu de données sans appeler l'ENT (rendu de contrôle).</summary>
    internal void Preview(IReadOnlyList<EntHomework> items)
    {
        PreviewMode = true;
        _items = items;
        Render();
        ListScroll.Visibility = Visibility.Visible;
        StatePanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>Rendu de contrôle : la page au moment où elle attend l'ENT.</summary>
    internal void PreviewLoading()
    {
        PreviewMode = true;
        ListScroll.Visibility = Visibility.Collapsed;
        StatePanel.Visibility = Visibility.Visible;
        StateButton.Visibility = Visibility.Collapsed;
        StateText.Visibility = Visibility.Collapsed;
        Loading.Show();
    }

    public async Task RefreshAsync(bool force = false)
    {
        if (PreviewMode)
        {
            return;
        }
        StatePanel.Visibility = Visibility.Visible;
        StateButton.Visibility = Visibility.Collapsed;
        ListScroll.Visibility = Visibility.Collapsed;
        StateText.Text = "Chargement du cahier de textes…";
        // Le squelette occupe la place : le texte « Chargement… » disparaît.
        StateText.Visibility = Visibility.Collapsed;
        Loading.Show();
        _stateAction = null;

        try
        {
            if (!_ent.Connected)
            {
                ShowState("Connecte Mon Bureau Numérique pour voir le travail à faire.",
                    "Se connecter", _loginRequested);
                return;
            }

            _items = await _ent.HomeworkAsync(force: force);

            // MBN renvoie de nouveau un devoir qu'on croyait fait : c'est qu'il
            // a été décoché ailleurs, on retire la copie locale. Les devoirs
            // absents restent dans « Fait » grâce à l'archive.
            int stale = _config.HomeworkArchive.RemoveAll(entry =>
                _items.Any(item => item.Id == entry.Id));
            int old = _config.HomeworkArchive.RemoveAll(entry =>
                entry.MarkedAt < DateTimeOffset.UtcNow.AddDays(-90));
            if (stale + old > 0)
            {
                _config.Save();
            }

            if (PreviewMode)
            {
                return;
            }
            if (_items.Count == 0)
            {
                ShowState("Rien à faire pour l'instant. Profite.", "Actualiser",
                    () => _ = RefreshAsync(true));
                return;
            }

            Render();
            ListScroll.Visibility = Visibility.Visible;
            Loading.Hide();
            StatePanel.Visibility = Visibility.Collapsed;
        }
        catch (EntAuthException ex)
        {
            ShowState(ex.Message, "Se connecter", _loginRequested);
        }
        catch (Exception ex)
        {
            ShowState($"Impossible de charger le cahier de textes : {ex.Message}",
                "Réessayer", () => _ = RefreshAsync(true));
        }
    }

    private void ShowState(string message, string? action, Action? callback)
    {
        Loading.Hide();
        StateText.Visibility = Visibility.Visible;
        StateText.Text = message;
        StatePanel.Visibility = Visibility.Visible;
        ListScroll.Visibility = Visibility.Collapsed;
        StateButton.Content = action ?? "";
        StateButton.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        _stateAction = callback;
    }

    /// <summary>Reconstruit les sections à partir des devoirs et de l'état « fait ».</summary>
    private void Render()
    {
        HashSet<string> done = new(_config.HomeworkDone, StringComparer.Ordinal);
        var pending = new List<SectionRow>();
        int remaining = 0;
        int late = 0;

        foreach (Demand demand in new[]
                 {
                     Demand.Late, Demand.Today, Demand.Tomorrow,
                     Demand.ThisWeek, Demand.Later, Demand.NoDate,
                 })
        {
            List<EntHomework> matches = _items
                .Where(item => !done.Contains(item.Id) && Classify(item) == demand)
                .OrderBy(item => item.Due?.LocalDateTime ?? DateTime.MaxValue)
                .ThenBy(item => item.Subject, StringComparer.Create(French, true))
                .ToList();
            if (matches.Count == 0)
            {
                continue;
            }
            remaining += matches.Count;
            if (demand == Demand.Late)
            {
                late += matches.Count;
            }
            pending.Add(new SectionRow(TitleOf(demand), matches.Count,
                matches.Select(item => ToRow(item, done: false)).ToList(), demand));
        }

        // Les devoirs faits viennent de deux sources : ceux encore présents
        // dans la réponse de l'ENT, et la copie locale de ceux que MBN a déjà
        // retirés de sa liste.
        var finishedRows = new List<HomeworkRow>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (EntHomework item in _items.Where(item => done.Contains(item.Id)))
        {
            if (seen.Add(item.Id))
            {
                finishedRows.Add(ToRow(item, done: true));
            }
        }
        foreach (HomeworkArchiveItem entry in _config.HomeworkArchive)
        {
            if (!_items.Any(item => item.Id == entry.Id) && seen.Add(entry.Id))
            {
                finishedRows.Add(FromArchive(entry));
            }
        }
        finishedRows.Sort((left, right) => Nullable.Compare(left.DueAt, right.DueAt));
        int finished = finishedRows.Count;

        var sections = _filter switch
        {
            Filter.Late => pending.Where(section => section.Kind == Demand.Late).ToList(),
            Filter.Done => finished > 0
                ? [new SectionRow("Fait", finished, finishedRows, null)]
                : [],
            _ => pending,
        };

        HomeworkList.ItemsSource = sections;
        Motion.CardsIn(HomeworkList);
        ToDoCount.Text = remaining.ToString(French);
        LateCount.Text = late.ToString(French);
        DoneCount.Text = finished.ToString(French);
        DoneWord.Text = finished > 1 ? "faits" : "fait";
        ToDoFilter.IsChecked = _filter == Filter.ToDo;
        LateFilter.IsChecked = _filter == Filter.Late;
        DoneFilter.IsChecked = _filter == Filter.Done;
        Tint(ToDoCount, _filter == Filter.ToDo ? "OnAccent" : "Accent");
        Tint(LateCount, _filter == Filter.Late ? "OnAccent" : late > 0 ? "Alert" : "Muted");
        Tint(DoneCount, _filter == Filter.Done ? "OnAccent" : "Success");
        Subtitle.Text = remaining switch
        {
            0 when finished > 0 => "Tout est fait.",
            0 => "Rien à faire pour l'instant.",
            1 => "Un devoir à rendre.",
            _ => $"{remaining} devoirs à rendre.",
        };
    }

    private enum Demand
    {
        Late,
        Today,
        Tomorrow,
        ThisWeek,
        Later,
        NoDate,
    }

    private static Demand Classify(EntHomework item)
    {
        if (item.Due is not { } when)
        {
            return Demand.NoDate;
        }
        DateTime date = when.LocalDateTime.Date;
        if (date < DateTime.Today)
        {
            return Demand.Late;
        }
        if (date == DateTime.Today)
        {
            return Demand.Today;
        }
        if (date == DateTime.Today.AddDays(1))
        {
            return Demand.Tomorrow;
        }
        return date <= DateTime.Today.AddDays(7) ? Demand.ThisWeek : Demand.Later;
    }

    private static string TitleOf(Demand demand) => demand switch
    {
        Demand.Late => "En retard",
        Demand.Today => "Aujourd'hui",
        Demand.Tomorrow => "Demain",
        Demand.ThisWeek => "Cette semaine",
        Demand.Later => "Plus tard",
        _ => "Sans date",
    };

    private static HomeworkRow ToRow(EntHomework item, bool done)
    {
        string due = "";
        bool late = false;
        bool hasDue = false;
        if (item.Due is { } when)
        {
            DateTime date = when.LocalDateTime.Date;
            late = date < DateTime.Today && !done;
            // La section dit déjà « Aujourd'hui » ou « Demain » : la date ne
            // s'affiche que pour un retard ou une échéance plus lointaine.
            hasDue = late || date > DateTime.Today.AddDays(1);
            due = date.ToString("ddd d MMM", French);
        }
        return new HomeworkRow(
            item.Id,
            string.IsNullOrWhiteSpace(item.Subject) ? "Devoir" : item.Subject,
            string.IsNullOrWhiteSpace(item.Title) ? "Devoir" : item.Title,
            due,
            hasDue,
            item.Text,
            item.Text.Length > 0,
            late,
            done,
            done ? 0.6 : 1.0,
            item.Due);
    }

    /// <summary>Un devoir coché que MBN ne renvoie plus : sa copie locale.</summary>
    private static HomeworkRow FromArchive(HomeworkArchiveItem entry)
    {
        string due = "";
        bool hasDue = false;
        if (entry.Due is { } when)
        {
            DateTime date = when.LocalDateTime.Date;
            hasDue = date > DateTime.Today.AddDays(1);
            due = date.ToString("ddd d MMM", French);
        }
        return new HomeworkRow(
            entry.Id,
            string.IsNullOrWhiteSpace(entry.Subject) ? "Devoir" : entry.Subject,
            string.IsNullOrWhiteSpace(entry.Title) ? "Devoir" : entry.Title,
            due,
            hasDue,
            entry.Text,
            entry.Text.Length > 0,
            false,
            true,
            0.6,
            entry.Due);
    }

    private async Task ToggleAsync(string id)
    {
        if (string.IsNullOrEmpty(id) || PreviewMode)
        {
            return;
        }

        EntHomework? item = _items.FirstOrDefault(entry => entry.Id == id);
        HomeworkArchiveItem? archived = _config.HomeworkArchive
            .FirstOrDefault(entry => entry.Id == id);
        bool alreadyDone = _config.HomeworkDone.Contains(id) || archived is not null;
        bool nowDone = !alreadyDone;
        string label = item is not null
            ? $"« {item.Title} » ({item.Subject})"
            : archived is not null
                ? $"« {archived.Title} » ({archived.Subject})"
                : "Devoir";

        // La coche s'affiche tout de suite : l'attente de l'ENT ne doit pas
        // donner l'impression que le clic n'a rien fait.
        _config.HomeworkDone.RemoveAll(existing => string.Equals(existing, id, StringComparison.Ordinal));
        if (nowDone)
        {
            _config.HomeworkDone.Add(id);
            if (item is not null)
            {
                Remember(item);
            }
        }
        else
        {
            _config.HomeworkArchive.RemoveAll(entry => entry.Id == id);
        }
        _config.Save();
        Render();

        if (!_ent.Connected)
        {
            ShowSync("Coché sur cet ordinateur seulement : connecte Mon Bureau Numérique " +
                     "pour que la mise à jour y soit envoyée.", error: false);
            return;
        }

        ShowSync("Mise à jour dans Mon Bureau Numérique…", error: false);
        try
        {
            await _ent.SetHomeworkDoneAsync(id, nowDone);
            ShowSync(nowDone
                ? $"{(char)0x2713} {label} est marqué fait dans Mon Bureau Numérique."
                : $"{label} est remis à faire dans Mon Bureau Numérique.", error: false);
        }
        catch (Exception ex)
        {
            ShowSync($"Coché seulement ici — Mon Bureau Numérique n'a pas accepté : {ex.Message}",
                error: true);
        }

        // L'ENT oublie les devoirs passés : on élague les marques inutiles,
        // en gardant celles qui ont une copie dans « Fait ».
        var known = _items.Select(entry => entry.Id)
            .Concat(_config.HomeworkArchive.Select(entry => entry.Id))
            .ToHashSet(StringComparer.Ordinal);
        int removed = _config.HomeworkDone.RemoveAll(mark => !known.Contains(mark));
        if (removed > 0)
        {
            _config.Save();
        }
    }

    /// <summary>Garde une copie du devoir coché : MBN le retirera de sa liste.</summary>
    private void Remember(EntHomework item)
    {
        _config.HomeworkArchive.RemoveAll(entry => entry.Id == item.Id);
        _config.HomeworkArchive.Add(new HomeworkArchiveItem
        {
            Id = item.Id,
            Subject = item.Subject,
            Title = item.Title,
            Due = item.Due,
            Text = item.Text,
            MarkedAt = DateTimeOffset.UtcNow,
        });
    }

    private void ShowSync(string text, bool error)
    {
        SyncStatus.Text = text;
        SyncStatus.Foreground = (Brush)FindResource(error ? "Marge" : "Muted");
        SyncStatus.Visibility = Visibility.Visible;
    }

    private async void OnToggle(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string id } box)
        {
            // La coche grandit d'un coup : on voit que le clic a été pris.
            if (box.Template?.FindName("Tick", box) is FrameworkElement tick)
            {
                Motion.Pop(tick, 1.35);
            }
            await ToggleAsync(id);
        }
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => _ = RefreshAsync(true);

    private void OnStateAction(object sender, RoutedEventArgs e) => _stateAction?.Invoke();

    private static void Tint(System.Windows.Controls.TextBlock text, string key) =>
        text.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, key);

    private sealed record SectionRow(string Title, int Count, List<HomeworkRow> Items, Demand? Kind);

    private sealed record HomeworkRow(string Id, string Subject, string Title, string Due, bool HasDue,
        string Text, bool HasText, bool Late, bool Done, double Opacity, DateTimeOffset? DueAt)
    {
        /// <summary>
        /// L'étiquette reste courte : « SVT » plutôt qu'un nom de matière coupé
        /// au milieu d'un mot. Le nom complet est en infobulle.
        /// </summary>
        public string Badge => Subject switch
        {
            null or "" => "Devoir",
            _ when Subject.StartsWith("Sciences de la vie", StringComparison.OrdinalIgnoreCase) => "SVT",
            _ when Subject.StartsWith("Sciences économiques", StringComparison.OrdinalIgnoreCase) => "SES",
            _ when Subject.StartsWith("Histoire-Géographie", StringComparison.OrdinalIgnoreCase) => "HG",
            _ when Subject.StartsWith("Éducation physique", StringComparison.OrdinalIgnoreCase) => "EPS",
            _ => Subject,
        };
    }
}
