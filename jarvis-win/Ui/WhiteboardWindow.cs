using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Jarvis.Core;
using Microsoft.Win32;

namespace Jarvis.Ui;

/// <summary>
/// Le tableau plein écran. Jarvis y construit une figure élément par élément :
/// chaque étape de la scène apparaît quand sa phrase est prononcée, le crayon
/// suivant le trait. L'élève peut annoter, zoomer, déplacer, insérer une image,
/// partir d'un modèle ou exporter le résultat.
/// </summary>
public sealed class WhiteboardWindow : Window
{
    private readonly BoardView _board = new();
    private readonly InkCanvas _ink = new();
    private readonly Grid _surface = new();
    private readonly Grid _viewport = new();
    private readonly Voice? _voice;
    private readonly DispatcherTimer _timer;
    private readonly TextBlock _label;
    private readonly TextBlock _hint;
    private readonly TextBlock _zoomLabel;
    private readonly Dictionary<string, int> _cues = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _tools = new(StringComparer.Ordinal);
    private BoardScene _scene = BoardScene.Empty;
    private int _step;
    private double _age;
    private string _mode = "read";
    private double _zoom = 1;
    private double _panX;
    private double _panY;
    private bool _panning;
    private Point _panStart;
    private double _panStartX;
    private double _panStartY;
    private BoardShare? _share;
    private bool _remoteInk;
    private bool _remoteScene;

    public WhiteboardWindow(Voice? voice = null)
    {
        _voice = voice;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = false;
        Background = new SolidColorBrush(Color.FromRgb(0xFB, 0xFC, 0xFE));
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        MinWidth = 520;
        MinHeight = 380;

        Rect area = SystemParameters.WorkArea;
        Left = area.Left;
        Top = area.Top;
        Width = area.Width;
        Height = area.Height;

        var dot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = new SolidColorBrush(Color.FromRgb(0x2A, 0x6B, 0xFF)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };
        _label = new TextBlock
        {
            Text = "TABLEAU",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _label.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        _hint = new TextBlock
        {
            Text = "Toutes matières · annoter, zoomer, partager · Échap pour fermer",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 0, 0),
            MaxWidth = 430,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        var replay = ActionButton("Rejouer", Play);
        replay.Margin = new Thickness(0, 0, 10, 0);
        var close = ActionButton("Fermer", Close);

        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(dot);
        left.Children.Add(_label);
        left.Children.Add(_hint);

        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(replay);
        right.Children.Add(close);

        var bar = new DockPanel
        {
            LastChildFill = true,
            Margin = new Thickness(28, 14, 28, 4),
        };
        DockPanel.SetDock(left, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(left);
        bar.Children.Add(right);

        _zoomLabel = new TextBlock
        {
            Text = "100 %",
            Width = 46,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 11,
            Foreground = Brushes.Gray,
        };
        var tools = BuildTools();

        _board.MoveMode = false;
        _board.ElementMoved += (id, delta) => _share?.SendMove(id, delta.X, delta.Y);
        _ink.Background = Brushes.Transparent;
        _ink.IsHitTestVisible = false;
        _ink.EditingMode = InkCanvasEditingMode.None;
        _ink.Strokes.StrokesChanged += OnStrokesChanged;

        _surface.RenderTransformOrigin = new Point(0, 0);
        _surface.RenderTransform = new MatrixTransform();
        _surface.Children.Add(_board);
        _surface.Children.Add(_ink);

        _viewport.ClipToBounds = true;
        _viewport.Background = Brushes.Transparent;
        _viewport.Children.Add(_surface);
        _viewport.PreviewMouseWheel += OnWheel;
        _viewport.PreviewMouseDown += OnViewportDown;
        _viewport.PreviewMouseMove += OnViewportMove;
        _viewport.PreviewMouseUp += OnViewportUp;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(bar, 0);
        Grid.SetRow(tools, 1);
        Grid.SetRow(_viewport, 2);
        root.Children.Add(bar);
        root.Children.Add(tools);
        root.Children.Add(_viewport);
        Content = root;
        SetMode("read");

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33),
        };
        _timer.Tick += OnTick;
        if (_voice is not null)
        {
            _voice.Utterance += OnUtterance;
        }
        Closed += (_, _) =>
        {
            StopPlayback();
            _share?.Dispose();
            _share = null;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Undo();
                e.Handled = true;
            }
        };
    }

    public BoardScene Scene => _scene;

    private WrapPanel BuildTools()
    {
        var bar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(24, 0, 24, 8),
        };

        bar.Children.Add(Tool("Lire", "read"));
        bar.Children.Add(Tool("Stylo", "pen"));
        bar.Children.Add(Tool("Surligneur", "highlight"));
        bar.Children.Add(Tool("Gomme", "erase"));
        bar.Children.Add(Tool("Déplacer", "move"));
        bar.Children.Add(Tool("Main", "main"));
        bar.Children.Add(Tool("Annuler", "undo"));
        bar.Children.Add(Separator());
        bar.Children.Add(Tool("−", "zoomout"));
        bar.Children.Add(new Border
        {
            Child = _zoomLabel,
            VerticalAlignment = VerticalAlignment.Center,
        });
        bar.Children.Add(Tool("+", "zoomin"));
        bar.Children.Add(Separator());
        bar.Children.Add(Tool("Image", "image"));
        bar.Children.Add(TemplatePicker());
        bar.Children.Add(Tool("Exporter", "export"));
        bar.Children.Add(Tool("Partager", "share"));

        return bar;
    }

    private Button Tool(string text, string action)
    {
        Button button = ActionButton(text, () => OnTool(action));
        // « + » et « − » ne disent rien à un lecteur d'écran : on nomme les
        // deux boutons de zoom, et le libellé suffit pour les autres.
        System.Windows.Automation.AutomationProperties.SetName(button, action switch
        {
            "zoomin" => "Zoom avant",
            "zoomout" => "Zoom arrière",
            _ => text,
        });
        button.Margin = new Thickness(0, 0, 6, 0);
        button.MinWidth = text.Length <= 1 ? 30 : 0;
        if (action is "read" or "pen" or "highlight" or "erase" or "move")
        {
            _tools[action] = button;
        }
        return button;
    }

    private static Button ActionButton(string text, Action click)
    {
        var button = new Button
        {
            Content = text,
            FontSize = 12,
            Padding = new Thickness(12, 6, 12, 6),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 30, 50, 80)),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static Border Separator() => new()
    {
        Width = 1,
        Height = 20,
        Background = new SolidColorBrush(Color.FromArgb(35, 30, 50, 80)),
        Margin = new Thickness(6, 0, 12, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private ComboBox TemplatePicker()
    {
        var picker = new ComboBox
        {
            Width = 128,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            ToolTip = "Partir d'un modèle",
        };
        System.Windows.Automation.AutomationProperties.SetName(picker, "Modèle de tableau");
        picker.Items.Add("Modèle…");
        picker.Items.Add("Frise");        picker.Items.Add("Carte mentale");
        picker.Items.Add("Organigramme");
        picker.SelectedIndex = 0;
        picker.SelectionChanged += (_, _) =>
        {
            int index = picker.SelectedIndex;
            if (index <= 0)
            {
                return;
            }
            picker.SelectedIndex = 0;
            BoardScene template = index switch
            {
                1 => BoardTemplates.Frise("Frise chronologique"),
                2 => BoardTemplates.CarteMentale("Carte mentale"),
                _ => BoardTemplates.Organigramme("Organigramme"),
            };
            Load(template, play: false);
            SkipToEnd();
        };
        return picker;
    }

    private void OnTool(string action)
    {
        switch (action)
        {
            case "undo":
                Undo();
                return;
            case "zoomin":
                SetZoom(_zoom * 1.2, new Point(_viewport.ActualWidth / 2, _viewport.ActualHeight / 2));
                return;
            case "zoomout":
                SetZoom(_zoom / 1.2, new Point(_viewport.ActualWidth / 2, _viewport.ActualHeight / 2));
                return;
            case "image":
                InsertImage();
                return;
            case "export":
                ExportPng();
                return;
            case "share":
                OpenShare();
                return;
        }
        SetMode(action);
    }

    private void SetMode(string mode)
    {
        _mode = mode;
        _board.MoveMode = mode == "move";
        _ink.IsHitTestVisible = mode is "pen" or "highlight" or "erase";
        _ink.EditingMode = mode switch
        {
            "pen" or "highlight" => InkCanvasEditingMode.Ink,
            "erase" => InkCanvasEditingMode.EraseByStroke,
            _ => InkCanvasEditingMode.None,
        };
        _ink.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = mode == "highlight"
                ? Color.FromArgb(255, 255, 214, 64)
                : Color.FromRgb(0x1B, 0x23, 0x33),
            Width = mode == "highlight" ? 16 : 3,
            Height = mode == "highlight" ? 16 : 3,
            FitToCurve = true,
            IsHighlighter = mode == "highlight",
        };
        Cursor = mode switch
        {
            "pen" or "highlight" => Cursors.Pen,
            "erase" => Cursors.No,
            "move" => Cursors.SizeAll,
            "main" => Cursors.Hand,
            _ => Cursors.Arrow,
        };
        foreach ((string name, Button button) in _tools)
        {
            button.Background = name == mode
                ? new SolidColorBrush(Color.FromArgb(28, 42, 107, 255))
                : Brushes.Transparent;
        }
    }

    private void Undo()
    {
        if (_ink.Strokes.Count > 0)
        {
            _ink.Strokes.RemoveAt(_ink.Strokes.Count - 1);
        }
    }

    private void OnStrokesChanged(object sender, StrokeCollectionChangedEventArgs e)
    {
        if (_share is null || _remoteInk || e.Added is null)
        {
            return;
        }
        foreach (Stroke stroke in e.Added)
        {
            var points = stroke.StylusPoints
                .Select(point => new BoardPoint(point.X, point.Y))
                .ToList();
            _share.SendInk(points, stroke.DrawingAttributes.Color.ToString(),
                stroke.DrawingAttributes.Width);
        }
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        Point center = e.GetPosition(_viewport);
        SetZoom(_zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12), center);
        e.Handled = true;
    }

    private void SetZoom(double zoom, Point center)
    {
        zoom = Math.Clamp(zoom, 0.5, 3);
        if (Math.Abs(zoom - _zoom) < 0.001)
        {
            return;
        }
        _panX = center.X - (center.X - _panX) * (zoom / _zoom);
        _panY = center.Y - (center.Y - _panY) * (zoom / _zoom);
        _zoom = zoom;
        ApplyView();
    }

    private void ApplyView()
    {
        _surface.RenderTransform = new MatrixTransform(_zoom, 0, 0, _zoom, _panX, _panY);
        _zoomLabel.Text = Math.Round(_zoom * 100) + " %";
    }

    private void OnViewportDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle ||
            (e.ChangedButton == MouseButton.Left && _mode == "main"))
        {
            _panning = true;
            _panStart = e.GetPosition(_viewport);
            _panStartX = _panX;
            _panStartY = _panY;
            _viewport.CaptureMouse();
            e.Handled = true;
        }
    }

    private void OnViewportMove(object sender, MouseEventArgs e)
    {
        if (!_panning)
        {
            return;
        }
        Point point = e.GetPosition(_viewport);
        _panX = _panStartX + point.X - _panStart.X;
        _panY = _panStartY + point.Y - _panStart.Y;
        ApplyView();
        e.Handled = true;
    }

    private void OnViewportUp(object sender, MouseButtonEventArgs e)
    {
        if (!_panning)
        {
            return;
        }
        _panning = false;
        _viewport.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void InsertImage()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Insérer une image",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp|Tous les fichiers|*.*",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        BoardElement element = new()
        {
            Id = "image_" + Guid.NewGuid().ToString("N")[..6],
            Kind = "image",
            X1 = 180,
            Y1 = 130,
            X2 = 620,
            Y2 = 470,
            Source = dialog.FileName,
        };
        AddElement(element);
    }

    private void AddElement(BoardElement element)
    {
        _scene = _scene with
        {
            Elements = _scene.Elements.Append(element).ToList(),
        };
        if (_scene.Steps.Count == 0)
        {
            _scene = _scene with
            {
                Steps = [new BoardStep("", _scene.Elements.Select(item => item.Id).ToList(), [], [])],
            };
        }
        _board.Scene = _scene;
        _board.Step = Math.Max(0, _board.Step);
        _board.Reveal = 1;
        _share?.SendScene(_scene);
    }

    private void ExportPng()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Exporter le tableau",
            Filter = "Image PNG|*.png",
            FileName = "tableau.png",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        ExportTo(dialog.FileName);
    }

    /// <summary>Export PNG, aussi utilisable par les contrôles automatiques.</summary>
    public void ExportTo(string path)
    {
        if (_surface.ActualWidth < 1 || _surface.ActualHeight < 1)
        {
            return;
        }
        double dpi = VisualTreeHelper.GetDpi(_surface).DpiScaleX;
        var bitmap = new RenderTargetBitmap(
            (int)(_surface.ActualWidth * dpi), (int)(_surface.ActualHeight * dpi),
            96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        bitmap.Render(_surface);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>Dessine immédiatement la scène entière (capture de contrôle).</summary>
    public void SkipToEnd()
    {
        _timer.Stop();
        _step = Math.Max(0, _scene.Steps.Count - 1);
        _board.Step = _step;
        _board.Reveal = 1;
        _board.Pulse = 0.25;
        _board.SnapPen();
    }

    /// <summary>Pose une nouvelle scène et lance l'explication dessinée.</summary>
    public void ShowScene(BoardScene scene) => Load(scene, play: true);

    private void Load(BoardScene scene, bool play)
    {
        _ink.Strokes.Clear();
        _scene = scene;
        string title = scene.Title.Trim();
        _label.Text = title.Length == 0
            ? "TABLEAU"
            : "TABLEAU · " + (title.Length > 34 ? title[..33] + "…" : title).ToUpperInvariant();
        _board.Scene = scene;
        if (_remoteScene)
        {
            _remoteScene = false;
        }
        else
        {
            _share?.SendScene(scene);
        }
        _cues.Clear();
        for (int index = 0; index < scene.Steps.Count; index++)
        {
            string say = Normalize(scene.Steps[index].Say);
            if (say.Length > 0 && !_cues.ContainsKey(say))
            {
                _cues[say] = index;
            }
        }
        if (!IsVisible)
        {
            Show();
        }
        Activate();
        if (play)
        {
            Play();
        }
        else
        {
            _timer.Stop();
            _step = 0;
            _board.Step = 0;
            _board.Reveal = 1;
        }
    }

    private void Play()
    {
        _step = 0;
        _age = 0;
        _board.Step = 0;
        _board.Reveal = 0;
        _board.Pulse = 0;

        if (_voice is not null && !_voice.IsSpeaking)
        {
            _voice.BeginSpeech();
            foreach (BoardStep step in _scene.Steps)
            {
                if (step.Say.Trim().Length > 0)
                {
                    _voice.SpeakQueued(step.Say);
                }
            }
            _voice.EndSpeech();
        }
        _timer.Start();
    }

    /// <summary>La voix commence une phrase : l'étape correspondante se dessine.</summary>
    private void OnUtterance(string text)
    {
        string say = Normalize(text);
        if (say.Length == 0 || _cues.Count == 0)
        {
            return;
        }
        if (!_cues.TryGetValue(say, out int index))
        {
            // La phrase peut arriver avec une coupure ou un préfixe : on cherche
            // l'étape dont le début correspond.
            foreach ((string cue, int cueIndex) in _cues)
            {
                if (say.StartsWith(cue, StringComparison.Ordinal) ||
                    cue.StartsWith(say, StringComparison.Ordinal))
                {
                    index = cueIndex;
                    goto Found;
                }
            }
            return;
        }
    Found:
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => GoTo(index)));
            return;
        }
        GoTo(index);
    }

    private void GoTo(int index)
    {
        if (index < 0 || index >= _scene.Steps.Count)
        {
            return;
        }
        _step = index;
        _age = 0;
        _board.Step = index;
        _board.Reveal = 0;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _age += 0.033;
        _board.Reveal = Math.Min(1, _board.Reveal + 0.033 / 0.55);
        _board.Pulse += 0.014;

        if (_scene.Steps.Count == 0 || _step >= _scene.Steps.Count - 1)
        {
            return;
        }
        // Sans voix (ou si elle est plus lente que prévu), le tableau avance seul
        // sur une durée estimée à partir de la phrase.
        double expected = Expected(_scene.Steps[_step].Say);
        if (_age > expected)
        {
            GoTo(_step + 1);
        }
    }

    private static double Expected(string say)
    {
        int words = say.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return Math.Clamp(2.4 + words * 0.42, 2.8, 14);
    }

    private static string Normalize(string text)
    {
        var clean = new System.Text.StringBuilder(text.Length);
        foreach (char c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == ' ')
            {
                clean.Append(c);
            }
            else if (c is '’' or '\'')
            {
                clean.Append('\'');
            }
        }
        return string.Join(' ', clean.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private void OpenShare()
    {
        var dialog = new Window
        {
            Title = "Partager le tableau",
            Owner = this,
            Width = 380,
            Height = 230,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Topmost = true,
            Background = new SolidColorBrush(Color.FromRgb(0xFB, 0xFC, 0xFE)),
        };
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock
        {
            Text = "Même réseau, même tableau. Le premier héberge, les autres rejoignent son adresse.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 12),
        });
        var ip = new TextBox
        {
            Text = "127.0.0.1",
            Margin = new Thickness(0, 0, 0, 6),
            Padding = new Thickness(6, 4, 6, 4),
            ToolTip = "Adresse de l'hôte qui héberge la session",
        };
        System.Windows.Automation.AutomationProperties.SetName(ip, "Adresse de l'hôte");
        // Le code empêche un inconnu du même Wi-Fi de dessiner sur le tableau.
        var code = new TextBox
        {
            MaxLength = 6,
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(6, 4, 6, 4),
            ToolTip = "Code à six chiffres affiché chez l'hôte",
        };
        System.Windows.Automation.AutomationProperties.SetName(code, "Code de la session");
        var status = new TextBlock
        {
            Text = _share is null ? "Aucune session" : "Session active",
            FontSize = 11,
            Foreground = Brushes.Gray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(ActionButton("Héberger", () => StartHost(status)));
        var join = ActionButton("Rejoindre", () => JoinShare(ip.Text, code.Text, status));
        join.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(join);
        var leave = ActionButton("Quitter", () =>
        {
            _share?.Dispose();
            _share = null;
            status.Text = "Session fermée";
        });
        leave.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(leave);
        panel.Children.Add(ip);
        panel.Children.Add(code);
        panel.Children.Add(actions);
        panel.Children.Add(status);
        dialog.Content = panel;
        dialog.ShowDialog();
    }

    private void StartHost(TextBlock status)
    {
        if (_share is not null)
        {
            status.Text = "Une session est déjà active.";
            return;
        }
        try
        {
            var share = new BoardShare();
            AttachShare(share);
            string code = share.Host();
            share.SendScene(_scene);
            string address = Dns.GetHostAddresses(Dns.GetHostName())
                .FirstOrDefault(candidate =>
                    candidate.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                ?.ToString() ?? "127.0.0.1";
            status.Text = "Hébergement actif : " + address + ":47811 · code " + code;
        }
        catch (Exception ex)
        {
            _share?.Dispose();
            _share = null;
            status.Text = "Impossible d'héberger : " + ex.Message;
        }
    }

    private async void JoinShare(string host, string code, TextBlock status)
    {
        if (_share is not null)
        {
            status.Text = "Une session est déjà active.";
            return;
        }
        host = host.Trim();
        code = code.Trim();
        if (host.Length == 0)
        {
            status.Text = "Indique l'adresse de l'hôte.";
            return;
        }
        if (code.Length == 0)
        {
            status.Text = "Indique le code affiché chez l'hôte.";
            return;
        }
        status.Text = "Connexion à " + host + "…";
        BoardShare? share = null;
        try
        {
            share = new BoardShare();
            AttachShare(share);
            await share.JoinAsync(host, code);
            status.Text = "Connecté à " + host + ".";
        }
        catch (Exception ex)
        {
            share?.Dispose();
            _share = null;
            status.Text = "Connexion impossible : " + ex.Message;
        }
    }

    /// <summary>Branche une session déjà créée (hébergement, connexion ou test).</summary>
    internal void AttachShare(BoardShare share)
    {
        _share = share;
        HookShare(share);
    }

    internal int InkStrokeCount => _ink.Strokes.Count;
    internal BoardView Canvas => _board;
    internal double Zoom => _zoom;
    internal Button ToolButton(string name) => _tools[name];

    /// <summary>Ajoute un trait programmatique pour les contrôles de partage.</summary>
    internal void AddTestStroke()
    {
        var points = new StylusPointCollection([
            new StylusPoint(220, 420),
            new StylusPoint(300, 380),
            new StylusPoint(380, 430),
        ]);
        _ink.Strokes.Add(new Stroke(points));
    }

    private void HookShare(BoardShare share)
    {
        share.SceneReceived += scene => Dispatcher.Invoke(() =>
        {
            _remoteScene = true;
            Load(scene, play: false);
            SkipToEnd();
        });
        share.InkReceived += (points, color, width) => Dispatcher.Invoke(() =>
        {
            Color ink = Color.FromRgb(0x1B, 0x23, 0x33);
            try
            {
                if (ColorConverter.ConvertFromString(color) is Color parsed)
                {
                    ink = parsed;
                }
            }
            catch (FormatException)
            {
                // Couleur inconnue : on garde l'encre par défaut.
            }
            var stylus = new StylusPointCollection(
                points.Select(point => new StylusPoint(point.X, point.Y)));
            var attributes = new DrawingAttributes
            {
                Color = ink,
                Width = width,
                Height = width,
                FitToCurve = true,
            };
            _remoteInk = true;
            _ink.Strokes.Add(new Stroke(stylus, attributes));
            _remoteInk = false;
        });
        share.MoveReceived += (id, dx, dy) => Dispatcher.Invoke(() =>
            _board.ApplyMove(id, new Vector(dx, dy)));
    }

    private void StopPlayback()
    {
        _timer.Stop();
        if (_voice is not null)
        {
            _voice.Utterance -= OnUtterance;
            if (_voice.IsSpeaking)
            {
                _voice.Stop();
            }
        }
    }
}
