namespace Game.Characters;

/// <summary>What a game is played with, which its saves record and a game going on from one is compared with.</summary>
/// <param name="MasterContentHash">ContentLayer.ComputeContentHash of the master layer.</param>
/// <param name="ModuleContentVersions">Each module's content version, by module name (ContentTypeRegistry.ModuleContentVersions).</param>
/// <param name="Mods">The mods that are on, as CharacterMods names them.</param>
/// <param name="Settings">The module settings a file or the command line set, by qualified name.</param>
public sealed record GameFacts(int Seed, string MasterContentHash, IReadOnlyDictionary<string, int> ModuleContentVersions, IReadOnlyList<string> Mods, IReadOnlyDictionary<string, string> Settings);
