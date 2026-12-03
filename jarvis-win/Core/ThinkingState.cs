using System.ComponentModel;

namespace Jarvis.Core;

/// <summary>
/// Le raisonnement d'une réponse, gardé avec elle : le texte reçu au fil de
/// l'eau, les outils appelés, et si sa carte est ouverte ou repliée. Une carte
/// par réponse, donc replier celle d'hier laisse intacte celle d'aujourd'hui.
/// Ce n'est pas un contenu de discussion : comme la trace des outils, il
/// disparaît au redémarrage.
/// </summary>
public sealed class ThinkingState : INotifyPropertyChanged
{
    // Un modèle bavard ne doit pas faire grossir la carte sans fin : on garde
    // la fin du raisonnement, celle qui explique la réponse.
    private const int MaxReasoning = 4000;
    // Les dernières étapes suffisent : au-delà, la carte masquerait le fil.
    private const int MaxSteps = 12;

    private string _reasoning = "";
    private string _steps = "";
    private bool _visible;
    private bool _expanded = true;
    private bool _finished;
    private int _seconds;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Un raisonnement ou un outil est arrivé : la carte s'affiche.</summary>
    public bool Visible => _visible;

    public bool Expanded => _expanded;

    public bool ReasoningShown => _expanded && _reasoning.TrimStart().Length > 0;

    public bool StepsShown => _expanded && _steps.Length > 0;

    /// <summary>« Réflexion… 4 s » pendant l'attente, « Réflexion · 4 s » après.</summary>
    public string Title =>
        _finished || !_expanded
            ? (_seconds > 0 ? "Réflexion · " + _seconds + " s" : "Réflexion")
            : (_seconds > 0 ? "Réflexion… " + _seconds + " s" : "Réflexion…");

    public string Chevron => _expanded ? "\uE70E" : "\uE70D";

    public string HeaderName => _expanded ? "Replier le raisonnement" : "Déplier le raisonnement";

    public string Reasoning => _reasoning.TrimStart();

    public string Steps => _steps;

    /// <summary>Un morceau de raisonnement : il s'écrit au fil de l'eau.</summary>
    public void Append(string delta)
    {
        if (delta.Length == 0)
        {
            return;
        }
        _reasoning += delta;
        if (_reasoning.Length > MaxReasoning)
        {
            _reasoning = _reasoning[(_reasoning.Length - MaxReasoning)..];
        }
        Show();
        Raise(nameof(Reasoning), nameof(ReasoningShown));
    }

    /// <summary>Une étape d'outil : elle s'ajoute sous la réflexion.</summary>
    public void AddStep(string step)
    {
        string line = "• " + step;
        _steps = _steps.Length == 0 ? line : _steps + "\n" + line;
        string[] lines = _steps.Split('\n');
        if (lines.Length > MaxSteps)
        {
            _steps = string.Join("\n", lines[^MaxSteps..]);
        }
        Show();
        Raise(nameof(Steps), nameof(StepsShown));
    }

    /// <summary>La seconde qui passe : l'en-tête dit le temps d'attente.</summary>
    public void Tick()
    {
        if (_finished)
        {
            return;
        }
        _seconds++;
        Raise(nameof(Title));
    }

    /// <summary>La réponse est finie : la carte se replie sur son en-tête.</summary>
    public void Finish()
    {
        if (_finished)
        {
            return;
        }
        _finished = true;
        _expanded = false;
        Raise(nameof(Expanded), nameof(Title), nameof(Chevron), nameof(HeaderName),
            nameof(ReasoningShown), nameof(StepsShown));
    }

    /// <summary>Un clic sur l'en-tête : la carte s'ouvre ou se replie.</summary>
    public void Toggle()
    {
        _expanded = !_expanded;
        Raise(nameof(Expanded), nameof(Title), nameof(Chevron), nameof(HeaderName),
            nameof(ReasoningShown), nameof(StepsShown));
    }

    private void Show()
    {
        if (_visible)
        {
            return;
        }
        _visible = true;
        Raise(nameof(Visible));
    }

    private void Raise(params string[] names)
    {
        foreach (string name in names)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
