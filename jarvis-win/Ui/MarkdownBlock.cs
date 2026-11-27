using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Jarvis.Ui;

/// <summary>Un bloc de texte Markdown, réutilisable dans une liaison XAML.</summary>
public sealed class MarkdownBlock : ContentControl
{
    /// <summary>
    /// Un rendu Markdown coûte plusieurs millisecondes (mesuré : 7 à 12 ms pour
    /// une réponse) ; à un rendu par morceau, le fil passait la moitié de son
    /// temps à reconstruire du texte. On rend donc au plus toutes les 100 ms et
    /// toujours le texte le plus récent.
    /// </summary>
    private const int IntervalMs = 100;

    public static readonly DependencyProperty MarkdownProperty = DependencyProperty.Register(
        nameof(Markdown), typeof(string), typeof(MarkdownBlock),
        new PropertyMetadata("", OnMarkdownChanged));

    private readonly DispatcherTimer _timer;
    private string _shown = "";
    private string? _pending;
    private long _renderedAt;

    public MarkdownBlock()
    {
        Focusable = false;
        IsTabStop = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(IntervalMs) };
        _timer.Tick += (_, _) => Flush();
    }

    public string Markdown
    {
        get => (string)GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    private static void OnMarkdownChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is MarkdownBlock block)
        {
            block.Queue(args.NewValue as string ?? "");
        }
    }

    private void Queue(string text)
    {
        if (text == _shown || text == _pending)
        {
            return;
        }
        _pending = text;
        if (Environment.TickCount64 - _renderedAt >= IntervalMs)
        {
            Flush();
            return;
        }
        _timer.Start();
    }

    private void Flush()
    {
        _timer.Stop();
        if (_pending is null)
        {
            return;
        }
        string text = _pending;
        _pending = null;
        _shown = text;
        _renderedAt = Environment.TickCount64;
        Content = global::Jarvis.Ui.Markdown.Render(text);
    }
}
