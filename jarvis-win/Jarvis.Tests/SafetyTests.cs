using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// La politique de sûreté se teste sans souris ni écran : c'est tout l'intérêt
/// de l'avoir sortie des outils.
/// </summary>
public class SafetyTests
{
    [Theory]
    [InlineData("chrome", "ENT — Google Chrome")]
    [InlineData("msedge", "Moodle")]
    [InlineData("firefox", "Mon bureau numérique")]
    public void Un_navigateur_demande_confirmation(string process, string title)
    {
        SafetyVerdict verdict = Safety.ForWindow(process, title);

        Assert.Equal(SafetyDecision.Confirm, verdict.Decision);
        Assert.Contains("ENT", verdict.Reason);
    }

    [Theory]
    [InlineData("1password")]
    [InlineData("keepass")]
    [InlineData("bitwarden")]
    [InlineData("consent")]
    [InlineData("cmd")]
    [InlineData("powershell")]
    [InlineData("regedit")]
    public void Un_programme_protege_est_refuse(string process)
    {
        Assert.Equal(SafetyDecision.Deny, Safety.ForWindow(process, "fenêtre").Decision);
    }

    [Fact]
    public void Jarvis_ne_se_pilote_pas_lui_meme()
    {
        SafetyVerdict verdict = Safety.ForWindow("Jarvis.exe", "Jarvis");

        Assert.True(verdict.Refused);
        Assert.Contains("propre fenêtre", verdict.Reason);
    }

    [Fact]
    public void Un_bloc_notes_reste_autorise()
    {
        Assert.Equal(SafetyDecision.Allow, Safety.ForWindow("notepad", "devoir.txt").Decision);
    }

    [Theory]
    [InlineData(@"C:\Users\marie\.ssh\id_rsa")]
    [InlineData(@"C:\Users\marie\.ssh\id_ed25519.pub")]
    [InlineData(@"C:\Users\marie\Documents\.env")]
    [InlineData(@"C:\Users\marie\secrets.dat")]
    public void Une_cle_ne_se_lit_pas(string path)
    {
        SafetyVerdict verdict = Safety.ForPath(path);

        Assert.True(verdict.Refused);
        Assert.Contains("clés", verdict.Reason);
    }

    [Fact]
    public void Un_cours_ordinaire_se_lit()
    {
        Assert.Equal(SafetyDecision.Allow,
            Safety.ForPath(@"C:\Users\marie\Documents\histoire\cours.txt").Decision);
    }

    [Theory]
    [InlineData("diskpart")]
    [InlineData("format c: /q")]
    [InlineData("del /f /s /q C:\\")]
    public void Une_commande_destructrice_est_refusee(string command)
    {
        Assert.True(Safety.ForCommand(command).Refused);
    }

    [Theory]
    [InlineData("dir")]
    [InlineData("ipconfig")]
    [InlineData("tree /f Documents")]
    public void Une_commande_ordinaire_passe(string command)
    {
        Assert.Equal(SafetyDecision.Allow, Safety.ForCommand(command).Decision);
    }

    [Fact]
    public void Un_executable_demande_avant_de_s_ouvrir()
    {
        Assert.Equal(SafetyDecision.Confirm,
            Safety.ForOpen(@"C:\Users\marie\Downloads\setup.exe").Decision);
    }

    [Fact]
    public void Un_document_s_ouvre_sans_question()
    {
        Assert.Equal(SafetyDecision.Allow,
            Safety.ForOpen(@"C:\Users\marie\Documents\DM.pdf").Decision);
    }
}
