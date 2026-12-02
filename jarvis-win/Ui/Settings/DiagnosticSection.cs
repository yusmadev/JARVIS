using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le rapport à coller dans un message d'aide (sans aucune clé) et le journal
/// local, seul endroit où lire ce qui a échoué chez un élève. Tout ce qui sort
/// passe par <see cref="Diagnostics.Redact"/> : ni chemin personnel, ni nom.
/// </summary>
internal sealed class DiagnosticSection(SettingsPage page, SettingsContext context)
{
    public void Bind()
    {
        // La version affichée est celle du binaire, jamais un texte figé.
        page.AboutText.Text = $"Jarvis {typeof(SettingsPage).Assembly.GetName().Version?.ToString(3)}, .NET 10, WPF. " +
                              "Le texte lu par une voix naturelle est envoyé à Microsoft le temps de la synthèse ; " +
                              "tes notes et l'historique restent sur cet ordinateur.";
        page.CopyReport.Click += (_, _) => Copy();
        page.SaveReport.Click += (_, _) => Save();
        page.OpenLog.Click += (_, _) => OpenLog();
    }

    private void Copy()
    {
        try
        {
            Clipboard.SetText(Diagnostics.Redact(Build()));
            page.ReportStatus.Text = "Rapport copié.";
        }
        catch (Exception)
        {
            page.ReportStatus.Text = "Le presse-papiers a refusé le texte.";
        }
    }

    /// <summary>
    /// Le rapport complet dans un fichier, journal compris : c'est la pièce
    /// qu'on demande d'envoyer quand un élève signale une panne.
    /// </summary>
    private void Save()
    {
        try
        {
            string text = Diagnostics.Redact(Build() + LogTail());
            string path = Diagnostics.Save(text, AppConfig.Folder);
            page.ReportStatus.Text = "Enregistré : " + path;
        }
        catch (Exception ex)
        {
            page.ReportStatus.Text = "Enregistrement impossible : " + ex.Message;
        }
    }

    /// <summary>Le rapport brut ; il n'est jamais affiché sans caviardage.</summary>
    private string Build()
    {
        var report = new StringBuilder();
        report.AppendLine($"Jarvis {typeof(SettingsPage).Assembly.GetName().Version?.ToString(3)}");
        report.AppendLine($"Système : {Environment.OSVersion.VersionString} — .NET {Environment.Version}");
        string providers = string.Join(", ", KeysSection.Providers
            .Where(provider => context.Secrets.Get(provider.Key).Length > 0)
            .Select(provider => provider.Name));
        report.AppendLine($"Fournisseur : {(providers.Length == 0 ? "aucune clé" : providers)}");
        string school = string.IsNullOrWhiteSpace(context.Config.Ent.SchoolName)
            ? ""
            : " (" + context.Config.Ent.SchoolName + ")";
        report.AppendLine($"ENT : {(context.Ent.Connected ? "connecté" : "non connecté")}{school}");
        string engine = context.Config.Voice.Engine switch
        {
            VoiceEngines.ElevenLabs => "ElevenLabs",
            VoiceEngines.Kokoro => "Kokoro (hors ligne)",
            VoiceEngines.Neural => "voix naturelles (Edge)",
            _ => "Windows",
        };
        string voice = SystemVoices.Pick(context.Config.Voice.VoiceName)?.Label ?? "aucune voix installée";
        report.AppendLine($"Voix : {(context.Config.Voice.Enabled ? "activée" : "désactivée")}, {engine}, {voice}");
        string moodle = string.IsNullOrWhiteSpace(context.Config.Moodle.Url)
            ? "non réglé"
            : context.Config.Moodle.Url +
              (context.Secrets.Get(MoodleClient.TokenSecret).Length > 0 ? " (jeton présent)" : " (sans jeton)");
        report.AppendLine($"Moodle : {moodle}");
        report.AppendLine($"Mot d'activation : {(context.Config.Wake.Enabled ? "activé" : "désactivé")}, " +
                          $"module {(WakeWord.Installed ? "installé" : "absent")}");
        report.AppendLine("Données : " + AppConfig.Folder);
        // Le chemin seulement : les arguments des outils peuvent contenir des
        // chemins et du texte tapé, et ce rapport se colle dans un message public.
        report.AppendLine("Actions des outils : " + Path.Combine(AppConfig.Folder, "actions.jsonl") +
                          " (à relire avant de le partager)");
        report.Append(LastEntError());
        return report.ToString();
    }

    /// <summary>Les 40 dernières lignes du journal, ajoutées au fichier seulement.</summary>
    private static string LogTail()
    {
        try
        {
            if (!File.Exists(Log.Path))
            {
                return "";
            }
            string[] lines = File.ReadAllLines(Log.Path);
            if (lines.Length == 0)
            {
                return "";
            }
            return Environment.NewLine + "Journal (40 dernières lignes) :" + Environment.NewLine +
                   string.Join(Environment.NewLine, lines.TakeLast(40));
        }
        catch (IOException)
        {
            return Environment.NewLine + "Journal : illisible.";
        }
    }

    /// <summary>Ce que l'ENT a répondu lors du dernier échec de connexion.</summary>
    private static string LastEntError()
    {
        string file = Path.Combine(AppConfig.Folder, "ent-error.txt");
        if (!File.Exists(file))
        {
            return "";
        }
        string text;
        try
        {
            text = File.ReadAllText(file).Trim();
        }
        catch (IOException)
        {
            text = "(illisible)";
        }
        return "Dernière erreur ENT :" + Environment.NewLine +
               (text.Length <= 600 ? text : text[..597] + "…") + Environment.NewLine;
    }

    private void OpenLog()
    {
        try
        {
            // Le fichier n'existe qu'après la première panne ou le premier démarrage.
            if (!File.Exists(Log.Path))
            {
                Log.Write("journal ouvert depuis les réglages");
            }
            Process.Start(new ProcessStartInfo(Log.Path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            page.ReportStatus.Text = "Journal indisponible : " + ex.Message;
        }
    }
}
