namespace Jarvis.Core;

/// <summary>
/// Les refus qui méritent leur propre explication. Le plus fréquent — de loin —
/// est le quota gratuit d'OpenRouter : au bout de 50 questions dans la journée,
/// le fournisseur répond 429 avec un message anglais que l'élève ne peut pas
/// interpréter. Sans traduction, il lit « HTTP 429 {"error":…} » et croit que
/// Jarvis est cassé.
/// </summary>
public static class LlmErrors
{
    /// <summary>
    /// Le texte exact renvoyé par OpenRouter quand le quota gratuit du jour est
    /// épuisé : « Rate limit exceeded: free-models-per-day. Add 10 credits to
    /// unlock 1000 free model requests per day ». La variante sans le tiret
    /// existe selon la version de l'API, d'où les deux tests.
    /// </summary>
    public static bool IsFreeDailyLimit(string message) =>
        message.Contains("free-models-per-day", StringComparison.OrdinalIgnoreCase) ||
        (message.Contains("rate limit exceeded", StringComparison.OrdinalIgnoreCase) &&
         message.Contains("free model", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Ce que lit l'élève. Trois choses, dans cet ordre : ce qui s'est passé,
    /// quand ça repart tout seul, et le seul geste qui débloque plus de questions
    /// — un achat unique de 10 $, pas un abonnement.
    /// </summary>
    public const string OpenRouterDailyLimit =
        "Tes 50 questions gratuites d'OpenRouter sont épuisées pour aujourd'hui.\n\n" +
        "Ça repart tout seul demain matin, vers 9 h : tu n'as rien à faire en attendant.\n\n" +
        "Si tu veux 1 000 questions par jour tout de suite, va sur openrouter.ai → " +
        "Settings → Credits et ajoute 10 $ une seule fois. C'est un achat unique, " +
        "pas un abonnement.\n\n" +
        "Autre solution sans quota : Réglages → Clés → « Installer le modèle local ».";

    /// <summary>
    /// Le temps restant avant que le quota se recharge. OpenRouter remet les
    /// compteurs à zéro à minuit heure du Pacifique, soit vers 9 h en France
    /// (8 h en hiver). Mettre le fournisseur en quarantaine jusque-là évite de
    /// retenter à chaque message et de faire attendre l'élève pour rien.
    /// </summary>
    public static TimeSpan UntilPacificMidnight()
    {
        try
        {
            TimeZoneInfo pacific = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
            DateTimeOffset now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, pacific);
            TimeSpan wait = now.Date.AddDays(1) - now;
            return wait > TimeSpan.Zero ? wait : TimeSpan.FromHours(6);
        }
        catch (TimeZoneNotFoundException)
        {
            // Fuseau absent (machine inhabituelle) : six heures est une
            // approximation honnête, jamais un blocage définitif.
            return TimeSpan.FromHours(6);
        }
        catch (InvalidTimeZoneException)
        {
            return TimeSpan.FromHours(6);
        }
    }
}
