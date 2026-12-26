using Engine.Content;

namespace Workshop.Editing;

/// <summary>What a ContentEditingTable needs of the workspace holding it: the content types, the other tables' answers, the log its changes are recorded in, and where it is saved.</summary>
/// <remarks>Also what a record names: whether it exists (IContentReferenceLookup, for the schema check) and the definition a Guid stands for (IContentReferences, for the decode).</remarks>
public interface IContentEditingWorkspace : IContentReferenceLookup, IContentReferences
{
    ContentTypeRegistry Types { get; }

    /// <summary>Adds table to those held: what the others' records name, and what a save writes.</summary>
    void Register(IContentEditingTable table);

    /// <summary>Where tableName is saved; null when this workspace saves nothing.</summary>
    ContentTableFiles? FilesOf(string tableName);

    /// <summary>Whether tableName's record id is marked TODO.</summary>
    bool IsMarked(string tableName, Guid id);

    /// <summary>How every record looks, in every table held -- what a record's look is compared with.</summary>
    IEnumerable<ContentAppearance> AllAppearances();

    /// <summary>The name of tableName's id when it is held, disabled, and its replacements end in nothing (or come back round); null otherwise.</summary>
    string? ResolvesToNothing(string tableName, Guid id);

    /// <summary>Why replacement can't replace table's id; null when it can.</summary>
    string? ReplacementProblem(IContentEditingTable table, Guid id, Guid replacement);

    /// <summary>Applies edit to record and records it as one step, whose origin is record.</summary>
    void Record(IContentEditingTable table, EditableContentRecord record, ContentInspectorEdit edit);

    /// <summary>Records the making of record (New, Duplicate) as one step, whose origin it is: undone, the record goes.</summary>
    /// <param name="originalId">The record it is a copy of; null for none.</param>
    void RecordCreation(IContentEditingTable table, EditableContentRecord record, string description, Guid? originalId = null);

    /// <summary>Records the making of records, all in table, as one step whose origin is the first: undone, every one of them goes.</summary>
    /// <param name="originalIds">The record each is a copy of, by the copy's id; null for none.</param>
    void RecordCreations(IContentEditingTable table, IReadOnlyList<EditableContentRecord> records, string description, IReadOnlyDictionary<Guid, Guid>? originalIds = null);

    /// <summary>Records the taking away of record (Delete) as one step: undone, the record is back.</summary>
    void RecordRemoval(IContentEditingTable table, EditableContentRecord record, string description);

    /// <summary>Records the taking away of records, all in table, as one step whose origin is the first: undone, every one is back.</summary>
    void RecordRemovals(IContentEditingTable table, IReadOnlyList<EditableContentRecord> records, string description);

    /// <summary>Evaluates again every held record, in every table, that names tableName's id.</summary>
    void ReevaluateRecordsNaming(string tableName, Guid id);

    /// <summary>Checks every record against every other's again, in every table.</summary>
    void RefreshCrossRecordProblems();
}
