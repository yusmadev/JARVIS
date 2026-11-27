using System.Text.Json;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le schéma des outils est lu depuis une ressource embarquée : s'il manque, le
/// modèle ne reçoit plus aucun outil et Jarvis répond sans rien lire. Ces tests
/// vérifient que le fichier est bien embarqué et que le filtrage marche.
/// </summary>
public class ToolSchemaTests
{
    [Fact]
    public void Le_schema_est_embarque_et_lisible()
    {
        using JsonDocument document = JsonDocument.Parse(ToolBox.Schema);

        Assert.Equal(JsonValueKind.Array, document.RootElement.ValueKind);
        Assert.True(document.RootElement.GetArrayLength() >= 20);
    }

    [Fact]
    public void Chaque_outil_a_un_nom_et_une_description()
    {
        using JsonDocument document = JsonDocument.Parse(ToolBox.Schema);

        foreach (JsonElement tool in document.RootElement.EnumerateArray())
        {
            JsonElement function = tool.GetProperty("function");
            Assert.False(string.IsNullOrWhiteSpace(function.GetProperty("name").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(function.GetProperty("description").GetString()));
        }
    }

    [Fact]
    public void Le_controle_de_l_ordinateur_est_retire_quand_il_est_coupe()
    {
        using JsonDocument complet = JsonDocument.Parse(ToolBox.SchemaFor(true));
        using JsonDocument reduit = JsonDocument.Parse(ToolBox.SchemaFor(false));

        Assert.Contains(Noms(complet), name => name == "executer_commande");
        Assert.DoesNotContain(Noms(reduit), name => name == "executer_commande");
        Assert.Contains(Noms(reduit), name => name == "emploi_du_temps");
        Assert.True(Noms(reduit).Count() < Noms(complet).Count());
    }

    private static IEnumerable<string> Noms(JsonDocument document) =>
        document.RootElement.EnumerateArray()
            .Select(tool => tool.GetProperty("function").GetProperty("name").GetString() ?? "");
}
