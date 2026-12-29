using System.Text.Json.Nodes;
using Engine.Content;

namespace Workshop.Editing;

/// <summary>What the workspace asks of a table it holds open, whatever its definitions' type.</summary>
public interface IContentEditingTable
{
    string TableName { get; }

    /// <summary>The tab that shows its records.</summary>
    string TabTitle { get; }

    bool Contains(Guid id);

    /// <summary>The record's name as a browser shows it; its Guid when it has none.</summary>
    string NameOf(Guid id);

    /// <summary>The JSON of the record now.</summary>
    string JsonOf(Guid id);

    /// <summary>The type its codec reads a record as.</summary>
    Type ValueType { get; }

    /// <summary>The definition id last decoded to; null for a record not held.</summary>
    object? DefinitionOf(Guid id);

    /// <summary>Whether id's record doesn't decode as it is now, so DefinitionOf is an earlier form of it or a stand-in; false for a record not held.</summary>
    bool FailsToDecode(Guid id);

    /// <summary>Whether id is a mod's record, shown and never edited.</summary>
    bool IsReadOnly(Guid id);

    /// <summary>Puts json back into the record id -- what undo and redo do -- and evaluates it again; null takes the record away, and json for a record not held makes it again.</summary>
    void Restore(Guid id, string? json);

    /// <summary>Takes id away as a step of the workspace's log; false for a record not held. The workspace decides first whether it may be.</summary>
    bool Delete(Guid id, string description);

    /// <summary>Takes every one of ids held away as one step of the workspace's log, whose origin is the first; false when it holds none of them.</summary>
    bool Delete(IReadOnlyList<Guid> ids, string description);

    /// <summary>Its records as a reference picker lists them.</summary>
    IReadOnlyList<ContentReferenceChoice> ReferenceChoices { get; }

    /// <summary>How each of its records looks on the map and in a list (glyph, colour, sprite); none for a table whose records have no look.</summary>
    IEnumerable<ContentAppearance> Appearances { get; }

    /// <summary>Checks again what only the other records can say -- every record's look against every other's, and what each names that is disabled -- after a record of any table changed.</summary>
    void RefreshCrossRecordProblems();

    /// <summary>Whether id is held and disabled ("off").</summary>
    bool IsDisabled(Guid id);

    /// <summary>What replaces id while it is disabled; null for nothing, or a record not held.</summary>
    Guid? ReplacementOf(Guid id);

    /// <summary>The records that may replace a disabled one: published, enabled, and not exceptId.</summary>
    IReadOnlyList<ContentReferenceChoice> ReplacementChoices(Guid exceptId);

    /// <summary>Applies change to id's record outside the inspector -- the workspace's own steps (Disable, Cascade) -- and evaluates it again; the caller records the step.</summary>
    void Change(Guid id, Action<EditableContentRecord> change);

    /// <summary>Whether something changed that no save has written: a record, or a record taken away.</summary>
    bool HasChanges { get; }

    /// <summary>Whether a publish has something to put in master: HasChanges, or a draft that would publish (not one with errors, which stays a draft whatever is published).</summary>
    bool HasUnpublishedChanges { get; }

    /// <summary>What a save writes of it: every record that changed, and when publishing every unheld draft too -- or, given onlyIds, those records alone.</summary>
    IReadOnlyList<ContentSaveEntry> SaveEntries(IReadOnlySet<Guid>? onlyIds, bool publishing);

    /// <summary>The records taken away (Delete, a New undone) that a publish takes out of master and Drafts.</summary>
    IReadOnlyList<Guid> PendingRemovals { get; }

    /// <summary>Master's line for id, held or taken away, as the Workshop last read or wrote it; null when master didn't hold it.</summary>
    string? OpenedMasterLineOf(Guid id);

    /// <summary>The records taken away that master doesn't hold, which a save to Drafts takes out of Drafts.</summary>
    IReadOnlyList<Guid> PendingDraftRemovals { get; }

    /// <summary>The published records taken away and not yet saved so, which a save to Drafts records there as removal lines.</summary>
    IReadOnlyList<Guid> PendingRemovalLines { get; }

    /// <summary>Whether master holds id as saved, and the record is still held.</summary>
    bool IsPublished(Guid id);

    /// <summary>The most records a game can hold at once; null for a table with no limit.</summary>
    int? Capacity { get; }

    /// <summary>The records that count toward Capacity: every one held that isn't disabled, a draft included -- a disabled record's replacement is what a game registers.</summary>
    int CountTowardCapacity { get; }

    /// <summary>How this table makes a new record; null for one that makes none.</summary>
    ContentNewRecords? NewRecords { get; }

    /// <summary>A new record of this table as written: a fresh id and NewRecords' fields (fieldsOf's, when given), its name "New {singular}", numbered past any already called that.</summary>
    string NewRecordJson(out Guid id, out string name, Func<string, JsonObject>? fieldsOf = null);

    /// <summary>Moves whenever a record is evaluated, added or taken away -- so with any change to CountTowardCapacity.</summary>
    int ProblemsVersion { get; }

    /// <summary>Whether id is deleted and its deletion isn't final yet -- a master record not yet published so, a draft not yet saved so: listed as Deleted, and restorable.</summary>
    bool IsDeleted(Guid id);

    /// <summary>The table file of every record held here that differs from master and would load as it stands -- each written as the codec writes it, disabled ones with their replacement -- and a disabled line for each master record deleted and not yet published, so a build over it leaves that record out; null when none.</summary>
    string? HeldEditsText();

    /// <summary>After a save wrote the files: each record is what it was saved as, each removal is gone from them, and each of removalLines is saved as deleted -- kept out of master by a publish when removalReasons gives why, and movedRemovals master's line when it was that the line had changed on disk.</summary>
    void CompleteSave(IReadOnlyList<ContentSaveResult> results, IReadOnlyList<Guid> removed, IReadOnlyList<Guid> removalLines, IReadOnlyDictionary<Guid, IReadOnlyList<string>> removalReasons, IReadOnlyDictionary<Guid, MovedMasterLine> movedRemovals);

    /// <summary>Its records that name any of tableName's ids, with the one named and the field naming it; one pass however many ids are asked about.</summary>
    IEnumerable<(Guid NamedId, Guid Id, string Name, string FieldPath)> ReferencesTo(string tableName, IReadOnlySet<Guid> ids);

    /// <summary>What id names as it is now, saved or not, with the field naming each; none for a record not held.</summary>
    IReadOnlyList<ContentFieldReference> ReferencesOf(Guid id);

    /// <summary>Evaluates every record again -- after the session it is checked against was rebuilt.</summary>
    void EvaluateAll();

    /// <summary>Evaluates again each of its records that names tableName's id, or a record whose replacements lead to it -- after that record changed, so one that decodes through it (a scroll through its spell) shows it as it is now.</summary>
    /// <param name="namedTable">The held table tableName names, looked up once by the caller; null when it isn't held.</param>
    void ReevaluateRecordsNaming(string tableName, Guid id, IContentEditingTable? namedTable);

    /// <summary>Whether disabling a record offers Cascade: false for a table whose records nothing needs disabling with (a missing sprite fails nothing).</summary>
    bool OffersCascade { get; }
}
