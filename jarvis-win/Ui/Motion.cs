using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Jarvis.Ui;

/// <summary>
/// Les mouvements du brief, centralisés. Chaque appelant passe par ici pour
/// qu'un seul réglage (les animations système) suffise à tout arrêter.
/// </summary>
internal static class Motion
{
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    /// <summary>
    /// Le réglage « animations réduites » de Jarvis. Il coupe tout ce que le
    /// système autorise, sans redémarrer : la boule relit ce drapeau à chaque
    /// image.
    /// </summary>
    public static bool ForceReduce { get; set; }

    /// <summary>Vrai quand Windows autorise les animations et que Jarvis ne les coupe pas.</summary>
    public static bool Enabled => !ForceReduce && SystemParameters.ClientAreaAnimation;

    public static void PageIn(FrameworkElement host, int direction)
    {
        double offset = 14 * direction;
        if (!Enabled)
        {
            host.Opacity = 1;
            host.RenderTransform = Transform.Identity;
            return;
        }

        var translate = new TranslateTransform(offset, 0);
        host.RenderTransform = translate;
        host.Opacity = 0;

        TimeSpan duration = TimeSpan.FromSeconds(0.26);
        host.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration) { EasingFunction = Ease });
        translate.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(offset, 0, duration) { EasingFunction = Ease });
    }

    /// <summary>Le trait rouge se redessine de gauche à droite.</summary>
    public static void DrawRule(Border? rule)
    {
        if (rule is null)
        {
            return;
        }

        rule.RenderTransformOrigin = new Point(0, 0.5);
        var scale = new ScaleTransform(1, 1);
        rule.RenderTransform = scale;
        if (!Enabled)
        {
            return;
        }

        scale.ScaleX = 0;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.5))
            {
                BeginTime = TimeSpan.FromSeconds(0.12),
                EasingFunction = Ease,
            });
    }

    /// <summary>Un message arrive en fondu, avec 8 px de glissement.</summary>
    public static void MessageIn(FrameworkElement element)
    {
        if (!Enabled)
        {
            return;
        }

        var translate = new TranslateTransform(0, 8);
        element.RenderTransform = translate;
        element.Opacity = 0;

        TimeSpan duration = TimeSpan.FromSeconds(0.35);
        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration) { EasingFunction = Ease });
        translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(8, 0, duration) { EasingFunction = Ease });
    }

    /// <summary>Le bouton d'envoi fait un petit rebond quand il devient actif.</summary>
    public static void Pop(FrameworkElement element, double peak = 1.18)
    {
        if (!Enabled)
        {
            return;
        }

        element.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        element.RenderTransform = scale;

        var grow = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.35) };
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromPercent(0.4), Ease));
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1)));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow.Clone());
    }

    /// <summary>La flèche s'envole, revient par le bas, et une onde part du bouton.</summary>
    public static void Send(FrameworkElement glyph, Button button)
    {
        if (!Enabled)
        {
            return;
        }

        var translate = new TranslateTransform();
        glyph.RenderTransform = translate;
        TimeSpan duration = TimeSpan.FromSeconds(0.55);

        var fly = new DoubleAnimationUsingKeyFrames { Duration = duration };
        fly.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        fly.KeyFrames.Add(new LinearDoubleKeyFrame(-26, KeyTime.FromPercent(0.45)));
        fly.KeyFrames.Add(new LinearDoubleKeyFrame(26, KeyTime.FromPercent(0.46)));
        fly.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        translate.BeginAnimation(TranslateTransform.YProperty, fly);

        var blink = new DoubleAnimationUsingKeyFrames { Duration = duration };
        blink.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        blink.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.45)));
        blink.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0.46)));
        blink.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(1)));
        glyph.BeginAnimation(UIElement.OpacityProperty, blink);

        if (button.Template?.FindName("Ripple", button) is FrameworkElement ripple)
        {
            // Le transform du template est gelé : on en pose un neuf, animable.
            var scale = new ScaleTransform(1, 1);
            ripple.RenderTransformOrigin = new Point(0.5, 0.5);
            ripple.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.3, 1.5, duration) { EasingFunction = Ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.3, 1.5, duration) { EasingFunction = Ease });
            ripple.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(1, 0, duration) { EasingFunction = Ease });
        }
    }

    /// <summary>Anneau du micro : un halo bleu qui s'éloigne, ou rien du tout.</summary>
    public static void MicRing(Button button, bool listening)
    {
        if (button.Template?.FindName("Ring", button) is not FrameworkElement ring)
        {
            return;
        }

        // Le transform du template est gelé : on en pose un neuf, animable.
        var scale = new ScaleTransform(1, 1);
        ring.RenderTransformOrigin = new Point(0.5, 0.5);
        ring.RenderTransform = scale;

        if (!listening || !Enabled)
        {
            ring.BeginAnimation(UIElement.OpacityProperty, null);
            ring.Opacity = listening ? 0.28 : 0;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = scale.ScaleY = listening ? 1.22 : 1;
            return;
        }

        ring.Opacity = 0.9;
        var pulse = new DoubleAnimation(1, 1.38, TimeSpan.FromSeconds(1.4))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = Ease,
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse.Clone());
        ring.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0.9, 0, TimeSpan.FromSeconds(1.4))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            });
    }

    /// <summary>Halo du champ pendant l'écoute : il respire, ou reste discret.</summary>
    public static void ListeningHalo(FrameworkElement? halo, bool listening)
    {
        if (halo is null)
        {
            return;
        }

        halo.BeginAnimation(UIElement.OpacityProperty, null);
        if (!listening)
        {
            halo.Opacity = 0;
            return;
        }

        if (!Enabled)
        {
            halo.Opacity = 0.22;
            return;
        }

        halo.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0.28, 0.06, TimeSpan.FromSeconds(1.4))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
            });
    }

    /// <summary>Égaliseur du micro : quatre barres décalées, ou des barres fixes.</summary>
    public static void Equalizer(Panel bars, bool listening)
    {
        for (int index = 0; index < bars.Children.Count; index++)
        {
            if (bars.Children[index] is not FrameworkElement bar)
            {
                continue;
            }

            if (bar.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
            {
                scale = new ScaleTransform(1, 1);
                bar.RenderTransformOrigin = new Point(0.5, 0.5);
                bar.RenderTransform = scale;
            }

            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleY = 1;
            if (!listening || !Enabled)
            {
                continue;
            }

            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(0.25, 1, TimeSpan.FromSeconds(0.35))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromSeconds(0.12 * index),
                    EasingFunction = Ease,
                });
        }
    }

    /// <summary>Trois points bleus qui rebondissent pendant la réflexion.</summary>
    public static void Typing(Panel dots, bool running)
    {
        for (int index = 0; index < dots.Children.Count; index++)
        {
            if (dots.Children[index] is not FrameworkElement dot)
            {
                continue;
            }

            if (dot.RenderTransform is not TranslateTransform translate || translate.IsFrozen)
            {
                translate = new TranslateTransform();
                dot.RenderTransform = translate;
            }

            translate.BeginAnimation(TranslateTransform.YProperty, null);
            translate.Y = 0;
            if (!running || !Enabled)
            {
                continue;
            }

            translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0, -6, TimeSpan.FromSeconds(0.5))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromSeconds(0.15 * index),
                    EasingFunction = Ease,
                });
        }
    }

    /// <summary>La pastille de navigation glisse d'un onglet à l'autre.</summary>
    public static void SlideTo(FrameworkElement indicator, double top, bool animate)
    {
        if (indicator.RenderTransform is not TranslateTransform transform || transform.IsFrozen)
        {
            transform = new TranslateTransform();
            indicator.RenderTransform = transform;
        }

        // La valeur animée courante est le point de départ du glissement. Il faut
        // la relever avant de retirer l'animation : sinon la base (0) revient et
        // la pastille repart du haut du menu à chaque clic.
        double from = transform.Y;
        transform.BeginAnimation(TranslateTransform.YProperty, null);
        if (!animate || !Enabled)
        {
            transform.Y = top;
            return;
        }

        transform.Y = from;
        transform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(from, top, TimeSpan.FromSeconds(0.34))
            {
                EasingFunction = Ease,
            });
    }
}
