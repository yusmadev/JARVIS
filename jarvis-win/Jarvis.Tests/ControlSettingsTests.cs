using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Les permissions par classe d'action : lecture autorisée d'office, écriture
/// et destruction sur accord, et le choix de l'élève qui prime sur le défaut.
/// </summary>
public class ControlSettingsTests
{
    [Fact]
    public void Le_controle_est_coupe_par_defaut()
    {
        // Un assistant scolaire ne clique pas sur la machine sans que
        // l'élève l'ait demandé.
        Assert.False(new ControlSettings().Enabled);
    }

    [Fact]
    public void Cliquer_n_est_pas_une_lecture()
    {
        var control = new ControlSettings();

        Assert.Equal(ControlSettings.Ask, control.PermissionFor("cliquer"));
        Assert.Equal(ControlSettings.Ask, control.PermissionFor("cliquer_texte"));
    }

    [Fact]
    public void Lire_ne_demande_rien_par_defaut()
    {
        var control = new ControlSettings();

        Assert.Equal(ControlSettings.Always, control.PermissionFor("lire_fichier"));
        Assert.Equal(ControlSettings.Always, control.PermissionFor("fenetres"));
        Assert.Equal(ControlSettings.Always, control.PermissionFor("capture_ecran"));
    }

    [Fact]
    public void Ecrire_et_detruire_demandent_un_accord_par_defaut()
    {
        var control = new ControlSettings();

        Assert.Equal(ControlSettings.Ask, control.PermissionFor("ecrire_fichier"));
        Assert.Equal(ControlSettings.Ask, control.PermissionFor("taper_texte"));
        Assert.Equal(ControlSettings.Ask, control.PermissionFor("fermer_application"));
        Assert.Equal(ControlSettings.Ask, control.PermissionFor("alimenter"));
    }

    [Fact]
    public void Un_choix_explicite_prime_sur_le_defaut()
    {
        var control = new ControlSettings();
        control.Permissions["lire_fichier"] = ControlSettings.Ask;
        control.Permissions["fermer_application"] = ControlSettings.Block;

        Assert.Equal(ControlSettings.Ask, control.PermissionFor("lire_fichier"));
        Assert.Equal(ControlSettings.Block, control.PermissionFor("fermer_application"));
        // Les autres outils de la classe ne bougent pas.
        Assert.Equal(ControlSettings.Always, control.PermissionFor("fenetres"));
    }

    [Fact]
    public void Une_valeur_illisible_revient_au_defaut()
    {
        var control = new ControlSettings();
        control.Permissions["alimenter"] = "peut-etre";

        Assert.Equal(ControlSettings.Ask, control.PermissionFor("alimenter"));
    }

    [Fact]
    public void Regler_une_classe_entiere_se_voit_dans_l_interface()
    {
        var control = new ControlSettings();
        Assert.False(control.ClassIsAlways("ecriture"));

        control.SetClass("ecriture", ControlSettings.Always);

        Assert.True(control.ClassIsAlways("ecriture"));
        Assert.Equal(ControlSettings.Always, control.PermissionFor("ecrire_fichier"));
        Assert.False(control.ClassIsAlways("destructif"));
    }
}
