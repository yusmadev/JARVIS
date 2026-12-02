using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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

    /// <summary>Les cartes arrivent en cascade : 10 px de montée, 40 ms d'écart.</summary>
    public static void CardsIn(IEnumerable<FrameworkElement> cards)
    {
        if (!Enabled)
        {
            return;
        }

        int index = 0;
        foreach (FrameworkElement card in cards)
        {
            if (index >= 8)
            {
                break;
            }
            var translate = new TranslateTransform(0, 10);
            card.RenderTransform = translate;
            card.Opacity = 0;
            TimeSpan delay = TimeSpan.FromMilliseconds(40 * index);
            TimeSpan duration = TimeSpan.FromSeconds(0.26);
            card.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, duration) { BeginTime = delay, EasingFunction = Ease });
            translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(10, 0, duration) { BeginTime = delay, EasingFunction = Ease });
            index++;
        }
    }

    /// <summary>Même cascade, pour les listes construites par un ItemsControl.</summary>
    public static void CardsIn(ItemsControl list)
    {
        if (!Enabled)
        {
            return;
        }

        // Les conteneurs n'existent qu'après la passe de mise en page.
        list.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            var cards = new List<FrameworkElement>();
            for (int index = 0; index < list.Items.Count && index < 8; index++)
            {
                if (list.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement card)
                {
                    cards.Add(card);
                    Hover(card);
                }
            }
            CardsIn(cards);
        }));
    }

    /// <summary>Une carte cliquable monte de 2 px au survol.</summary>
    public static void Hover(FrameworkElement card)
    {
        var translate = card.RenderTransform as TranslateTransform;
        if (translate is null || translate.IsFrozen)
        {
            translate = new TranslateTransform();
            card.RenderTransform = translate;
        }

        card.MouseEnter += (_, _) =>
        {
            if (!Enabled)
            {
                return;
            }
            translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(translate.Y, -2, TimeSpan.FromSeconds(0.15)) { EasingFunction = Ease });
        };
        card.MouseLeave += (_, _) =>
        {
            translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(translate.Y, 0, TimeSpan.FromSeconds(0.15)) { EasingFunction = Ease });
        };
    }

    /// <summary>La bulle grandit depuis la boule : 0,6 → 1 en 0,4 s.</summary>
    public static void Grow(FrameworkElement element)
    {
        if (!Enabled)
        {
            return;
        }

        element.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(0.6, 0.6);
        element.RenderTransform = scale;
        element.Opacity = 0;
        TimeSpan duration = TimeSpan.FromSeconds(0.4);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.6, 1, duration) { EasingFunction = Ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.6, 1, duration) { EasingFunction = Ease });
        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2)));
    }

    /// <summary>Un panneau entre en glissant (rappel, grille, bandeau).</summary>
    public static void SlideIn(FrameworkElement element, double from = 30, bool horizontal = false)
    {
        if (!Enabled)
        {
            return;
        }

        var translate = new TranslateTransform(horizontal ? from : 0, horizontal ? 0 : from);
        element.RenderTransform = translate;
        TimeSpan duration = TimeSpan.FromSeconds(0.35);
        if (horizontal)
        {
            translate.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(from, 0, duration) { EasingFunction = Ease });
        }
        else
        {
            translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(from, 0, duration) { EasingFunction = Ease });
        }
    }

    /// <summary>Fondu simple, pour un changement de thème ou de contenu.</summary>
    public static void Fade(FrameworkElement element, double seconds = 0.25)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        if (!Enabled)
        {
            element.Opacity = 1;
            return;
        }
        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0.35, 1, TimeSpan.FromSeconds(seconds)) { EasingFunction = Ease });
    }

    /// <summary>La boule s'incline un peu pendant qu'on la glisse.</summary>
    public static void Tilt(FrameworkElement element, double angle)
    {
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        var rotate = element.RenderTransform as RotateTransform;
        if (rotate is null || rotate.IsFrozen)
        {
            rotate = new RotateTransform();
            element.RenderTransform = rotate;
        }
        rotate.BeginAnimation(RotateTransform.AngleProperty, null);
        if (!Enabled)
        {
            rotate.Angle = 0;
            return;
        }
        rotate.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(angle, TimeSpan.FromSeconds(0.2)) { EasingFunction = Ease });
    }

    /// <summary>Le rebond de la boule : réveil, fin de minuteur.</summary>
    public static void Bounce(FrameworkElement element)
    {
        if (!Enabled)
        {
            return;
        }

        element.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        element.RenderTransform = scale;
        var jump = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.55) };
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(0.7, KeyTime.FromPercent(0.18)));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(1.18, KeyTime.FromPercent(0.55), Ease));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), Ease));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, jump);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, jump.Clone());
    }

    /// <summary>La secousse d'erreur : ±7 px en 0,5 s.</summary>
    public static void Shake(FrameworkElement element)
    {
        if (!Enabled)
        {
            return;
        }

        var translate = new TranslateTransform();
        element.RenderTransform = translate;
        var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.5) };
        double[] steps = [0, -7, 7, -5, 5, 0];
        for (int index = 0; index < steps.Length; index++)
        {
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(steps[index],
                KeyTime.FromPercent((double)index / (steps.Length - 1))));
        }
        translate.BeginAnimation(TranslateTransform.XProperty, shake);
    }

    /// <summary>
    /// Une animation par contrôle, branchée une fois pour toutes : les curseurs
    /// et les cases n'ont pas de page attitrée, un gestionnaire de classe les
    /// attrape où qu'ils apparaissent.
    /// </summary>
    public static void Install()
    {
        if (_installed)
        {
            return;
        }
        _installed = true;
        EventManager.RegisterClassHandler(typeof(Slider), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => WireSlider((Slider)sender)));
        EventManager.RegisterClassHandler(typeof(CheckBox), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => WireCheck((CheckBox)sender)));
    }

    private static bool _installed;

    /// <summary>
    /// Le curseur : la poignée grossit un peu au survol et davantage pendant
    /// qu'on la tient. Assez pour sentir qu'elle répond, pas au point de sauter
    /// sous le doigt.
    /// </summary>
    private static void WireSlider(Slider slider)
    {
        if (slider.Template?.FindName("PART_Track", slider) is not Track track || track.Thumb is null)
        {
            return;
        }

        Thumb thumb = track.Thumb;
        thumb.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        thumb.RenderTransform = scale;

        slider.MouseEnter += (_, _) => ScaleTo(scale, 1.12);
        slider.MouseLeave += (_, _) => ScaleTo(scale, thumb.IsDragging ? 1.25 : 1);
        thumb.DragStarted += (_, _) => ScaleTo(scale, 1.25);
        thumb.DragCompleted += (_, _) => ScaleTo(scale, slider.IsMouseOver ? 1.12 : 1);
    }

    /// <summary>La coche se pose d'un petit rebond au lieu d'apparaître d'un coup.</summary>
    private static void WireCheck(CheckBox box)
    {
        box.Checked += (_, _) =>
        {
            if (box.Template?.FindName("Tick", box) is FrameworkElement tick)
            {
                PopIn(tick);
            }
        };
    }

    private static void ScaleTo(ScaleTransform scale, double value)
    {
        if (!Enabled)
        {
            scale.ScaleX = scale.ScaleY = value;
            return;
        }
        var grow = new DoubleAnimation(value, TimeSpan.FromSeconds(0.14)) { EasingFunction = Ease };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow.Clone());
    }

    private static void PopIn(FrameworkElement element)
    {
        if (!Enabled)
        {
            return;
        }
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = element.RenderTransform as ScaleTransform;
        if (scale is null || scale.IsFrozen)
        {
            scale = new ScaleTransform(1, 1);
            element.RenderTransform = scale;
        }

        var grow = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.28) };
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(0.4, KeyTime.FromPercent(0)));
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromPercent(0.6), Ease));
        grow.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), Ease));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow.Clone());
    }

    /// <summary>
    /// Le squelette respire : les barres passent de 45 % à 100 % d'opacité,
    /// décalées d'une ligne à l'autre, comme une vague qui descend.
    /// </summary>
    public static void Skeleton(Panel host, bool running)
    {
        for (int index = 0; index < host.Children.Count; index++)
        {
            if (host.Children[index] is not FrameworkElement row)
            {
                continue;
            }

            row.BeginAnimation(UIElement.OpacityProperty, null);
            row.Opacity = 1;
            if (!running || !Enabled)
            {
                continue;
            }

            row.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0.45, 1, TimeSpan.FromSeconds(0.9))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromSeconds(0.12 * index),
                    EasingFunction = Ease,
                });
        }
    }

    /// <summary>
    /// La fiche se retourne : elle se réduit en largeur jusqu'à la tranche, le
    /// contenu change, puis elle se rouvre. Le changement a lieu exactement au
    /// milieu, quand on ne voit plus rien.
    /// </summary>
    public static void Flip(FrameworkElement element, Action atMiddle)
    {
        if (!Enabled)
        {
            atMiddle();
            return;
        }

        element.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        element.RenderTransform = scale;

        var shrink = new DoubleAnimation(1, 0.04, TimeSpan.FromSeconds(0.12))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        shrink.Completed += (_, _) =>
        {
            atMiddle();
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0.04, 1, TimeSpan.FromSeconds(0.2)) { EasingFunction = Ease });
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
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
