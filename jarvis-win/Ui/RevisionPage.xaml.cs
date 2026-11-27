using System.Windows;
using System.Windows.Controls;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>Une fiche à la fois : question, réponse, puis « compris » ou « à revoir ».</summary>
public partial class RevisionPage : UserControl
{
    private readonly RevisionStore _store;
    private readonly List<RevisionCard> _due = [];
    private int _index;

    public RevisionPage(RevisionStore store)
    {
        InitializeComponent();
        _store = store;
    }

    public void Reload()
    {
        _due.Clear();
        _due.AddRange(_store.Due());
        _index = 0;
        Subtitle.Text = _due.Count == 0
            ? "Les fiches reviennent à J+1, J+3, J+7, J+14, puis J+30."
            : $"{_due.Count} fiche{(_due.Count > 1 ? "s" : "")} à revoir aujourd'hui. "
              + "Les fiches reviennent ensuite à J+1, J+3, J+7, J+14, puis J+30.";
        ShowCurrent();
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
        Subtitle.Text = "1 fiche à revoir aujourd'hui. Les fiches reviennent ensuite à J+1, "
            + "J+3, J+7, J+14, puis J+30.";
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
        Subject.Text = card.Subject;
        Question.Text = card.Question;
        Answer.Text = card.Answer;
        AnswerBox.Visibility = Visibility.Collapsed;
        RevealButton.Visibility = Visibility.Visible;
        AgainButton.Visibility = Visibility.Collapsed;
        KnownButton.Visibility = Visibility.Collapsed;
    }

    private RevisionCard Current => _due[_index];

    private void OnReveal(object sender, RoutedEventArgs e)
    {
        AnswerBox.Visibility = Visibility.Visible;
        RevealButton.Visibility = Visibility.Collapsed;
        AgainButton.Visibility = Visibility.Visible;
        KnownButton.Visibility = Visibility.Visible;
        GradeStatus.Text = "";
    }

    private void OnKnown(object sender, RoutedEventArgs e) => Grade(known: true);

    private void OnAgain(object sender, RoutedEventArgs e) => Grade(known: false);

    private void Grade(bool known)
    {
        if (_index >= _due.Count)
        {
            return;
        }
        RevisionCard card = Current;
        _store.Grade(card, known);
        GradeStatus.Text = known ? "Revue programmée." : "Elle reviendra demain.";
        _index++;
        // La confirmation reste lisible un instant avant la fiche suivante.
        var next = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(600),
        };
        next.Tick += (_, _) =>
        {
            next.Stop();
            ShowCurrent();
        };
        next.Start();
    }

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
}
