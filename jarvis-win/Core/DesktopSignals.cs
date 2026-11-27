namespace Jarvis.Core;

/// <summary>Ce que Jarvis est en train de faire sur le bureau.</summary>
public enum DesktopActivity
{
    Screen,
    Mouse,
    Typing,
}

/// <summary>
/// Les actions réelles de Jarvis sur l'ordinateur, émises au moment où elles se
/// produisent : l'aura et la souris bleue s'allument sur ces signaux, donc
/// seulement quand quelque chose se passe vraiment.
/// </summary>
public static class DesktopSignals
{
    /// <summary>Jarvis regarde l'écran, déplace la souris ou tape.</summary>
    public static event Action<DesktopActivity>? Began;

    /// <summary>Un clic, en pixels écran, pour l'onde bleue.</summary>
    public static event Action<int, int>? Clicked;

    public static void Look() => Began?.Invoke(DesktopActivity.Screen);

    public static void Act() => Began?.Invoke(DesktopActivity.Mouse);

    public static void Type() => Began?.Invoke(DesktopActivity.Typing);

    public static void Click(int x, int y) => Clicked?.Invoke(x, y);
}
