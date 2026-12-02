namespace Jarvis.Core;

/// <summary>
/// Ce que le modèle doit savoir du moment : la date, l'heure et le fuseau.
/// Le prompt ne donnait que le jour ; « qu'est-ce que j'ai maintenant ? » était
/// donc répondue avec le premier cours de la matinée, même à 17 h.
/// </summary>
public static class LiveState
{
    /// <summary>La phrase injectée dans le prompt système.</summary>
    public static string NowLine() => NowLine(DateTime.Now, TimeZoneInfo.Local);

    /// <summary>La même phrase, avec une horloge et un fuseau donnés (test).</summary>
    public static string NowLine(DateTime now, TimeZoneInfo zone)
    {
        TimeSpan offset = zone.GetUtcOffset(now);
        string sign = offset < TimeSpan.Zero ? "−" : "+";
        string utc = $"UTC{sign}{offset.Duration():hh\\:mm}";
        string moment = now.TimeOfDay switch
        {
            { TotalHours: < 6 } => " (nuit)",
            { TotalHours: < 12 } => " (matin)",
            { TotalHours: < 14 } => " (midi)",
            { TotalHours: < 18 } => " (après-midi)",
            _ => " (soirée)",
        };
        return $"Nous sommes le {now:d MMMM yyyy}, il est {now:HH:mm}{moment}, fuseau {utc}.";
    }
}
