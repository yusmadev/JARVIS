using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le dossier de données se règle par une variable d'environnement, commune à
/// tout le processus : deux tests qui la déplacent en même temps écriraient
/// l'un chez l'autre. Cette collection les fait passer l'un après l'autre, sans
/// les lancer en parallèle avec le reste de la suite.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DataFolderCollection
{
    public const string Name = "Dossier de données";
}
