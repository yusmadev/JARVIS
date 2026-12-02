using System.IO;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Jarvis.Core;
using Microsoft.Win32;

namespace Jarvis.Ui;

/// <summary>
/// La fenêtre du tableau. Elle ne dessine pas : elle décide. Le document est la
/// seule vérité, chaque geste produit un nouveau document, et l'annulation
/// consiste à revenir au précédent. La lecture rejoue les étapes en parlant.
/// </summary>
public sealed class BoardWindow : Window
{
    private readonly BoardSurface _surface = new();
    private readonly DispatcherTimer _timer;
    private readonly Voice? _voice;
    private readonly TextBlock _title = new();
    private readonly TextBlock _hint = new();
    private readonly TextBlock _status = new();
    private readonly TextBlock _stepLabel = new();
    private readonly TextBlock _zoomLabel = new();
    private readonly Dictionary<BoardTool, Button> _tools = [];
    private readonly BoardHistory _history = new();
    private BoardShare? _share;
    private string? _path;
    private int _step;
    private double _age;
    private bool _playing;
    private bool _speaking;

    public BoardWindow(Voice? voice = null)
    {
        _voice = voice;

        Title = "Tableau";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        MinWidth = 640;
        MinHeight = 460;
        // La fenêtre suit le thème : surface en clair, fond sombre en sombre.
        Background = BoardTheme.Brush("Surface", 0xFB, 0xFC, 0xFE);

        Rect area = SystemParameters.WorkArea;
        Left = area.Left;
        Top = area.Top;
        Width = area.Width;
        Height = area.Height;

        _surface.InkDrawn += stroke => Apply(_document.WithInk([.. _document.Ink, stroke]));
        _surface.InkErased += index => EraseStroke(index);
        _surface.ShapeMoved += MoveShape;
        _surface.SelectionChanged += _ => UpdateStatus();

        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = BoardTheme.Brush("Accent", 0x2A, 0x6B, 0xFF),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };
        _title.Text = "TABLEAU";
        _title.FontSize = 11;
        _title.FontWeight = FontWeights.SemiBold;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        _hint.Text = "Annoter, zoomer, partager · Échap pour fermer";
        _hint.FontSize = 11;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.Margin = new Thickness(18, 0, 0, 0);
        _hint.MaxWidth = 430;
        _hint.TextTrimming = TextTrimming.CharacterEllipsis;
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(dot);
        left.Children.Add(_title);
        left.Children.Add(_hint);

        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(ActionButton("Rejouer", () => Play()));
        right.Children.Add(ActionButton("Fermer", Close));

        var bar = new DockPanel { LastChildFill = true, Margin = new Thickness(28, 14, 28, 4) };
        DockPanel.SetDock(left, Dock.Left);
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(left);
        bar.Children.Add(right);

        var tools = BuildTools();
        var viewport = new Border
        {
            Margin = new Thickness(20, 0, 20, 0),
            ClipToBounds = true,
            Child = _surface,
        };
        _surface.MouseDown += (_, _) => _surface.Focus();

        _zoomLabel.Text = "100 %";
        _zoomLabel.FontSize = 11;
        _zoomLabel.VerticalAlignment = VerticalAlignment.Center;
        _zoomLabel.Margin = new Thickness(0, 0, 18, 0);
        _zoomLabel.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        _stepLabel.FontSize = 11;
        _stepLabel.VerticalAlignment = VerticalAlignment.Center;
        _stepLabel.Margin = new Thickness(0, 0, 18, 0);
        _stepLabel.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        _status.Text = "Prêt.";
        _status.FontSize = 11;
        _status.VerticalAlignment = VerticalAlignment.Center;
        _status.MaxWidth = 900;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");

        var footerLeft = new StackPanel { Orientation = Orientation.Horizontal };
        footerLeft.Children.Add(_status);
        var footerRight = new StackPanel { Orientation = Orientation.Horizontal };
        footerRight.Children.Add(_stepLabel);
        footerRight.Children.Add(_zoomLabel);

        footerLeft.Margin = new Thickness(0, 0, 24, 0);
        var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(28, 6, 28, 12) };
        DockPanel.SetDock(footerLeft, Dock.Left);
        DockPanel.SetDock(footerRight, Dock.Right);
        footer.Children.Add(footerLeft);
        footer.Children.Add(footerRight);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(bar, 0);
        Grid.SetRow(tools, 1);
        Grid.SetRow(viewport, 2);
        Grid.SetRow(footer, 3);
        root.Children.Add(bar);
        root.Children.Add(tools);
        root.Children.Add(viewport);
        root.Children.Add(footer);
        Content = root;

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33),
        };
        _timer.Tick += OnTick;

        if (_voice is not null)
        {
            _voice.SpeakingChanged += OnSpeaking;
        }
        PreviewKeyDown += OnKey;
        Closed += OnClosed;
        Focusable = true;
        Choose(BoardTool.Read);
    }

    private BoardDocument _document => _history.Document;

    /// <summary>La surface du tableau, pour les vérifications des gestes.</summary>
    internal BoardSurface Surface => _surface;

    /// <summary>Le document affiché.</summary>
    internal BoardDocument Document => _document;

    /// <summary>Va à la fin de l'explication sans attendre la voix (captures, vérifications).</summary>
    public void SkipToEnd()
    {
        _timer.Stop();
        _playing = false;
        if (_document.Steps.Count > 0)
        {
            _step = _document.Steps.Count - 1;
            _surface.Step = _step;
        }
        _surface.Reveal = 1;
        _surface.Pulse = 0;
        UpdateStatus();
    }

    /// <summary>Le PNG du tableau, pour l'export et les vérifications.</summary>
    public void ExportTo(string path)
    {
        RenderTargetBitmap bitmap = _surface.Snapshot();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>Affiche un tableau venu de Jarvis et le rejoue.</summary>
    /// <summary>
    /// Charge un document sans l'afficher ni le rejouer : le point commun de
    /// l'ouverture d'un fichier, d'un modèle et d'un tableau reçu. La fenêtre
    /// n'apparaît que quand l'appelant le demande.
    /// </summary>
    internal void Load(BoardDocument document)
    {
        _history.Reset(document);
        Set(document);
        _title.Text = "TABLEAU · " + document.Title.ToUpperInvariant();
    }

    public void ShowDocument(BoardDocument document)
    {
        _path = null;
        Load(document);
        if (!IsVisible)
        {
            Show();
        }
        Activate();
        Play();
    }

    // ---- Lecture -----------------------------------------------------------

    private void Play()
    {
        if (_document.Steps.Count == 0)
        {
            _surface.Reveal = 1;
            SetStatus("Ce tableau n'a pas d'étapes : il est affiché d'un bloc.");
            return;
        }
        _step = 0;
        _age = 0;
        _playing = true;
        _surface.Step = 0;
        _surface.Reveal = 0;
        _surface.FocusId = null;
        SpeakCurrent();
        _timer.Start();
    }

    private void SpeakCurrent()
    {
        if (_document.Steps.Count == 0)
        {
            return;
        }
        BoardStep step = _document.Steps[_step];
        _surface.FocusId = step.Focus.FirstOrDefault();
        if (step.Say.Length > 0)
        {
            _voice?.Speak(step.Say);
        }
        UpdateStatus();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _age += 0.033;
        _surface.Pulse = (Math.Sin(_age * 5) + 1) / 2;
        _surface.Reveal = Math.Min(1, _age / 0.55);

        if (_age > 1.4 && !_speaking)
        {
            Advance();
        }
    }

    private void Advance()
    {
        if (_step + 1 >= _document.Steps.Count)
        {
            Finish();
            return;
        }
        _step++;
        _age = 0;
        _surface.Step = _step;
        _surface.Reveal = 0;
        SpeakCurrent();
    }

    private void Finish()
    {
        _timer.Stop();
        _playing = false;
        _surface.Reveal = 1;
        _surface.Pulse = 0;
        _surface.FocusId = null;
        SetStatus("Fin de l'explication. Tu peux annoter, enregistrer ou exporter.");
        UpdateStatus();
    }

    private void OnSpeaking(bool speaking) => _speaking = speaking;

    // ---- Édition -----------------------------------------------------------

    private void Apply(BoardDocument document)
    {
        _history.Apply(document);
        Set(_history.Document);
        Persist();
        Publish();
    }

    private void Set(BoardDocument document)
    {
        _history.Set(document);
        _surface.Document = document;
        _step = Math.Min(_step, Math.Max(0, document.Steps.Count - 1));
        UpdateStatus();
    }

    private void MoveShape(string id, double dx, double dy)
    {
        if (_document.Find(id) is not { } shape)
        {
            return;
        }
        Apply(_document.Replace(shape.Moved(dx, dy)));
    }

    private void EraseStroke(int index)
    {
        if (index < 0 || index >= _document.Ink.Count)
        {
            return;
        }
        var ink = _document.Ink.ToList();
        ink.RemoveAt(index);
        Apply(_document.WithInk(ink));
    }

    private void DeleteSelected()
    {
        if (_surface.Selected is not { Length: > 0 } id)
        {
            SetStatus("Sélectionne une forme avec l'outil Déplacer, puis Suppr.");
            return;
        }
        _surface.Selected = null;
        Apply(_document.Remove(id));
        SetStatus("Forme supprimée. Ctrl+Z pour revenir.");
    }

    internal void Undo()
    {
        if (!_history.Undo())
        {
            SetStatus("Rien à annuler.");
            return;
        }
        Set(_history.Document);
        Persist();
        Publish();
        SetStatus("Annulé.");
    }

    internal void Redo()
    {
        if (!_history.Redo())
        {
            SetStatus("Rien à rétablir.");
            return;
        }
        Set(_history.Document);
        Persist();
        Publish();
        SetStatus("Rétabli.");
    }

    private void InsertImage()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choisir une image",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        var image = new BoardImage
        {
            Id = "image" + (_document.Shapes.Count + 1),
            Area = new BoardBox(330, 150, 340, 240),
            Source = dialog.FileName,
            Credit = Path.GetFileName(dialog.FileName),
            Style = new BoardStyle("gris", 1.2),
        };
        Apply(_document.Add(image));
        SetStatus("Image ajoutée. Fais-la glisser avec l'outil Déplacer.");
    }

    // ---- Fichiers ----------------------------------------------------------

    private void Persist()
    {
        if (_path is null || _document.Shapes.Count == 0)
        {
            return;
        }
        try
        {
            BoardStore.Save(_document, _path);
        }
        catch (IOException)
        {
            SetStatus("Enregistrement impossible : fichier occupé.");
        }
    }

    private void Save()
    {
        if (_path is null)
        {
            var dialog = new SaveFileDialog
            {
                Title = "Enregistrer le tableau",
                Filter = "Tableau Jarvis|*.board",
                FileName = _document.Title + ".board",
                InitialDirectory = BoardStore.Folder,
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }
            _path = dialog.FileName;
        }
        try
        {
            BoardStore.Save(_document, _path);
            SetStatus("Enregistré dans " + Path.GetFileName(_path) + ".");
        }
        catch (IOException)
        {
            SetStatus("Enregistrement impossible : fichier occupé.");
        }
    }

    private void Open()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Ouvrir un tableau",
            Filter = "Tableau Jarvis|*.board",
            InitialDirectory = BoardStore.Folder,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        BoardDocument? document = BoardStore.Load(dialog.FileName);
        if (document is null)
        {
            SetStatus("Ce fichier n'est pas un tableau lisible.");
            return;
        }
        Load(document);
        _path = dialog.FileName;
        SetStatus("Ouvert : " + Path.GetFileName(dialog.FileName) + ".");
        Play();
    }

    private void Export()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Exporter le tableau",
            Filter = "Image PNG|*.png",
            FileName = _document.Title + ".png",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }
        try
        {
            RenderTargetBitmap bitmap = _surface.Snapshot();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using FileStream stream = File.Create(dialog.FileName);
            encoder.Save(stream);
            SetStatus("Image exportée : " + Path.GetFileName(dialog.FileName) + ".");
        }
        catch (IOException)
        {
            SetStatus("Export impossible : fichier occupé.");
        }
    }

    // ---- Partage -----------------------------------------------------------

    private void ToggleShare()
    {
        if (_share is { IsHost: true })
        {
            _share.Dispose();
            _share = null;
            SetStatus("Partage arrêté.");
            return;
        }
        try
        {
            _share = BoardShare.StartHost();
            _share.StatusChanged += status => Dispatcher.Invoke(() => SetStatus(status));
            _share.Publish(_document);
            SetStatus("Partage ouvert. Code : " + _share.Code +
                      " — l'élève clique sur Rejoindre et le tape sur son PC.");
        }
        catch (SocketException)
        {
            SetStatus("Impossible de partager : le port 47811 est déjà utilisé.");
        }
    }

    private void Join()
    {
        var dialog = new JoinDialog { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            return;
        }
        _share?.Dispose();
        _share = BoardShare.StartGuest(dialog.Address, dialog.Code);
        _share.StatusChanged += status => Dispatcher.Invoke(() => SetStatus(status));
        _share.DocumentReceived += document => Dispatcher.Invoke(() =>
        {
            Load(document);
            SetStatus("Tableau de l'élève suivi en direct.");
        });
        SetStatus("Connexion à " + dialog.Address + "…");
    }

    private void Publish()
    {
        if (_share is { IsHost: true })
        {
            _share.Publish(_document);
        }
    }

    // ---- Barre d'outils ----------------------------------------------------

    private WrapPanel BuildTools()
    {
        var bar = new WrapPanel
        {
            Margin = new Thickness(20, 2, 20, 8),
            VerticalAlignment = VerticalAlignment.Center,
        };

        AddTool(bar, BoardTool.Read, "Lire");
        AddTool(bar, BoardTool.Pen, "Stylo");
        AddTool(bar, BoardTool.Highlighter, "Surligneur");
        AddTool(bar, BoardTool.Eraser, "Gomme");
        AddTool(bar, BoardTool.Move, "Déplacer");
        AddTool(bar, BoardTool.Pan, "Main");

        bar.Children.Add(Separator());
        bar.Children.Add(ActionButton("Annuler", Undo));
        bar.Children.Add(ActionButton("Rétablir", Redo));
        bar.Children.Add(Separator());
        bar.Children.Add(ActionButton("−", () => ChangeZoom(1 / 1.15)));
        bar.Children.Add(ActionButton("+", () => ChangeZoom(1.15)));
        bar.Children.Add(ActionButton("100 %", () =>
        {
            _surface.ResetView();
            UpdateStatus();
        }));
        bar.Children.Add(Separator());

        var models = ActionButton("Modèle", null);
        var menu = new ContextMenu();
        foreach ((string name, Func<BoardDocument> build) in BoardTemplates.All)
        {
            var item = new MenuItem { Header = name };
            item.Click += (_, _) =>
            {
                _path = null;
                Load(build());
                Play();
            };
            menu.Items.Add(item);
        }
        models.ContextMenu = menu;
        models.Click += (_, _) =>
        {
            menu.PlacementTarget = models;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        };
        bar.Children.Add(models);

        bar.Children.Add(ActionButton("Image", InsertImage));
        bar.Children.Add(Separator());
        bar.Children.Add(ActionButton("Enregistrer", Save));
        bar.Children.Add(ActionButton("Ouvrir", Open));
        bar.Children.Add(ActionButton("Exporter", Export));
        bar.Children.Add(ActionButton("Partager", ToggleShare));
        bar.Children.Add(ActionButton("Rejoindre", Join));
        return bar;
    }

    private void AddTool(Panel bar, BoardTool tool, string label)
    {
        Button button = ActionButton(label, () => Choose(tool));
        _tools[tool] = button;
        bar.Children.Add(button);
    }

    private void Choose(BoardTool tool)
    {
        _surface.Tool = tool;
        _surface.Cursor = tool switch
        {
            BoardTool.Pen or BoardTool.Highlighter => Cursors.Pen,
            BoardTool.Eraser => Cursors.No,
            BoardTool.Move => Cursors.SizeAll,
            BoardTool.Pan => Cursors.Hand,
            _ => Cursors.Arrow,
        };
        _surface.InkColor = tool == BoardTool.Highlighter ? "orange" : "encre";
        _surface.InkWidth = tool == BoardTool.Highlighter ? 14 : 3;

        foreach ((BoardTool key, Button button) in _tools)
        {
            bool active = key == tool;
            button.Background = new SolidColorBrush(active
                ? BoardTheme.Accent
                : BoardTheme.Paper);
            button.Foreground = new SolidColorBrush(active
                ? Colors.White
                : BoardTheme.Ink);
            button.BorderBrush = new SolidColorBrush(active
                ? BoardTheme.Accent
                : BoardTheme.Line);
        }
        if (tool != BoardTool.Move)
        {
            _surface.Selected = null;
        }
        _surface.Focus();
        UpdateStatus();
    }

    private void ChangeZoom(double factor)
    {
        _surface.Zoom *= factor;
        UpdateStatus();
    }

    private static Button ActionButton(string text, Action? action)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(11, 5, 11, 5),
            Margin = new Thickness(0, 0, 6, 0),
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            Background = BoardTheme.Brush("Surface", 0xFF, 0xFF, 0xFF),
            Foreground = new SolidColorBrush(BoardTheme.Ink),
            BorderBrush = new SolidColorBrush(BoardTheme.Line),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
        };
        if (action is not null)
        {
            button.Click += (_, _) => action();
        }
        return button;
    }

    private static Border Separator() => new()
    {
        Width = 1,
        Height = 18,
        Margin = new Thickness(6, 0, 12, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Background = new SolidColorBrush(BoardTheme.Line),
    };

    // ---- État --------------------------------------------------------------

    private void SetStatus(string text) => _status.Text = text;

    private void UpdateStatus()
    {
        _zoomLabel.Text = (int)Math.Round(_surface.Zoom * 100) + " %";
        _stepLabel.Text = _document.Steps.Count == 0
            ? ""
            : $"Étape {_step + 1}/{_document.Steps.Count}";
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers == ModifierKeys.Control;
        if (e.Key == Key.Escape)
        {
            Close();
        }
        else if (control && e.Key == Key.Z)
        {
            Undo();
        }
        else if (control && e.Key == Key.Y)
        {
            Redo();
        }
        else if (control && e.Key == Key.S)
        {
            Save();
        }
        else if (control && e.Key == Key.O)
        {
            Open();
        }
        else if (e.Key == Key.Delete)
        {
            DeleteSelected();
        }
        else if (e.Key == Key.Space)
        {
            if (_playing)
            {
                _timer.Stop();
                _playing = false;
                _surface.Reveal = 1;
                SetStatus("Lecture en pause. Espace pour reprendre.");
            }
            else
            {
                Play();
            }
        }
        else if (e.Key == Key.Right && !_playing)
        {
            Advance();
            _surface.Reveal = 1;
        }
        else
        {
            return;
        }
        e.Handled = true;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _timer.Stop();
        if (_voice is not null)
        {
            _voice.SpeakingChanged -= OnSpeaking;
        }
        _share?.Dispose();
        _share = null;

        // Un tableau modifié n'est jamais perdu : il est écrit à la fermeture.
        if (_document.Shapes.Count > 0 && (_history.Edits > 0 || _path is not null))
        {
            try
            {
                _path ??= BoardStore.Save(_document);
                BoardStore.Save(_document, _path);
            }
            catch (IOException)
            {
            }
        }
    }
}

/// <summary>
/// La petite fenêtre qui demande l'adresse et le code pour suivre le tableau
/// d'un autre poste.
/// </summary>
public sealed class JoinDialog : Window
{
    private readonly TextBox _address;
    private readonly TextBox _code;

    public JoinDialog()
    {
        Title = "Rejoindre un tableau";
        Width = 380;
        Height = 200;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.ToolWindow;
        Background = BoardTheme.Brush("Surface", 0xFB, 0xFC, 0xFE);

        _address = new TextBox { Text = "127.0.0.1", Margin = new Thickness(0, 4, 0, 10), Padding = new Thickness(6) };
        _code = new TextBox { Margin = new Thickness(0, 4, 0, 12), Padding = new Thickness(6), MaxLength = 6 };

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "Adresse du PC qui partage", FontSize = 11.5 });
        panel.Children.Add(_address);
        panel.Children.Add(new TextBlock { Text = "Code à six chiffres", FontSize = 11.5 });
        panel.Children.Add(_code);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var ok = new Button { Content = "Rejoindre", Padding = new Thickness(14, 5, 14, 5), IsDefault = true };
        ok.Click += (_, _) =>
        {
            if (Address.Length > 0 && Code.Length > 0)
            {
                DialogResult = true;
            }
        };
        var cancel = new Button
        {
            Content = "Annuler",
            Padding = new Thickness(14, 5, 14, 5),
            Margin = new Thickness(8, 0, 0, 0),
            IsCancel = true,
        };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => _address.Focus();
    }

    public string Address => _address.Text.Trim();

    public string Code => _code.Text.Trim();
}
