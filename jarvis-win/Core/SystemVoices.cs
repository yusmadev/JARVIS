using System.IO;
using System.Security;
using Windows.Media.SpeechSynthesis;

namespace Jarvis.Core;

/// <summary>Une voix française du système, telle que Windows la déclare.</summary>
public sealed record SystemVoice(string Id, string Label, string Gender)
{
    public override string ToString() => Label;

    public string Note => Gender.Length > 0
        ? $"Voix {Gender.ToLowerInvariant()} de Windows, lue sur cet ordinateur."
        : "Voix de Windows, lue sur cet ordinateur.";
}

/// <summary>
/// Les voix « modernes » de Windows 10/11 (celles de la synthèse WinRT, par
/// exemple Julie et Paul) : bien plus naturelles que les voix SAPI historiques,
/// déjà présentes, sans téléchargement ni clé d'API.
/// </summary>
public static class SystemVoices
{
    public static IReadOnlyList<SystemVoice> Installed()
    {
        try
        {
            return SpeechSynthesizer.AllVoices
                .Where(voice => voice.Language.StartsWith("fr", StringComparison.OrdinalIgnoreCase))
                .Select(voice => new SystemVoice(
                    voice.Id,
                    voice.DisplayName,
                    voice.Gender == VoiceGender.Female ? "féminine"
                        : voice.Gender == VoiceGender.Male ? "masculine" : ""))
                .ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>La voix demandée, sinon la plus agréable disponible (Julie, puis Paul).</summary>
    public static SystemVoice? Pick(string id)
    {
        IReadOnlyList<SystemVoice> voices = Installed();
        if (voices.Count == 0)
        {
            return null;
        }
        if (id.Length > 0)
        {
            SystemVoice? chosen = voices.FirstOrDefault(voice =>
                string.Equals(voice.Id, id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(voice.Label, id, StringComparison.OrdinalIgnoreCase));
            if (chosen is not null)
            {
                return chosen;
            }
        }
        return voices.FirstOrDefault(voice => voice.Label.Contains("Julie", StringComparison.OrdinalIgnoreCase))
            ?? voices.FirstOrDefault(voice => voice.Label.Contains("Paul", StringComparison.OrdinalIgnoreCase))
            ?? voices[0];
    }

    /// <summary>Synthétise un texte en WAV. Le débit suit le réglage de Jarvis (-4 à 4).</summary>
    public static async Task<byte[]> RenderAsync(string text, string voiceId, int rate,
        CancellationToken token = default)
    {
        using var synth = new SpeechSynthesizer();
        SystemVoice? voice = Pick(voiceId);
        if (voice is not null)
        {
            VoiceInformation? native = SpeechSynthesizer.AllVoices
                .FirstOrDefault(item => string.Equals(item.Id, voice.Id, StringComparison.OrdinalIgnoreCase));
            if (native is not null)
            {
                synth.Voice = native;
            }
        }

        int percent = Math.Clamp(rate, -4, 4) * 8;
        string prosody = percent == 0 ? "0%" : percent > 0 ? $"+{percent}%" : $"{percent}%";
        string ssml = "<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='fr-FR'>" +
                      $"<prosody rate='{prosody}'>" + SecurityElement.Escape(text) +
                      "</prosody></speak>";

        SpeechSynthesisStream stream = await synth.SynthesizeSsmlToStreamAsync(ssml);
        using var memory = new MemoryStream();
        using Stream source = stream.AsStreamForRead();
        await source.CopyToAsync(memory, token);
        return memory.ToArray();
    }
}
