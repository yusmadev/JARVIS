using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>L'emploi du temps de la semaine, en tableau : jours en colonnes, créneaux en lignes.</summary>
public partial class SchedulePage : UserControl
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private readonly EntService _ent;
    private readonly Action _loginRequested;
    private DateTime _week = DateTime.Today;
    private Action? _stateAction;

    public SchedulePage(EntService ent, Action loginRequested)
    {
        InitializeComponent();
        _ent = ent;
        _loginRequested = loginRequested;
        UpdateWeekLabel();

        // L'en-tête doit suivre la largeur réelle du corps : la barre de
        // défilement et le DPI changent tous deux cette largeur.
        Loaded += (_, _) => AlignHeader();
        TableScroll.SizeChanged += (_, _) => AlignHeader();
        TableGrid.SizeChanged += (_, _) => AlignHeader();
        TableScroll.ScrollChanged += (_, args) =>
        {
            if (args.ViewportWidthChange != 0)
            {
                AlignHeader();
            }
        };
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(AlignHeader));
    }

    /// <summary>
    /// Aligne l'en-tête des jours sur le corps du tableau. On mesure la
    /// largeur du viewport (barre de défilement exclue) au lieu de supposer
    /// une largeur de barre : elle change avec le thème et le DPI.
    /// </summary>
    private void AlignHeader()
    {
        double width = TableScroll.ViewportWidth;
        if (double.IsNaN(width) || width <= 0)
        {
            width = TableScroll.ActualWidth;
        }
        if (width > 0)
        {
            HeaderGrid.Width = width;
        }
    }

    public void ForceReload() => _ = RefreshAsync(true);

    internal bool PreviewMode { get; set; }

    /// <summary>Affiche un jeu de données sans appeler l'ENT (rendu de contrôle).</summary>
    internal void Preview(IReadOnlyList<EntDay> days)
    {
        PreviewMode = true;
        // La semaine vient des données affichées : le libellé et les colonnes
        // étaient calculés depuis la date du jour, d'où un tableau vide sous un
        // en-tête annonçant une autre semaine.
        if (days.Count > 0)
        {
            _week = days.Min(day => day.Date).ToDateTime(TimeOnly.MinValue);
        }
        UpdateWeekLabel();
        Render(days);
        TableShell.Visibility = Visibility.Visible;
        StatePanel.Visibility = Visibility.Collapsed;
    }

    public async Task RefreshAsync(bool force = false)
    {
        if (PreviewMode)
        {
            return;
        }
        UpdateWeekLabel();
        StatePanel.Visibility = Visibility.Visible;
        StateButton.Visibility = Visibility.Collapsed;
        TableShell.Visibility = Visibility.Collapsed;
        StateText.Text = "Chargement de ton emploi du temps…";
        _stateAction = null;

        try
        {
            if (!_ent.Connected)
            {
                ShowState("Connecte Mon Bureau Numérique pour voir ton emploi du temps.",
                    "Se connecter", _loginRequested);
                return;
            }

            IReadOnlyList<EntDay> days = await _ent.WeekAsync(_week, force);
            if (PreviewMode)
            {
                return;
            }
            if (days.All(day => day.Lessons.Count == 0))
            {
                ShowState("Aucun cours cette semaine.", "Actualiser", () => _ = RefreshAsync(true));
                return;
            }

            Render(days);
            TableShell.Visibility = Visibility.Visible;
            StatePanel.Visibility = Visibility.Collapsed;
        }
        catch (EntAuthException ex)
        {
            ShowState(ex.Message, "Se connecter", _loginRequested);
        }
        catch (Exception ex)
        {
            ShowState($"Impossible de charger l'emploi du temps : {ex.Message}",
                "Réessayer", () => _ = RefreshAsync(true));
        }
    }

    private void ShowState(string message, string? action, Action? callback)
    {
        StateText.Text = message;
        StatePanel.Visibility = Visibility.Visible;
        TableShell.Visibility = Visibility.Collapsed;
        StateButton.Content = action ?? "";
        StateButton.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        _stateAction = callback;
    }

    private const double HourHeight = 48;

    /// <summary>
    /// Reconstruit le tableau : lundi → vendredi (+ week-end s'il a des cours),
    /// jours en colonnes et heures en lignes. L'axe horaire est commun à la
    /// semaine : chaque jour repart du haut, un cours de 8 h tombe sur la ligne
    /// de 8 h, et un cours de deux heures occupe deux lignes.
    /// </summary>
    private void Render(IReadOnlyList<EntDay> days)
    {
        TableGrid.Children.Clear();
        TableGrid.ColumnDefinitions.Clear();
        TableGrid.RowDefinitions.Clear();
        HeaderGrid.Children.Clear();
        HeaderGrid.ColumnDefinitions.Clear();
        HeaderGrid.RowDefinitions.Clear();
        HeaderGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        DateTime monday = StartOfWeek(_week);
        var columns = new List<DateOnly>();
        for (int offset = 0; offset < 5; offset++)
        {
            columns.Add(DateOnly.FromDateTime(monday.AddDays(offset)));
        }
        foreach (EntDay day in days)
        {
            if (day.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday &&
                day.Lessons.Count > 0 && !columns.Contains(day.Date))
            {
                columns.Add(day.Date);
            }
        }
        columns.Sort();

        List<EntLesson> lessons = days.SelectMany(day => day.Lessons).ToList();
        var timed = lessons
            .Where(lesson => lesson.Start is not null && lesson.End is not null)
            .Select(lesson => (Lesson: lesson,
                Start: lesson.Start!.Value.LocalDateTime,
                End: lesson.End!.Value.LocalDateTime))
            .Where(item => item.End > item.Start)
            .ToList();
        List<EntLesson> allDay = lessons
            .Where(lesson => lesson.Start is null || lesson.End is null)
            .ToList();

        // Bornes de l'axe : 8 h → 18 h, élargies si un cours sort de la journée type.
        int firstHour = timed.Count == 0 ? 8 : Math.Min(8, timed.Min(item => item.Start.Hour));
        int lastHour = timed.Count == 0
            ? 18
            : Math.Max(18, (int)Math.Ceiling(timed.Max(item => item.End.TimeOfDay.TotalHours)));
        if (lastHour <= firstHour)
        {
            lastHour = firstHour + 1;
        }
        int hourCount = lastHour - firstHour;

        TableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        foreach (DateOnly _ in columns)
        {
            TableGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = 92,
            });
            HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = 92,
            });
        }

        AddHeader(HeaderGrid, columns);
        int row = 0;

        if (allDay.Count > 0)
        {
            AddRow(GridLength.Auto);
            AddTimeCell("Journée", "", row);
            AddCells(columns, allDay, null, row);
            row++;
        }

        int firstHourRow = row;
        for (int hour = 0; hour < hourCount; hour++)
        {
            AddRow(GridLength.Auto);
            AddTimeCell($"{firstHour + hour:00}:00", "", row);
            row++;
        }

        AddHourCells(columns, timed, firstHour, hourCount, firstHourRow);
    }

    /// <summary>
    /// Remplit la grille horaire : chaque cours est posé sur la ligne de son
    /// heure de début et s'étale sur autant de lignes que sa durée.
    /// </summary>
    private void AddHourCells(List<DateOnly> columns,
        List<(EntLesson Lesson, DateTime Start, DateTime End)> timed,
        int firstHour, int hourCount, int firstRow)
    {
        int HourRow(DateTime time) => Math.Clamp(time.Hour - firstHour, 0, hourCount - 1);
        int Span(DateTime start, DateTime end) => Math.Max(1,
            Math.Min((int)Math.Ceiling((end - start).TotalHours - 0.01), hourCount - HourRow(start)));

        for (int index = 0; index < columns.Count; index++)
        {
            DateOnly date = columns[index];
            bool today = date == DateOnly.FromDateTime(DateTime.Today);
            List<(EntLesson Lesson, DateTime Start, DateTime End)> dayLessons = timed
                .Where(item => DateOnly.FromDateTime(item.Start) == date)
                .OrderBy(item => item.Start)
                .ToList();
            var starts = dayLessons
                .GroupBy(item => HourRow(item.Start))
                .ToDictionary(group => group.Key, group => group.ToList());

            int coveredUntil = 0;
            for (int hour = 0; hour < hourCount; hour++)
            {
                starts.TryGetValue(hour, out var cellLessons);
                if (cellLessons is null && hour < coveredUntil)
                {
                    // Déjà couverte par un cours plus long : pas de case vide par-dessus.
                    continue;
                }

                int span = 1;
                if (cellLessons is not null)
                {
                    span = cellLessons.Max(item => Span(item.Start, item.End));
                    coveredUntil = Math.Max(coveredUntil, hour + span);
                }

                var cell = new Border
                {
                    Padding = new Thickness(2, 2, 2, 0),
                    BorderBrush = Resource("Line"),
                    BorderThickness = new Thickness(0, 0, index == columns.Count - 1 ? 0 : 1, 1),
                    Background = today ? Resource("SurfaceAlt") : Brushes.Transparent,
                    MinHeight = HourHeight * span,
                    VerticalAlignment = VerticalAlignment.Stretch,
                };

                if (cellLessons is not null)
                {
                    var stack = new StackPanel();
                    for (int position = 0; position < cellLessons.Count; position++)
                    {
                        if (position > 0)
                        {
                            stack.Children.Add(new Border
                            {
                                Height = 1,
                                Background = Resource("Line"),
                                Margin = new Thickness(0, 7, 0, 7),
                            });
                        }
                        stack.Children.Add(LessonBlock(cellLessons[position].Lesson));
                    }
                    // Chaque cours est un bloc teinté, bordé à gauche de sa couleur.
                    cell.Padding = new Thickness(2, 2, 2, 0);
                    cell.Child = new Border
                    {
                        Padding = new Thickness(0, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Stretch,
                        Child = stack,
                    };
                }

                Grid.SetColumn(cell, index + 1);
                Grid.SetRow(cell, firstRow + hour);
                Grid.SetRowSpan(cell, span);
                TableGrid.Children.Add(cell);
            }
        }
    }

    private void AddRow(GridLength height) => TableGrid.RowDefinitions.Add(new RowDefinition { Height = height });

    private static DateTime StartOfWeek(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private void AddHeader(Grid target, List<DateOnly> columns)
    {
        target.Children.Add(HeaderCell(target, ""));

        for (int index = 0; index < columns.Count; index++)
        {
            DateOnly date = columns[index];
            bool today = date == DateOnly.FromDateTime(DateTime.Today);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string name = date.ToDateTime(TimeOnly.MinValue).ToString("ddd", French).TrimEnd('.');
            stack.Children.Add(new TextBlock
            {
                Text = char.ToUpper(name[0], French) + name[1..],
                FontSize = 13,
                Foreground = Resource(today ? "Marge" : "Muted"),
                FontWeight = today ? FontWeights.SemiBold : FontWeights.Normal,
            });
            stack.Children.Add(new TextBlock
            {
                Text = date.Day.ToString(),
                FontFamily = (FontFamily)FindResource("UiDisplay"),
                FontSize = 19,
                FontWeight = today ? FontWeights.Bold : FontWeights.Normal,
                Margin = new Thickness(0, 1, 0, 0),
                Foreground = Resource(today ? "Marge" : "Ink"),
            });
            if (today)
            {
                stack.Children.Add(new Border
                {
                    Height = 3,
                    Background = Resource("Marge"),
                    CornerRadius = new CornerRadius(1.5),
                    Margin = new Thickness(0, 4, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Width = 28,
                });
            }

            var cell = new Border
            {
                Padding = new Thickness(10, 8, 10, 8),
                Background = today ? Resource("SurfaceAlt") : Brushes.Transparent,
                BorderBrush = Resource("Line"),
                BorderThickness = new Thickness(0, 0, index == columns.Count - 1 ? 0 : 1, 1),
                Child = stack,
            };
            Grid.SetColumn(cell, index + 1);
            Grid.SetRow(cell, 0);
            target.Children.Add(cell);
        }
    }

    private Border HeaderCell(Grid target, string text)
    {
        var cell = new Border
        {
            Padding = new Thickness(10, 9, 10, 9),
            BorderBrush = Resource("Line"),
            BorderThickness = new Thickness(0, 0, 1, 1),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = Resource("Faint"),
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        Grid.SetColumn(cell, 0);
        Grid.SetRow(cell, 0);
        return cell;
    }

    private void AddTimeCell(string start, string end, int row)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
        stack.Children.Add(new TextBlock
        {
            Text = start,
            FontSize = 12,
            Foreground = Resource("Muted"),
        });
        if (end.Length > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = end,
                FontSize = 11,
                Foreground = Resource("Faint"),
                Margin = new Thickness(0, 1, 0, 0),
            });
        }

        var cell = new Border
        {
            Padding = new Thickness(4, 7, 6, 7),
            BorderBrush = Resource("Line"),
            BorderThickness = new Thickness(0, 0, 1, 1),
            Child = stack,
        };
        Grid.SetColumn(cell, 0);
        Grid.SetRow(cell, row);
        TableGrid.Children.Add(cell);
    }

    /// <summary>Remplit une ligne : une case par jour, avec les cours qui tombent dans ce créneau.</summary>
    private void AddCells(List<DateOnly> columns, List<EntLesson> lessons,
        (DateTimeOffset Start, DateTimeOffset End)? slot, int row)
    {
        for (int index = 0; index < columns.Count; index++)
        {
            DateOnly date = columns[index];
            List<EntLesson> cellLessons = lessons
                .Where(lesson => DateOnly.FromDateTime(lesson.Start?.LocalDateTime ?? DateTime.MinValue) == date)
                .Where(lesson => slot is null
                    ? lesson.Start is null || lesson.End is null
                    : lesson.Start == slot.Value.Start && lesson.End == slot.Value.End)
                .ToList();

            bool today = date == DateOnly.FromDateTime(DateTime.Today);
            var cell = new Border
            {
                Padding = new Thickness(9, 8, 9, 9),
                BorderBrush = Resource("Line"),
                BorderThickness = new Thickness(0, 0, index == columns.Count - 1 ? 0 : 1, 1),
                Background = today ? Resource("SurfaceAlt") : Brushes.Transparent,
                MinHeight = 52,
            };

            if (cellLessons.Count > 0)
            {
                var stack = new StackPanel();
                for (int position = 0; position < cellLessons.Count; position++)
                {
                    if (position > 0)
                    {
                        stack.Children.Add(new Border
                        {
                            Height = 1,
                            Background = Resource("Line"),
                            Margin = new Thickness(0, 7, 0, 7),
                        });
                    }
                    stack.Children.Add(LessonBlock(cellLessons[position]));
                }
                cell.Child = stack;
            }

            Grid.SetColumn(cell, index + 1);
            Grid.SetRow(cell, row);
            TableGrid.Children.Add(cell);
        }
    }

    // Palette des matières : bord et teinte, comme les intercalaires d'un classeur.
    private static Brush LessonInk(string? subject) => SubjectPalette.Border(subject);

    private static Brush LessonTint(string? subject) => SubjectPalette.Tint(subject);

    private static Brush LessonText(string? subject) => SubjectPalette.Text(subject);

    private FrameworkElement LessonBlock(EntLesson lesson)
    {
        var stack = new StackPanel { Opacity = lesson.Canceled ? 0.5 : 1.0 };

        // Une grille, pas une pile horizontale : sinon la matière ne se replie jamais.
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(lesson.Subject) ? "Cours" : lesson.Subject,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = LessonText(lesson.Subject),
            TextWrapping = TextWrapping.Wrap,
        });
        if (lesson.Canceled)
        {
            var badge = new Border
            {
                Background = Resource("Marge"),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(6, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "annulé",
                    FontSize = 10,
                    Foreground = Resource("Bg"),
                },
            };
            Grid.SetColumn(badge, 1);
            header.Children.Add(badge);
        }
        stack.Children.Add(header);

        string meta = string.Join(", ", new[] { lesson.Room, lesson.Teachers }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
        if (meta.Length > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = meta,
                FontSize = 11,
                Foreground = Resource("Faint"),
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        if (!string.IsNullOrWhiteSpace(lesson.Title))
        {
            stack.Children.Add(new TextBlock
            {
                Text = lesson.Title,
                FontFamily = (FontFamily)FindResource("UiDisplay"),
                FontStyle = FontStyles.Italic,
                FontSize = 11.5,
                Foreground = Resource("Muted"),
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        return new Border
        {
            Background = LessonTint(lesson.Subject),
            BorderBrush = LessonInk(lesson.Subject),
            BorderThickness = new Thickness(4, 0, 0, 0),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 4, 6, 5),
            Child = stack,
        };
    }

    private Brush Resource(string key) => (Brush)FindResource(key);

    private void UpdateWeekLabel()
    {
        DateTime monday = StartOfWeek(_week);
        DateTime sunday = monday.AddDays(6);
        WeekLabel.Text = monday.Month == sunday.Month
            ? $"Semaine du {monday:d} au {sunday:d MMMM yyyy}"
            : $"Semaine du {monday:d MMMM} au {sunday:d MMMM yyyy}";
    }

    private void OnPrevious(object sender, RoutedEventArgs e)
    {
        _week = _week.AddDays(-7);
        _ = RefreshAsync();
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        _week = _week.AddDays(7);
        _ = RefreshAsync();
    }

    private void OnThisWeek(object sender, RoutedEventArgs e)
    {
        _week = DateTime.Today;
        _ = RefreshAsync();
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => _ = RefreshAsync(true);

    private void OnStateAction(object sender, RoutedEventArgs e) => _stateAction?.Invoke();
}
