using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Jarvis.Core;

namespace Jarvis.Ui;

public partial class ChatPage : UserControl
{
    private readonly ChatService _chat;
    private readonly Action _micToggle;
    private readonly Action? _openSettings;
    private readonly RevisionStore _revision;
    private readonly ICollectionView _view;
    private ChatMessage? _pinned;
    private bool _busy;
    private bool _sendReady;
    private bool _stick = true;
    private DispatcherTimer? _statusTimer;
    // Le raisonnement de la réponse en cours, et la réponse qui porte sa carte
    // dès son premier mot : chaque réponse garde la sienne, ouverte ou repliée.
    private ThinkingState? _thinking;
    private ChatMessage? _thinkingReply;
    private DispatcherTimer? _thinkClock;

    public ChatPage(ChatService chat, Action micToggle, RevisionStore revision,
        Action? openSettings = null)
    {
        InitializeComponent();
        _chat = chat;
        _micToggle = micToggle;
        _openSettings = openSettings;
        _revision = revision;
        _view = CollectionViewSource.GetDefaultView(chat.Messages);
        DataContext = chat;
        _chat.Messages.CollectionChanged += OnMessagesChanged;
        _chat.BusyChanged += busy => Dispatcher.Invoke(() => SetBusy(busy));
        _chat.KeyMissing += () => Dispatcher.Invoke(ShowNoKey);
        // Le raisonnement et les outils arrivent pendant que Jarvis travaille :
        // l'élève voit ce qu'il fait au lieu d'attendre devant trois points.
        _chat.ThinkingStarted += () => Dispatcher.Invoke(BeginThinking);
        _chat.ThinkingChanged += delta => Dispatcher.Invoke(() => AppendThinking(delta));
        _chat.StepChanged += step => Dispatcher.Invoke(() => AppendStep(step));
        MicButton.Click += (_, _) => _micToggle();

        Input.TextChanged += (_, _) =>
        {
            Placeholder.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateSend();
        };
        // On ne recolle en bas que si l'élève y était déjà : sinon, lire un
        // message plus haut devenait impossible, chaque phrase le ramenait.
        Scroll.ScrollChanged += (_, _) =>
            _stick = Scroll.ScrollableHeight - Scroll.VerticalOffset < 48;

        // Le curseur est dans la saisie dès l'arrivée : aucun bouton ne prend
        // le focus (et son anneau) au simple chargement de la page.
        Loaded += (_, _) => FocusInput();
        UpdateEmpty();
    }

    public void FocusInput()
    {
        Input.Focus();
        Keyboard.Focus(Input);
    }

    /// <summary>Ctrl+F : le curseur va dans la recherche du fil.</summary>
    public void FocusSearch()
    {
        if (SearchBar.Visibility != Visibility.Visible)
        {
            return;
        }
        Search.Focus();
        Keyboard.Focus(Search);
    }

    public async Task SendAsync(string text, bool speak = true)
    {
        if (string.IsNullOrWhiteSpace(text) || _chat.IsBusy)
        {
            return;
        }
        Input.Clear();
        await _chat.SendAsync(text, speak);
    }

    public string ProviderLabel() => _chat.ProviderLabel;

    public bool HasProvider() => _chat.HasProvider;

    public void NotifyMic(bool listening)
    {
        MicGlyph.Visibility = listening ? Visibility.Collapsed : Visibility.Visible;
        MicBars.Visibility = listening ? Visibility.Visible : Visibility.Collapsed;
        Input.Tag = listening ? "live" : null;
        Motion.MicRing(MicButton, listening);
        Motion.Equalizer(MicBars, listening);
        Motion.ListeningHalo(Input.Template?.FindName("Halo", Input) as FrameworkElement, listening);
        // C'est un appui, pas un maintien : l'ancien texte faisait relâcher la
        // touche en croyant arrêter, puis appuyer une deuxième fois.
        Subtitle.Text = listening
            ? "J'écoute… parle, puis appuie encore sur Ctrl + Alt + Espace pour envoyer."
            : "Pose une question, ou appuie sur Ctrl + Alt + Espace pour parler.";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UpdateSend();
        Status.Foreground = (Brush)FindResource("Muted");
        Status.Text = busy ? "réfléchit…" : "";
        Typing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        StopButton.IsEnabled = busy;
        Motion.Typing(TypingDots, busy);
        if (busy)
        {
            // Un compteur honnête : l'élève voit le temps qui passe, plutôt
            // que de se demander si l'application est bloquée.
            _thinkClock ??= CreateThinkClock();
            _thinkClock.Start();
        }
        else
        {
            _thinkClock?.Stop();
            // La carte reste au-dessus de la réponse, repliée sous son
            // en-tête : un clic la rouvre après coup.
            CollapseThinking();
        }
    }

    private DispatcherTimer CreateThinkClock()
    {
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clock.Tick += (_, _) =>
        {
            if (!_busy)
            {
                clock.Stop();
                return;
            }
            _thinking?.Tick();
        };
        return clock;
    }

    /// <summary>Une réponse neuve : elle a sa propre carte de réflexion.</summary>
    private void BeginThinking()
    {
        // Rien n'est repris à la réponse précédente : sa carte reste chez
        // elle, repliée, avec son raisonnement et ses étapes.
        _thinking = new ThinkingState();
        _thinkingReply = null;
        ThinkDockCard.Content = _thinking;
    }

    /// <summary>Un morceau de raisonnement : il s'écrit au fil de l'eau.</summary>
    private void AppendThinking(string delta)
    {
        if (_thinking is null)
        {
            return;
        }
        _thinking.Append(delta);
        HandOverThinking();
    }

    /// <summary>Une étape d'outil : elle s'ajoute sous la réflexion.</summary>
    private void AppendStep(string step)
    {
        if (_thinking is null || string.IsNullOrWhiteSpace(step))
        {
            return;
        }
        _thinking.AddStep(step.Trim());
        HandOverThinking();
    }

    /// <summary>
    /// La réponse a son premier message : le raisonnement passe chez elle, dans
    /// sa carte au-dessus du texte. C'est une propriété de données du message
    /// et non un élément déplacé : rien à retrouver plus tard, et le filtre du
    /// fil garde la carte telle quelle.
    /// </summary>
    private void HandOverThinking()
    {
        // Le dernier message du fil, pas la dernière ligne affichée : une
        // recherche en cours ne donne pas la carte d'une autre réponse.
        if (_thinking is null || _thinkingReply is not null || _chat.Messages.Count == 0 ||
            _chat.Messages[^1] is not ChatMessage reply || reply.Role != "assistant")
        {
            return;
        }
        _thinkingReply = reply;
        reply.Thinking = _thinking;
        // La carte ne reste pas en double au bas du fil.
        ThinkDockCard.Content = null;
    }

    /// <summary>
    /// Le panneau de réflexion avec un exemple, pour la capture de contrôle :
    /// il emprunte le même chemin d'affichage que le direct.
    /// </summary>
    internal void PreviewThinking()
    {
        // La capture montre la scène réelle : une question, la réflexion, puis
        // la réponse — la carte se range au-dessus du texte, pas sous le fil.
        _chat.Messages.Add(new ChatMessage("user", "Explique-moi la photosynthèse simplement."));
        _chat.Messages.Add(new ChatMessage("assistant",
            "La photosynthèse permet à la plante de fabriquer son alimentation à partir " +
            "de lumière, d'eau et de dioxyde de carbone. La chlorophylle capte la lumière, " +
            "puis la plante fabrique du glucose et libère de l'oxygène."));
        SetBusy(true);
        BeginThinking();
        AppendThinking("L'élève demande une explication de cours sur la photosynthèse. " +
                       "Aucune donnée de l'école n'est nécessaire : je réponds en deux " +
                       "phrases, sans appeler l'ENT ni Moodle. ");
        AppendStep("notion → lumière + eau + dioxyde de carbone → glucose + oxygène");
    }

    /// <summary>Un clic sur l'en-tête replie ou déplie le raisonnement.</summary>
    private void OnThinkingToggle(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ThinkingState state })
        {
            return;
        }
        state.Toggle();
        if (!state.Expanded || sender is not FrameworkElement card ||
            card.FindName("ThinkingScroll") is not ScrollViewer view)
        {
            return;
        }
        // La mise en page mesure le raisonnement à la prochaine image : on
        // défile alors jusqu'à la fin, là où la réponse se prépare.
        view.Dispatcher.BeginInvoke(new Action(view.ScrollToEnd), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// La réponse est finie : la carte reste dans le fil, repliée sous son
    /// en-tête. L'en-tête devient « Déplier le raisonnement » et le clic
    /// rouvre le raisonnement et les outils.
    /// </summary>
    private void CollapseThinking()
    {
        if (_thinking is null)
        {
            return;
        }
        // Rien n'est arrivé : une carte vide n'a pas sa place au bas du fil.
        if (!_thinking.Visible)
        {
            ThinkDockCard.Content = null;
            _thinking = null;
            return;
        }
        // Une réponse en erreur n'a pas eu de premier mot : la carte prend sa
        // place au-dessus de ce message plutôt que de rester sous le fil.
        HandOverThinking();
        _thinking.Finish();
        if (_thinkingReply is null)
        {
            // La réponse a été retirée (Stop sur une réponse vide) : sa carte
            // part avec elle, au lieu de rester seule sous le fil.
            ThinkDockCard.Content = null;
        }
        _thinking = null;
    }

    // Le bouton reste gris tant que le champ est vide ou qu'une réponse arrive.
    private void UpdateSend()
    {
        bool ready = !_busy && Input.Text.Trim().Length > 0;
        SendButton.IsEnabled = ready;
        if (ready && !_sendReady)
        {
            Motion.Pop(SendButton);
        }
        _sendReady = ready;
    }

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateEmpty();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_stick)
            {
                Scroll.ScrollToEnd();
            }
            List.UpdateLayout();
            if (List.Items.Count > 0 &&
                List.ItemContainerGenerator.ContainerFromIndex(List.Items.Count - 1) is FrameworkElement row)
            {
                Motion.MessageIn(row);
            }
            // Le premier mot de la réponse arrive : la carte de réflexion
            // monte au-dessus du texte au lieu de rester sous le fil.
            HandOverThinking();
        }));
    }

    private void UpdateEmpty()
    {
        bool empty = _chat.Messages.Count == 0;
        Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        // La recherche ne s'affiche que s'il y a quelque chose à chercher.
        SearchBar.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>« Aucune clé d'API » : la barre reste visible jusqu'aux réglages.</summary>
    private void ShowNoKey() => NoKeyBar.Visibility = Visibility.Visible;

    private void OnOpenKeys(object sender, RoutedEventArgs e)
    {
        NoKeyBar.Visibility = Visibility.Collapsed;
        _openSettings?.Invoke();
    }

    private void OnStopClick(object sender, RoutedEventArgs e) => _chat.Stop();

    /// <summary>Nouvelle discussion : le fil de la veille est effacé, disque compris.</summary>
    private void OnNewChat(object sender, RoutedEventArgs e)
    {
        if (_chat.IsBusy)
        {
            FlashStatus("Attends la fin de la réponse, ou appuie sur Stop.", alert: true);
            return;
        }
        Search.Clear();
        // La carte quitte la réponse effacée avant que le fil ne disparaisse.
        _thinking = null;
        _thinkingReply = null;
        ThinkDockCard.Content = null;
        _chat.Reset();
        // La discussion neuve ne garde pas la réflexion de la précédente.
        BeginThinking();
        Input.Clear();
        UpdateEmpty();
        FocusInput();
    }

    /// <summary>« Voir plus » : la réponse repliée s'affiche entière.</summary>
    private void OnShowMoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button more || more.Parent is not Panel panel)
        {
            return;
        }
        foreach (UIElement child in panel.Children)
        {
            if (child is Border { Name: "BodyClip" } body)
            {
                body.MaxHeight = double.PositiveInfinity;
            }
        }
        more.Visibility = Visibility.Collapsed;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatMessage message })
        {
            return;
        }
        try
        {
            Clipboard.SetText(message.Text);
            FlashStatus("Réponse copiée.");
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            // Un autre programme tient le presse-papiers quelques millisecondes.
            FlashStatus("Le presse-papiers est occupé, réessaie.", alert: true);
        }
    }

    // Message tapé : la réponse reste écrite, sans dictée.
    private async void OnSendClick(object sender, RoutedEventArgs e)
    {
        Motion.Send(SendGlyph, SendButton);
        await SendAsync(Input.Text, speak: false);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        string needle = Search.Text.Trim();
        // La recherche ignore la syntaxe Markdown : chercher « oxygène » trouve
        // **oxygène**, et « titre » ne dépend pas des dièses. Le texte nettoyé
        // est gardé par le message, donc la frappe ne le recalcule pas.
        _view.Filter = string.IsNullOrEmpty(needle)
            ? null
            : item => item is ChatMessage message &&
                      message.SearchText.Contains(needle, StringComparison.OrdinalIgnoreCase);
        if (needle.Length == 0)
        {
            Dispatcher.BeginInvoke(new Action(() => Scroll.ScrollToEnd()));
        }
    }

    private void OnPinClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ChatMessage message })
        {
            _pinned = message;
            string preview = TextClean.Plain(message.Text).Replace('\n', ' ');
            PinnedText.Text = preview.Length <= 150 ? preview : preview[..147] + "…";
            PinnedBar.Visibility = Visibility.Visible;
        }
    }

    private void OnUnpin(object sender, RoutedEventArgs e)
    {
        _pinned = null;
        PinnedBar.Visibility = Visibility.Collapsed;
    }

    /// <summary>« Fiche » : la question précédente et cette réponse deviennent une fiche.</summary>
    private void OnCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ChatMessage reply })
        {
            return;
        }

        int index = _chat.Messages.IndexOf(reply);
        ChatMessage? question = index > 0 && _chat.Messages[index - 1].Role == "user"
            ? _chat.Messages[index - 1]
            : null;
        if (question is null)
        {
            FlashStatus("Pas de question à associer.");
            return;
        }

        // La fiche s'affiche en texte simple : on y range la version lisible,
        // pas les astérisques et les titres Markdown.
        _revision.Add(question.Text, TextClean.Plain(reply.Text));
        FlashStatus("Fiche ajoutée à la révision.");
    }

    private void FlashStatus(string text, bool alert = false)
    {
        if (_busy)
        {
            return;
        }
        Status.Foreground = (Brush)FindResource(alert ? "Alert" : "Muted");
        Status.Text = text;
        _statusTimer?.Stop();
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer?.Stop();
            if (!_busy)
            {
                Status.Text = "";
            }
        };
        _statusTimer.Start();
    }

    /// <summary>Une suggestion de l'écran vide : elle part comme une question tapée.</summary>
    private async void OnSuggestionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string text })
        {
            await SendAsync(text, speak: false);
        }
    }

    private async void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            await SendAsync(Input.Text, speak: false);
        }
    }

}
