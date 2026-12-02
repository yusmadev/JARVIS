using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Une fiche à la fois : question, réponse, puis « compris » ou « à revoir ».
/// Le quiz oral prend les mêmes fiches, pose la question à voix haute, écoute
/// la réponse (ou la lit au clavier) et la corrige.
/// </summary>
public partial class RevisionPage : UserControl
{
    private readonly RevisionStore _store;
    private readonly Voice? _voice;
    private readonly Func<CancellationToken, Task<string?>>? _listen;
    private readonly List<RevisionCard> _due = [];
    private int _index;
    private OralQuiz? _quiz;
    private bool _feedbackShown;

    public RevisionPage(RevisionStore store, Voice? voice = null,
        Func<CancellationToken, Task<string?>>? listen = null)
    {
        InitializeComponent();
        _store = store;
        _voice = voice;
        _listen = listen;

        QuizButton.Click += (_, _) => StartQuiz();
        QuizSpeak.Click += (_, _) => SpeakQuestion();
        QuizSubmit.Click += (_, _) => OnSubmit();
        QuizSkip.Click += (_, _) => OnSkip();
        QuizNext.Click += (_, _) => ShowQuestion();
        QuizStop.Click += (_, _) => StopQuiz();
        QuizVoice.Click += async (_, _) => await AnswerByVoiceAsync();
        QuizVoice.Visibility = _listen is null ? Visibility.Collapsed : Visibility.Visible;
        QuizAnswer.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                e.Handled = true;
                OnSubmit();
            }
        };
    }

    public void Reload()
    {
        _due.Clear();
        _due.AddRange(_store.Due());
        _index = 0;
        UpdateSubtitle();
        ShowCurrent();
    }

    private void UpdateSubtitle()
    {
        Subtitle.Text = _due.Count == 0
            ? "Une fiche à la fois, à revoir après 1, 3, 7, 14 puis 30 jours."
            : $"{_due.Count} fiche{(_due.Count > 1 ? "s" : "")} à revoir aujourd'hui.";
    }

    /// <summary>Rendu de contrôle : une fiche d'exemple, sans toucher au fichier réel.</summary>
    public void PreviewSample()
    {
        _due.Clear();
        _due.Add(new RevisionCard
        {
            Question = "Pourquoi |x| est-elle continue mais pas dérivable en 0 ?",
            Answer = "La courbe ne se coupe pas en 0, mais la pente vaut -1 à gauche et +1 à "
                + "droite : il n'y a pas de tangente unique.",
            Subject = "Maths",
        });
        _index = 0;
        Subtitle.Text = "1 fiche à revoir aujourd'hui.";
        ShowCurrent();
    }

    private void ShowCurrent()
    {
        bool hasCard = _index < _due.Count;
        CardPanel.Visibility = hasCard ? Visibility.Visible : Visibility.Collapsed;
        EmptyPanel.Visibility = hasCard ? Visibility.Collapsed : Visibility.Visible;
        GradeStatus.Text = "";
        if (!hasCard)
        {
            return;
        }

        RevisionCard card = _due[_index];
        Counter.Text = $"{_index + 1} / {_due.Count}";
        Subject.Text = string.IsNullOrWhiteSpace(card.Subject) ? "Fiche" : card.Subject;
        SubjectChip.Background = SubjectPalette.Tint(card.Subject);
        Subject.Foreground = SubjectPalette.Border(card.Subject);
        Question.Text = card.Question;
        Answer.Text = card.Answer;
        AnswerBox.Visibility = Visibility.Collapsed;
        NextPanel.Visibility = Visibility.Collapsed;
        RevealButton.Visibility = Visibility.Visible;
        AgainButton.Visibility = Visibility.Collapsed;
        KnownButton.Visibility = Visibility.Collapsed;
        QuizButton.Visibility = Visibility.Visible;
        DeleteButton.Visibility = Visibility.Visible;
    }

    private RevisionCard Current => _due[_index];

    private void OnReveal(object sender, RoutedEventArgs e)
    {
        // La fiche se retourne : la question laisse la place à la réponse au
        // milieu du geste, quand la carte est réduite à sa tranche.
        Motion.Flip(CardPanel, () =>
        {
            AnswerBox.Visibility = Visibility.Visible;
            RevealButton.Visibility = Visibility.Collapsed;
            AgainButton.Visibility = Visibility.Visible;
            KnownButton.Visibility = Visibility.Visible;
            GradeStatus.Text = "";
        });
    }

    private void OnKnown(object sender, RoutedEventArgs e) => Grade(known: true);

    private void OnAgain(object sender, RoutedEventArgs e) => Grade(known: false);

    /// <summary>
    /// Retire la fiche : sans ce bouton, <see cref="RevisionStore.Remove"/> existait
    /// mais aucune commande ne l'appelait, et une fiche inutile restait à jamais.
    /// </summary>
    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_index >= _due.Count)
        {
            return;
        }
        // Supprimer une fiche ne se rattrape pas : on demande confirmation.
        if (System.Windows.MessageBox.Show("Supprimer cette fiche ? Elle ne reviendra plus.",
                "Jarvis — supprimer une fiche", MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        _store.Remove(Current);
        _due.RemoveAt(_index);
        _index = Math.Min(_index, _due.Count);
        UpdateSubtitle();
        ShowCurrent();
    }

    private void Grade(bool known)
    {
        if (_index >= _due.Count)
        {
            return;
        }
        RevisionCard card = Current;
        _store.Grade(card, known);
        int days = Math.Max(1, (card.Due.Date - DateTime.Today).Days);
        GradeStatus.Text = known
            ? $"Tu reverras cette fiche dans {days} jour{(days > 1 ? "s" : "")}."
            : "Tu reverras cette fiche demain.";
        RevealButton.Visibility = Visibility.Collapsed;
        AgainButton.Visibility = Visibility.Collapsed;
        KnownButton.Visibility = Visibility.Collapsed;
        QuizButton.Visibility = Visibility.Collapsed;
        DeleteButton.Visibility = Visibility.Collapsed;
        AnswerBox.Visibility = Visibility.Visible;
        NextPanel.Visibility = Visibility.Visible;
    }

    /// <summary>Passe à la fiche suivante après le verdict.</summary>
    private void OnNextCard(object sender, RoutedEventArgs e)
    {
        _index++;
        ShowCurrent();
    }

    private void OnQuestionChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        NewQuestionHint.Visibility = NewQuestion.Text.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

    private void OnAnswerChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        NewAnswerHint.Visibility = NewAnswer.Text.Length == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        string question = NewQuestion.Text.Trim();
        string answer = NewAnswer.Text.Trim();
        if (question.Length == 0 || answer.Length == 0)
        {
            AddStatus.Text = "Il faut une question et une réponse.";
            return;
        }

        _store.Add(question, answer);
        NewQuestion.Clear();
        NewAnswer.Clear();
        AddStatus.Text = "Fiche ajoutée, à revoir aujourd'hui.";
        Reload();
    }

    // ---- Quiz oral ------------------------------------------------------

    private void StartQuiz() => ShowQuiz(new OralQuiz(_store));

    /// <summary>
    /// Rendu de contrôle du quiz : une fiche d'exemple, dans un dossier
    /// jetable — le vrai revision.json n'est pas touché.
    /// </summary>
    internal void PreviewQuiz(string folder)
    {
        // Dossier jetable : la capture ne doit pas accumuler les fiches d'un
        // rendu à l'autre.
        string file = System.IO.Path.Combine(folder, "revision.json");
        if (System.IO.File.Exists(file))
        {
            System.IO.File.Delete(file);
        }
        RevisionStore temp = new(folder);
        temp.Add("Pourquoi |x| est-elle continue mais pas dérivable en 0 ?",
            "La courbe ne se coupe pas en 0, mais la pente vaut -1 à gauche et +1 à "
                + "droite : il n'y a pas de tangente unique.",
            "Maths");
        ShowQuiz(new OralQuiz(temp));
    }

    private void ShowQuiz(OralQuiz quiz)
    {
        _quiz = quiz;
        if (!_quiz.HasCards)
        {
            QuizStatus.Text = "Aucune fiche à réviser : ajoute une fiche ci-dessous, "
                + "ou demande une explication dans la discussion puis « Fiche ».";
            return;
        }

        CardPanel.Visibility = Visibility.Collapsed;
        EmptyPanel.Visibility = Visibility.Collapsed;
        QuizPanel.Visibility = Visibility.Visible;
        AddPanel.IsEnabled = false;
        QuizStatus.Text = _listen is null
            ? "Écris ta réponse. Pour la dire à voix haute, ajoute une clé Groq (Réglages → Clés d'API)."
            : "Réponds à voix haute ou au clavier, puis valide.";
        ShowQuestion();
    }

    private void ShowQuestion()
    {
        if (_quiz is null)
        {
            return;
        }
        if (_quiz.Finished)
        {
            ShowSummary();
            return;
        }

        RevisionCard card = _quiz.Current!;
        _feedbackShown = false;
        QuizCounter.Text = $"{_quiz.Index + 1} / {_quiz.Cards.Count}";
        QuizSubject.Text = card.Subject;
        QuizQuestion.Text = card.Question;
        QuizFeedback.Visibility = Visibility.Collapsed;
        QuizAnswer.Text = "";
        QuizAnswer.Visibility = Visibility.Visible;
        QuizSpeak.Visibility = Visibility.Visible;
        QuizVoice.Visibility = _listen is null ? Visibility.Collapsed : Visibility.Visible;
        QuizSkip.Visibility = Visibility.Visible;
        QuizSubmit.Visibility = Visibility.Visible;
        QuizSubmit.Content = "Valider";
        QuizNext.Visibility = Visibility.Collapsed;
        QuizStop.Content = "Arrêter";
        QuizAnswer.Focus();
        SpeakQuestion();
    }

    private void OnSubmit()
    {
        if (_quiz is null)
        {
            return;
        }
        if (_quiz.Finished)
        {
            ShowSummary();
            return;
        }
        if (_feedbackShown)
        {
            ShowQuestion();
            return;
        }
        string answer = QuizAnswer.Text.Trim();
        if (answer.Length == 0)
        {
            QuizStatus.Text = "Écris ta réponse, ou appuie sur « Je ne sais pas ».";
            return;
        }
        Present(_quiz.Answer(answer));
    }

    private void OnSkip()
    {
        if (_quiz is null || _quiz.Finished || _feedbackShown)
        {
            return;
        }
        Present(_quiz.Skip());
    }

    private void Present(QuizFeedback feedback)
    {
        _feedbackShown = true;
        QuizFeedback.Text = feedback.Message;
        QuizFeedback.Visibility = Visibility.Visible;
        QuizAnswer.Visibility = Visibility.Collapsed;
        QuizSpeak.Visibility = Visibility.Collapsed;
        QuizVoice.Visibility = Visibility.Collapsed;
        QuizSkip.Visibility = Visibility.Collapsed;
        QuizSubmit.Visibility = Visibility.Collapsed;
        QuizNext.Visibility = Visibility.Visible;
        QuizNext.Content = _quiz?.Finished == true ? "Voir le bilan" : "Question suivante";
        QuizStatus.Text = feedback.Known ? "Revue programmée." : "Cette fiche reviendra demain.";
        Say(feedback.Message);
    }

    private void ShowSummary()
    {
        string summary = _quiz?.Summary() ?? "";
        QuizCounter.Text = "";
        QuizSubject.Text = "";
        QuizQuestion.Text = "Quiz terminé";
        QuizFeedback.Text = summary;
        QuizFeedback.Visibility = Visibility.Visible;
        QuizAnswer.Visibility = Visibility.Collapsed;
        QuizSpeak.Visibility = Visibility.Collapsed;
        QuizVoice.Visibility = Visibility.Collapsed;
        QuizSkip.Visibility = Visibility.Collapsed;
        QuizSubmit.Visibility = Visibility.Collapsed;
        QuizNext.Visibility = Visibility.Collapsed;
        QuizStop.Content = "Fermer";
        QuizStatus.Text = "Le bilan reste affiché ; « Fermer » revient aux fiches.";
        Say(summary);
    }

    private void StopQuiz()
    {
        _quiz = null;
        _feedbackShown = false;
        QuizPanel.Visibility = Visibility.Collapsed;
        AddPanel.IsEnabled = true;
        QuizStatus.Text = "";
        Reload();
    }

    private void SpeakQuestion()
    {
        string text = _quiz?.Prompt ?? "";
        if (text.Length > 0)
        {
            Say(text);
        }
    }

    private async Task AnswerByVoiceAsync()
    {
        if (_quiz is null || _quiz.Finished || _feedbackShown || _listen is null)
        {
            return;
        }

        Button[] buttons = [QuizVoice, QuizSubmit, QuizSkip, QuizNext, QuizStop];
        foreach (Button button in buttons)
        {
            button.IsEnabled = false;
        }
        QuizStatus.Text = "Je t'écoute…";
        try
        {
            _voice?.Stop();
            string? heard = await _listen(CancellationToken.None);
            if (heard is null)
            {
                QuizStatus.Text = "La réponse à voix haute demande une clé Groq "
                    + "(Réglages → Clés d'API). Écris ta réponse.";
                return;
            }
            if (heard.Trim().Length == 0)
            {
                QuizStatus.Text = "Je n'ai rien entendu. Réessaie, ou écris la réponse.";
                return;
            }
            QuizAnswer.Text = heard.Trim();
            Present(_quiz.Answer(heard));
        }
        catch (Exception ex)
        {
            QuizStatus.Text = "Écoute impossible : " + ex.Message;
        }
        finally
        {
            foreach (Button button in buttons)
            {
                button.IsEnabled = true;
            }
        }
    }

    /// <summary>La voix ne doit jamais empêcher le quiz de fonctionner.</summary>
    private void Say(string text)
    {
        try
        {
            _voice?.Speak(text);
        }
        catch (Exception)
        {
            // Pas de sortie audio : le texte à l'écran suffit.
        }
    }
}
