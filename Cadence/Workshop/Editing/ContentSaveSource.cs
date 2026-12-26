using Engine.Content;

namespace Workshop.Editing;

/// <summary>What a trial build of master alone found: each record it failed, and a failure of the whole build naming no record.</summary>
public sealed record ContentTrialOutcome(IReadOnlyList<ContentFailure> Failures, string? BuildFailure);

/// <summary>What a save reads and writes: where each table's files are, master as it is on disk, and a trial build of master as given.</summary>
/// <param name="ReadMasterFiles">Every master file's text, by its path inside master ("Items.jsonl", "Areas/start.json"): read once per publish, so its trial builds and its writes start from the same master.</param>
/// <param name="TrialBuild">Builds the built-ins over master as the files it is given (every master file, by path), never simulated, failures collected.</param>
public sealed record ContentSaveSource(Func<string, ContentTableFiles> FilesOf, Func<IReadOnlyDictionary<string, string>> ReadMasterFiles, Func<IReadOnlyDictionary<string, string>, ContentTrialOutcome> TrialBuild);
