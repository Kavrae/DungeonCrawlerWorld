namespace Builders.Editing;

/// <summary>What is true of a record the Workshop holds: the facts its browser row is marked with and its filters test.</summary>
/// <remarks>
/// Worked out in one place, ContentEditingTable.StateOf, so a row's markers and a filter on the same fact can never list
/// different records. A mod's record, shown and never edited, is none of these.
/// </remarks>
[Flags]
public enum ContentRecordState
{
    None = 0,

    /// <summary>A save would write it: it changed, or its deletion isn't saved yet.</summary>
    Unsaved = 1 << 0,

    /// <summary>Saved as a draft, or not in master at all.</summary>
    Draft = 1 << 1,

    /// <summary>Kept whole in master but never loaded ("off").</summary>
    Disabled = 1 << 2,

    /// <summary>Deleted, the deletion not yet final.</summary>
    Deleted = 1 << 3,

    /// <summary>Something stops it, or the last save kept it in Drafts.</summary>
    HasErrors = 1 << 4,

    /// <summary>A publish would write it: master doesn't hold it as it is, or a deletion would take master's line away -- what the To Publish list lists.</summary>
    DiffersFromMaster = 1 << 5,

    /// <summary>Disabled, and another record loads in its place.</summary>
    Replaced = 1 << 6,

    /// <summary>A field holds something a tool flags but the game accepts (a warning problem): a sheet whose file isn't there, a cell off its part's span.</summary>
    HasWarnings = 1 << 7,

    /// <summary>Marked TODO, with or without notes (ContentWorkspace.Marks): someone means to come back to it.</summary>
    Todo = 1 << 8,
}
