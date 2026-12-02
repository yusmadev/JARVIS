using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Jarvis.Core.Ent;

namespace Jarvis.Ui;

/// <summary>
/// L'emploi du temps de la semaine. L'axe du temps est proportionnel : une
/// heure vaut toujours 64 px, donc la hauteur d'une carte dit sa durée.
/// </summary>
public partial class SchedulePage : UserControl
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Une heure = une hauteur fixe, sur l'axe comme sur les cartes.</summary>
    private const double HourHeight = 64;

    /// <summary>La gouttière des heures, à gauche.</summary>
    private const double GutterWidth = 56;

    private readonly EntService _ent;
    private readonly Action _loginRequested;
    private DateTime _week = DateTime.Today;
    private Action? _stateAction;
    private IReadOnlyList<EntDay>? _lastDays;

    // Les cartes posées dans un Canvas : leur largeur dépend de la place
    // réelle, recalculée quand la fenêtre change de taille.
    private readonly List<DayCanvas> _canvases = [];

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

        // Le thème change (Windows, réglages) : les couleurs de matières et les
        // pinceaux sont relus en redessinant, sans rappeler l'ENT.
        ThemePalette.Changed += () =>
        {
            if (_lastDays is not null)
            {
                Render(_lastDays);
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
            AllDayGrid.Width = width;
        }
    }

    public void ForceReload() => _ = RefreshAsync(true);

    internal bool PreviewMode { get; set; }

    /// <summary>Affiche un jeu de données sans appeler l'ENT (rendu de contrôle).</summary>
    internal void Preview(IReadOnlyList<EntDay> days)
    {
        PreviewMode = true;
        // La semaine vient des données affichées : le libellé et les colonnes
        // sont calculés depuis la date du jour affiché.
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
        StateText.Visibility = Visibility.Collapsed;
        Loading.Show();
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
            Loading.Hide();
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
        Loading.Hide();
        StateText.Visibility = Visibility.Visible;
        StateText.Text = message;
        StatePanel.Visibility = Visibility.Visible;
        TableShell.Visibility = Visibility.Collapsed;
        StateButton.Content = action ?? "";
        StateButton.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
        _stateAction = callback;
    }

    /// <summary>
    /// Reconstruit la semaine : lundi → vendredi (+ week-end s'il a des cours).
    /// Chaque jour est une colonne ; les cours se placent au pixel de leur
    /// heure de début et font la hauteur de leur durée.
    /// </summary>
    private void Render(IReadOnlyList<EntDay> days)
    {
        _lastDays = days;
        _canvases.Clear();
        TableGrid.Children.Clear();
        TableGrid.ColumnDefinitions.Clear();
        TableGrid.RowDefinitions.Clear();
        HeaderGrid.Children.Clear();
        HeaderGrid.ColumnDefinitions.Clear();
        HeaderGrid.RowDefinitions.Clear();
        AllDayGrid.Children.Clear();
        AllDayGrid.ColumnDefinitions.Clear();
        AllDayGrid.RowDefinitions.Clear();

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

        AddColumns(HeaderGrid, columns);
        AddColumns(TableGrid, columns);
        AddColumns(AllDayGrid, columns);
        HeaderGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        TableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(hourCount * HourHeight) });

        AddHeader(HeaderGrid, columns);

        // Gouttière des heures.
        var gutter = new Canvas { Width = GutterWidth, Height = hourCount * HourHeight };
        for (int hour = 0; hour <= hourCount; hour++)
        {
            var label = new TextBlock
            {
                Text = $"{firstHour + hour:0}h",
                FontSize = 11,
                FontFamily = (FontFamily)FindResource("Ui"),
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            // Le premier libellé ne doit pas être coupé par le haut du cadre.
            Canvas.SetTop(label, Math.Max(2, hour * HourHeight - 7));
            Canvas.SetLeft(label, 0);
            gutter.Children.Add(label);
        }
        Grid.SetColumn(gutter, 0);
        TableGrid.Children.Add(gutter);

        // L'axe est lu à l'heure du cours, jamais à sa date : une semaine
        // passée ou future se dessine exactement comme celle-ci.
        TimeSpan axisStart = TimeSpan.FromHours(firstHour);
        double firstLessonTop = double.MaxValue;

        for (int index = 0; index < columns.Count; index++)
        {
            DateOnly date = columns[index];
            bool today = date == DateOnly.FromDateTime(DateTime.Today);
            var dayHost = new Grid { Height = hourCount * HourHeight, ClipToBounds = true };
            dayHost.SetResourceReference(Panel.BackgroundProperty, today ? "AccentSoft" : "Bg");

            var hostBorder = new Border
            {
                BorderThickness = new Thickness(0, 0, index == columns.Count - 1 ? 0 : 1, 0),
                Child = dayHost,
            };
            hostBorder.SetResourceReference(Border.BorderBrushProperty, "Line");

            // Les lignes d'heure, sous les cartes.
            var lines = new Grid { IsHitTestVisible = false };
            for (int hour = 0; hour < hourCount; hour++)
            {
                lines.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HourHeight) });
                var rule = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Opacity = 0.7 };
                rule.SetResourceReference(Border.BorderBrushProperty, "Line");
                Grid.SetRow(rule, hour);
                lines.Children.Add(rule);
            }
            dayHost.Children.Add(lines);

            var canvas = new Canvas { ClipToBounds = true };
            dayHost.Children.Add(canvas);

            List<(EntLesson Lesson, DateTime Start, DateTime End)> dayLessons = timed
                .Where(item => DateOnly.FromDateTime(item.Start) == date)
                .OrderBy(item => item.Start)
                .ToList();

            // Deux cours qui se chevauchent se partagent la colonne.
            var laneEnds = new List<DateTime>();
            var placed = new List<PlacedCard>();
            foreach ((EntLesson lesson, DateTime start, DateTime end) in dayLessons)
            {
                int lane = laneEnds.FindIndex(laneEnd => laneEnd <= start);
                if (lane < 0)
                {
                    laneEnds.Add(end);
                    lane = laneEnds.Count - 1;
                }
                else
                {
                    laneEnds[lane] = end;
                }

                double top = (start.TimeOfDay - axisStart).TotalHours * HourHeight + 2;
                double height = Math.Max(26, (end - start).TotalHours * HourHeight - 4);
                firstLessonTop = Math.Min(firstLessonTop, top);

                Border card = LessonCard(lesson, start, height);
                Canvas.SetTop(card, top);
                Canvas.SetLeft(card, 2);
                canvas.Children.Add(card);
                placed.Add(new PlacedCard(card, top, height, lane));
            }

            // Le trait d'heure actuelle, seulement sur la colonne du jour.
            if (today && DateTime.Now.Hour >= firstHour && DateTime.Now.Hour < lastHour)
            {
                DateTime now = DateTime.Now;
                double y = (now.TimeOfDay - axisStart).TotalHours * HourHeight;
                var line = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, y - 1, 0, 0) };
                line.SetResourceReference(Border.BackgroundProperty, "Alert");
                Panel.SetZIndex(line, 20);
                dayHost.Children.Add(line);
            }

            Grid.SetColumn(hostBorder, index + 1);
            TableGrid.Children.Add(hostBorder);
            _canvases.Add(new DayCanvas(canvas, placed, laneEnds.Count));
            canvas.SizeChanged += (_, _) => PlaceCards();
        }

        AddAllDay(columns, allDay);
        PlaceCards();
        AlignHeader();

        // La vue s'ouvre sur le premier cours de la semaine.
        if (firstLessonTop < double.MaxValue)
        {
            double offset = Math.Max(0, firstLessonTop - 12);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,
                new Action(() => TableScroll.ScrollToVerticalOffset(offset)));
        }
    }

    private static void AddColumns(Grid grid, List<DateOnly> columns)
    {
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(GutterWidth) });
        foreach (DateOnly _ in columns)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = 92,
            });
        }
    }

    private void AddHeader(Grid target, List<DateOnly> columns)
    {
        for (int index = 0; index < columns.Count; index++)
        {
            DateOnly date = columns[index];
            bool today = date == DateOnly.FromDateTime(DateTime.Today);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string name = date.ToDateTime(TimeOnly.MinValue).ToString("ddd", French).TrimEnd('.');
            var day = new TextBlock
            {
                Text = char.ToUpper(name[0], French) + name[1..] + " " + date.Day.ToString(French),
                FontSize = 12.5,
                FontWeight = today ? FontWeights.SemiBold : FontWeights.Normal,
                FontFamily = (FontFamily)FindResource("Ui"),
            };
            day.SetResourceReference(TextBlock.ForegroundProperty, today ? "Accent" : "Muted");
            stack.Children.Add(day);

            var cell = new Border
            {
                Padding = new Thickness(10, 10, 10, 10),
                BorderThickness = new Thickness(0, 0, index == columns.Count - 1 ? 0 : 1, 1),
                Child = stack,
            };
            cell.SetResourceReference(Border.BorderBrushProperty, "Line");
            if (today)
            {
                cell.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            }
            Grid.SetColumn(cell, index + 1);
            target.Children.Add(cell);
        }
    }

    /// <summary>Les cours sans horaire : une bande au-dessus de l'axe.</summary>
    private void AddAllDay(List<DateOnly> columns, List<EntLesson> allDay)
    {
        if (allDay.Count == 0)
        {
            AllDayGrid.Visibility = Visibility.Collapsed;
            return;
        }
        AllDayGrid.Visibility = Visibility.Visible;
        AllDayGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int index = 0; index < columns.Count; index++)
        {
            DateOnly date = columns[index];
            List<EntLesson> cellLessons = allDay
                .Where(lesson => DateOnly.FromDateTime(lesson.Start?.LocalDateTime ?? DateTime.MinValue) == date)
                .ToList();
            var stack = new StackPanel { Margin = new Thickness(3, 6, 3, 2) };
            foreach (EntLesson lesson in cellLessons)
            {
                stack.Children.Add(LessonCard(lesson, null, 46));
            }
            var cell = new Border
            {
                BorderThickness = new Thickness(0, 0, index == columns.Count - 1 ? 0 : 1, 0),
                Child = stack,
            };
            cell.SetResourceReference(Border.BorderBrushProperty, "Line");
            Grid.SetColumn(cell, index + 1);
            AllDayGrid.Children.Add(cell);
        }
    }

    private void PlaceCards()
    {
        foreach (DayCanvas day in _canvases)
        {
            double width = day.Canvas.ActualWidth;
            if (width <= 0)
            {
                continue;
            }
            int lanes = Math.Max(1, day.Lanes);
            double laneWidth = Math.Max(20, (width - 4) / lanes);
            foreach (PlacedCard card in day.Cards)
            {
                card.Card.Width = Math.Max(20, laneWidth - 2);
                Canvas.SetLeft(card.Card, 2 + card.Lane * laneWidth);
            }
        }
    }

    /// <summary>
    /// Une carte de cours : matière, horaire et salle, puis le travail donné.
    /// Un cours annulé reste lisible mais s'efface : rayures, titre barré,
    /// et « Annulé » sur sa propre ligne.
    /// </summary>
    private Border LessonCard(EntLesson lesson, DateTime? start, double height)
    {
        Brush tint = SubjectPalette.Tint(lesson.Subject);
        Brush border = SubjectPalette.Border(lesson.Subject);

        var content = new Grid();
        if (lesson.Canceled)
        {
            var stripes = new Rectangle { Fill = StripeBrush(), IsHitTestVisible = false };
            content.Children.Add(stripes);
        }

        // La place réelle décide de la mise en page, pas une hauteur fixe :
        // une carte de 30 minutes fait 28 px là où une heure en fait 60. Sous
        // 46 px, le contenu passe en deux lignes compactes (matière, puis
        // horaire et « Annulé ») ; en dessous de 26 px il n'en reste qu'une,
        // et « Annulé » passe avant la matière. Rien ne dépasse jamais.
        bool canceled = lesson.Canceled;
        bool compact = height < 46;
        double pad = compact ? 3 : 5;
        double innerHeight = Math.Max(12, height - 2 * pad);
        var stack = new StackPanel { Margin = new Thickness(compact ? 7 : 8, pad, 7, pad) };

        string subjectText = string.IsNullOrWhiteSpace(lesson.Subject) ? "Cours" : lesson.Subject;
        string time = start is { } from
            ? $"{from.Hour}h" + (from.Minute > 0 ? $"{from.Minute:00}" : "")
            : "Journée";
        // Un cours annulé doit dire « Annulé » même sur une carte courte :
        // on sacrifie d'abord la salle, puis le titre.
        string room = canceled || string.IsNullOrWhiteSpace(lesson.Room)
            ? ""
            : " · " + lesson.Room;

        Brush alert = (Brush)FindResource("Alert");

        if (compact)
        {
            double compactLine = 13;
            bool twoLines = innerHeight >= 26;
            // Sur une seule ligne, « Annulé » est ce qu'on garde : la matière
            // est déjà dans l'emploi du temps, l'annulation se voit ou non.
            if (twoLines && !canceled)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = subjectText,
                    FontSize = 10.75,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = (FontFamily)FindResource("Ui"),
                    Foreground = border,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxHeight = compactLine,
                });
            }

            var summary = new TextBlock
            {
                // Une seule ligne : la matière et l'heure, séparées ; un cours
                // annulé garde son heure puis « Annulé ».
                Text = twoLines && !canceled ? time + room : (canceled ? time : subjectText + " · " + time),
                FontSize = 10.5,
                FontFamily = (FontFamily)FindResource("Ui"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = compactLine,
                Margin = twoLines ? new Thickness(0, 1, 0, 0) : new Thickness(0),
            };
            summary.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            if (canceled)
            {
                summary.FontWeight = twoLines ? FontWeights.Normal : FontWeights.SemiBold;
                summary.Inlines.Add(new Run(twoLines ? " · Annulé" : " — Annulé") { Foreground = alert });
            }
            stack.Children.Add(summary);

            content.Children.Add(stack);
        }
        else
        {
            const double subjectLine = 16.5;
            const double metaLine = 15;
            const double mentionLine = 17;

            // « Annulé » sur sa propre ligne quand elle tient, sinon sur celle
            // de l'horaire : une carte d'une heure n'a pas les trois lignes.
            bool mentionInline = !canceled ||
                innerHeight < subjectLine + metaLine + mentionLine;
            int lines = Math.Max(1,
                (int)Math.Floor((innerHeight - metaLine - (mentionInline ? 0 : mentionLine)) / subjectLine));
            lines = Math.Min(lines, 2);

            var subject = new TextBlock
            {
                Text = subjectText,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = (FontFamily)FindResource("Ui"),
                Foreground = border,
                TextWrapping = lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = lines * subjectLine,
            };
            stack.Children.Add(subject);

            var meta = new TextBlock
            {
                FontSize = 11,
                FontFamily = (FontFamily)FindResource("Ui"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0),
            };
            meta.Inlines.Add(new Run(time + room));
            if (canceled && mentionInline)
            {
                meta.Inlines.Add(new Run(" · Annulé") { Foreground = alert });
            }
            meta.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            stack.Children.Add(meta);

            if (canceled && !mentionInline)
            {
                var mention = new TextBlock
                {
                    Text = "Annulé",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = (FontFamily)FindResource("Ui"),
                    Foreground = alert,
                    Margin = new Thickness(0, 2, 0, 0),
                };
                stack.Children.Add(mention);
            }

            // Le titre du devoir ne prend que la place laissée libre.
            double used = lines * subjectLine + metaLine + (canceled && !mentionInline ? mentionLine : 0);
            double roomLeft = innerHeight - used - 3;
            if (!string.IsNullOrWhiteSpace(lesson.Title) && roomLeft >= 14)
            {
                var title = new TextBlock
                {
                    Text = lesson.Title,
                    FontSize = 11,
                    FontFamily = (FontFamily)FindResource("Ui"),
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxHeight = Math.Min(32, roomLeft),
                    Margin = new Thickness(0, 3, 0, 0),
                };
                title.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                if (canceled)
                {
                    title.TextDecorations = TextDecorations.Strikethrough;
                }
                stack.Children.Add(title);
            }

            content.Children.Add(stack);
        }

        var card = new Border
        {
            Background = tint,
            BorderBrush = border,
            BorderThickness = new Thickness(3, 0, 0, 0),
            CornerRadius = new CornerRadius(10),
            Height = Math.Max(26, height),
            Opacity = lesson.Canceled ? 0.55 : 1,
            ClipToBounds = true,
            Child = content,
            ToolTip = string.IsNullOrWhiteSpace(lesson.Teachers)
                ? null
                : string.Join(", ", lesson.Teachers),
        };
        return card;
    }

    /// <summary>Les rayures d'un cours annulé, dans la couleur de la ligne.</summary>
    private Brush StripeBrush()
    {
        Color line = ((SolidColorBrush)FindResource("Muted")).Color;
        var brush = new DrawingBrush
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 8, 8),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 8, 8),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill,
            Opacity = 0.35,
        };
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(90, line.R, line.G, line.B)), 1.4);
        var geometry = new GeometryDrawing(null, pen,
            new LineGeometry(new Point(0, 8), new Point(8, 0)));
        brush.Drawing = geometry;
        brush.Freeze();
        return brush;
    }

    private static DateTime StartOfWeek(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private void UpdateWeekLabel()
    {
        DateTime monday = StartOfWeek(_week);
        DateTime sunday = monday.AddDays(6);
        // Un seul format de date, partout : « 23 – 29 novembre 2026 ».
        WeekLabel.Text = monday.Month == sunday.Month
            ? $"{monday.Day} – {sunday.Day} {sunday.ToString("MMMM yyyy", French)}"
            : $"{monday.Day} {monday.ToString("MMMM", French)} – {sunday.Day} {sunday.ToString("MMMM yyyy", French)}";
    }

    private async void OnPrevious(object sender, RoutedEventArgs e)
    {
        _week = _week.AddDays(-7);
        await RefreshAsync();
        Motion.SlideIn(TableShell, -16, horizontal: true);
    }

    private async void OnNext(object sender, RoutedEventArgs e)
    {
        _week = _week.AddDays(7);
        await RefreshAsync();
        Motion.SlideIn(TableShell, 16, horizontal: true);
    }

    private void OnThisWeek(object sender, RoutedEventArgs e)
    {
        _week = DateTime.Today;
        _ = RefreshAsync();
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => _ = RefreshAsync(true);

    private void OnStateAction(object sender, RoutedEventArgs e) => _stateAction?.Invoke();

    private sealed record PlacedCard(Border Card, double Top, double Height, int Lane);

    private sealed record DayCanvas(Canvas Canvas, List<PlacedCard> Cards, int Lanes);
}
