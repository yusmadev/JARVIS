using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace Jarvis.Ui;

/// <summary>
/// Défilement à la molette fluide et régulier, posé sur un ScrollViewer.
///
/// La molette de Windows déplace de gros crans secs : on accumule la demande
/// dans une cible et on y glisse en quelques images. Les champs de saisie et
/// les listes qui défilent à l'intérieur gardent la main : la molette sur un
/// menu déroulant ou une zone de texte ne fait pas défiler la page entière.
/// </summary>
public static class SmoothScroll
{
    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(SmoothScroll),
            new PropertyMetadata(false, OnEnabledChanged));

    public static void SetEnabled(DependencyObject element, bool value) =>
        element.SetValue(EnabledProperty, value);

    public static bool GetEnabled(DependencyObject element) =>
        (bool)element.GetValue(EnabledProperty);

    /// <summary>Distance parcourue par cran de molette, en pixels. 78 par défaut.</summary>
    public static readonly DependencyProperty StepProperty =
        DependencyProperty.RegisterAttached("Step", typeof(double), typeof(SmoothScroll),
            new PropertyMetadata(78.0));

    public static void SetStep(DependencyObject element, double value) =>
        element.SetValue(StepProperty, value);

    public static double GetStep(DependencyObject element) =>
        (double)element.GetValue(StepProperty);

    /// <summary>
    /// La fin d'un texte qui grandit, par exemple un raisonnement : la vue
    /// suit sa fin. La carte se lie ainsi à son état, sans retrouver ses
    /// éléments par leur nom dans le modèle du message.
    /// </summary>
    public static readonly DependencyProperty TailProperty =
        DependencyProperty.RegisterAttached("Tail", typeof(string), typeof(SmoothScroll),
            new PropertyMetadata(null, OnTailChanged));

    public static void SetTail(DependencyObject element, string? value) =>
        element.SetValue(TailProperty, value);

    public static string? GetTail(DependencyObject element) =>
        (string?)element.GetValue(TailProperty);

    private static void OnTailChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not ScrollViewer view || e.NewValue is not string)
        {
            return;
        }
        // Le texte vient de changer : la mise en page le mesure à la prochaine
        // image, donc on ne défile qu'une fois qu'il a grandi.
        view.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (view.IsVisible && view.ScrollableHeight > 0)
            {
                view.ScrollToEnd();
            }
        }), DispatcherPriority.Loaded);
    }

    private static readonly DependencyProperty GlideProperty =
        DependencyProperty.RegisterAttached("Glide", typeof(GlideState), typeof(SmoothScroll));

    private static void OnEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not ScrollViewer view)
        {
            return;
        }

        view.PreviewMouseWheel -= OnWheel;
        view.Unloaded -= OnUnloaded;
        view.RemoveHandler(FrameworkElement.RequestBringIntoViewEvent, BringHandler);
        if (e.NewValue is true)
        {
            view.PreviewMouseWheel += OnWheel;
            view.Unloaded += OnUnloaded;
            view.AddHandler(FrameworkElement.RequestBringIntoViewEvent, BringHandler, true);
            view.PanningMode = PanningMode.VerticalOnly;
            view.IsDeferredScrollingEnabled = false;
        }
    }

    private static readonly RequestBringIntoViewEventHandler BringHandler = OnBringIntoView;

    /// <summary>
    /// Pendant une glisse, un champ qui a le focus demandait à revenir dans la
    /// vue à chaque image : la page remontait d'un cran et la molette vers le
    /// haut semblait cassée. On ignore ces demandes le temps de l'animation.
    /// </summary>
    private static void OnBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (sender is ScrollViewer view &&
            view.GetValue(GlideProperty) is GlideState state && state.Running)
        {
            e.Handled = true;
        }
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ScrollViewer view)
        {
            view.PreviewMouseWheel -= OnWheel;
            view.Unloaded -= OnUnloaded;
            view.RemoveHandler(FrameworkElement.RequestBringIntoViewEvent, BringHandler);
        }
    }

    /// <summary>
    /// Le ScrollViewer le plus proche de l'élément survolé, s'il diffère du nôtre.
    ///
    /// Un événement souris peut partir d'un Run (un morceau de texte) : ce n'est
    /// pas un objet visuel, et VisualTreeHelper lève « n'est pas un objet Visual ».
    /// On remonte donc par l'arbre logique tant qu'on est dans du contenu, par
    /// l'arbre visuel dès qu'on tient un élément.
    /// </summary>
    private static ScrollViewer? Inner(ScrollViewer outer, object? source)
    {
        DependencyObject? current = source as DependencyObject;
        while (current is not null)
        {
            if (current is ScrollViewer viewer)
            {
                return viewer;
            }
            if (ReferenceEquals(current, outer))
            {
                return null;
            }
            current = ParentOf(current);
        }
        return null;
    }

    /// <summary>
    /// Le parent d'un nœud quelconque : visuel pour un élément, logique pour du
    /// contenu (Run, Paragraph, Hyperlink). En cas de doute, on ne lève jamais :
    /// un défaut de défilement est préférable à une boîte d'erreur.
    /// </summary>
    private static DependencyObject? ParentOf(DependencyObject node)
    {
        if (node is Visual or Visual3D)
        {
            try
            {
                return VisualTreeHelper.GetParent(node);
            }
            catch (InvalidOperationException)
            {
                // Nœud visuel détaché ou cas limite de WPF : l'arbre logique
                // reste une réponse valable.
            }
        }
        return LogicalTreeHelper.GetParent(node);
    }

    /// <summary>Vérification de développement : remonter depuis un Run ne doit plus lever.</summary>
    internal static string Probe(object? source)
    {
        try
        {
            Inner(new ScrollViewer(), source);
            return "ok";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name + " : " + ex.Message;
        }
    }

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer view || e.Handled || e.Delta == 0)
        {
            return;
        }

        // Une listbox ou une zone de texte qui défile vraiment sous le
        // curseur : c'est elle qui décide, pas la page.
        ScrollViewer? inner = Inner(view, e.OriginalSource);
        if (inner is not null && inner != view && inner.ScrollableHeight > 0.5)
        {
            return;
        }
        if (view.ScrollableHeight <= 0)
        {
            return;
        }

        e.Handled = true;
        // Un cran de molette vaut 120 : on le convertit en une distance choisie
        // pour cette zone, indépendante du réglage « lignes par cran » de Windows.
        double notches = e.Delta / 120.0;
        // Pendant une glisse, on repart de la cible en cours et non de la
        // position affichée : sinon chaque cran reçu pendant l'animation ne
        // gagnait que les quelques pixels déjà parcourus, et la molette vers le
        // haut donnait l'impression de ne plus défiler.
        double from = view.VerticalOffset;
        if (view.GetValue(GlideProperty) is GlideState running && running.Running)
        {
            from = running.Target;
        }
        double target = Math.Clamp(from - notches * GetStep(view), 0, view.ScrollableHeight);
        Glide(view, target);
    }

    private static void Glide(ScrollViewer view, double target)
    {
        var state = (GlideState?)view.GetValue(GlideProperty);
        if (state is not null && state.Running)
        {
            state.Target = target;
            return;
        }

        state = new GlideState { Target = target, View = view };
        state.Timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(15),
        };
        state.Timer.Tick += (_, _) =>
        {
            double remaining = state.Target - state.View.VerticalOffset;
            if (Math.Abs(remaining) < 0.6)
            {
                state.View.ScrollToVerticalOffset(state.Target);
                state.Timer.Stop();
                state.Running = false;
                state.View.SetValue(GlideProperty, null);
                return;
            }
            // Un tiers de ce qui reste par image : arrivée douce en ~10 images.
            state.View.ScrollToVerticalOffset(state.View.VerticalOffset + remaining * 0.34);
        };
        view.SetValue(GlideProperty, state);
        state.Running = true;
        state.Timer.Start();
    }

    private sealed class GlideState
    {
        public ScrollViewer View = null!;
        public DispatcherTimer Timer = null!;
        public double Target;
        public bool Running;
    }
}
