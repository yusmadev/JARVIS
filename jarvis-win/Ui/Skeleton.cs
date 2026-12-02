using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Jarvis.Ui;

/// <summary>
/// Le squelette d'attente : trois cartes grises à la forme des vraies, qui
/// respirent doucement. Il remplace « Chargement… » — une page qui garde sa
/// silhouette pendant que l'ENT répond ne saute pas d'un état à l'autre.
/// </summary>
public sealed class Skeleton : StackPanel
{
    private static readonly (double Title, double Line)[] Widths =
    [
        (132, 328),
        (196, 264),
        (158, 300),
    ];

    private bool _running;
    private bool _built;

    public Skeleton()
    {
        Orientation = Orientation.Vertical;
        IsHitTestVisible = false;
        Loaded += (_, _) => Build();
    }

    public void Show()
    {
        _running = true;
        Visibility = Visibility.Visible;
        Motion.Skeleton(this, true);
    }

    public void Hide()
    {
        _running = false;
        Visibility = Visibility.Collapsed;
        Motion.Skeleton(this, false);
    }

    private void Build()
    {
        if (_built)
        {
            return;
        }
        _built = true;

        foreach ((double title, double line) in Widths)
        {
            var card = new Border
            {
                Height = 62,
                Margin = new Thickness(0, 0, 0, 9),
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 13, 16, 13),
            };
            card.SetResourceReference(Border.BackgroundProperty, "Surface");
            card.SetResourceReference(Border.BorderBrushProperty, "Line");

            var rows = new StackPanel();
            rows.Children.Add(Bar(title, 12));
            rows.Children.Add(Bar(line, 10, new Thickness(0, 9, 0, 0)));
            card.Child = rows;
            Children.Add(card);
        }

        if (_running)
        {
            Motion.Skeleton(this, true);
        }
    }

    private static Border Bar(double width, double height, Thickness? margin = null)
    {
        var bar = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(height / 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = margin ?? new Thickness(0),
        };
        // « Disabled » plutôt que « Line » : sur fond blanc, les barres doivent
        // se voir sans devenir des traits noirs.
        bar.SetResourceReference(Border.BackgroundProperty, "Disabled");
        return bar;
    }
}
