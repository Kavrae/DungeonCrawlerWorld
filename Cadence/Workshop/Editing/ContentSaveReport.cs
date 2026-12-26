using Engine.Content;

namespace Workshop.Editing;

/// <summary>What one record brings to a save: whether anything stops it, what it names, the line the codec writes for it, and its JSON as edited.</summary>
/// <param name="PublishedLine">The codec's own line for what it decodes to; null when it doesn't decode.</param>
/// <param name="OpenedMasterLine">Master's line for it as the Workshop last read or wrote it -- what its edits were made against; null for a record master didn't hold.</param>
public sealed record ContentSaveEntry(string TableName, Guid Id, string Name, bool HasErrors, IReadOnlyList<ContentFieldReference> References, string? PublishedLine, string DraftJson, string? OpenedMasterLine);

public enum ContentSaveDestination : byte
{
    Master,
    Drafts,
}

/// <summary>Where a save sent one record, and why it went to Drafts beyond its own errors.</summary>
public sealed record ContentSaveResult(string TableName, Guid Id, ContentSaveDestination Destination, IReadOnlyList<string> Reasons, string? PublishedLine)
{
    /// <summary>A publish found master's line for it changed on disk since it was opened, and kept it in Drafts rather than write over that.</summary>
    public bool IsMasterMoved { get; init; }

    /// <summary>When IsMasterMoved: master's line for it as found on disk; null when master no longer holds it.</summary>
    public string? MasterLineNow { get; init; }
}

/// <summary>What a save did: where each record went, how many deletions it wrote, each deletion a publish kept in Drafts, and why a table couldn't be written.</summary>
/// <param name="RefusedRemovals">Each deletion a publish kept out of master, saved to Drafts instead, with why.</param>
/// <param name="WriteFailure">Why the files of a table couldn't be written, which leaves it unsaved; null when every one was.</param>
public sealed record ContentSaveReport(IReadOnlyList<ContentSaveResult> Results, int RemovedCount, IReadOnlyDictionary<ContentRecordKey, IReadOnlyList<string>> RefusedRemovals, string? WriteFailure)
{
    public static ContentSaveReport Failed(string writeFailure) => new([], 0, new Dictionary<ContentRecordKey, IReadOnlyList<string>>(), writeFailure);

    /// <summary>Whether the save had nothing to write.</summary>
    public bool IsEmpty => Results.Count == 0 && RemovedCount == 0 && RefusedRemovals.Count == 0 && WriteFailure is null && SavedBesideContent.Count == 0;

    /// <summary>What the save wrote beside the content because it had changed, by name (IKeptBesideContent.Name).</summary>
    public IReadOnlyList<string> SavedBesideContent { get; init; } = [];
}

/// <summary>A record by its table and Guid: what names one record across every table the workspace holds.</summary>
public readonly record struct ContentRecordKey(string TableName, Guid Id);
