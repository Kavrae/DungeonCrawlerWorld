using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using Builders.Browsing;
using Builders.References;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Workshop;
using Workshop.Editing;
using Workshop.Notes;

namespace Builders.Editing;

/// <summary>
/// Every table the Workshop edits, over the session it reads its catalogs from, and the one undo log they share -- so a step
/// that changes records of several tables is undone at once. It decides what may be done to a record, does it, saves the
/// tables and rebuilds the session after each save.
/// </summary>
/// <remarks>
/// <para>
/// The model alone: it says what happened, never how the status line reads it, and knows no tab. ContentEditing is the
/// side the tabs and the shell talk to.
/// </para>
/// <para>
/// What may be done to a record is decided here, once, for every caller: Delete (a master record only while nothing names
/// it), Disable (a published record), Enable (a disabled one). A refusal is a sentence saying why, which a command's
/// tooltip and the status line both show.
/// </para>
/// <para>
/// After a save the session is rebuilt on a worker over what is saved (TakeRebuiltSession), and swapped in by
/// ReplaceSession; the tabs read it through Session, References and Origins, and reopen on SessionReplaced. A save while
/// one is rebuilding starts another once it finishes, and only the last is swapped in. Documents are kept by Guid through
/// it, so selection, unsaved edits and the undo log are untouched.
/// </para>
/// <para>
/// It also answers what a record names: whether a record exists (references, for the schema check) and the definition a
/// Guid stands for (for the decode), from the records held open and then the session's content.
/// </para>
/// </remarks>
public sealed class ContentWorkspace(GameSession session, ContentSaving? saving = null) : IContentEditingWorkspace
{
    private readonly List<IContentEditingTable> _tables = [];
    private ContentReferenceIndex? _references;
    private ContentOrigins? _origins;
    private ContentChecks? _checks;
    private ContentTypeRegistry? _types;
    private Task<GameSession>? _rebuild;
    private bool _isRebuildPending;

    public const string HeldEditsLayerName = "Workshop edits";

    public GameSession Session { get; private set; } = session;

    /// <summary>Changes each time a rebuilt session is swapped in.</summary>
    public int SessionVersion { get; private set; }

    /// <summary>The session's content types and the Workshop's presentation types beside them (the Sprites table's codecs), which no game module declares.</summary>
    public ContentTypeRegistry Types => _types ??= Session.Catalogs.ContentTypes.WithOwners(new SpriteFormat.SpriteContentTypes());

    /// <summary>The session's per-record checks, an aura a record names held to the one the workspace resolves (TryResolve) -- so a record naming an aura edited and not yet published isn't told the catalog holds another, a terrain or a sprite found among the held records as well as the session's, so one made here and not yet published can be named.</summary>
    public ContentChecks Checks => _checks ??= Session.ContentChecks
        .ResolvingAurasThrough(id => TryResolve<AuraDefinition>(id, out var aura) ? aura : null)
        .ResolvingTerrainThrough(id => TryResolve<Game.Terrain.TerrainDefinition>(id, out _))
        .ResolvingSpritesThrough(HoldsSprite);

    /// <summary>Whether a sprite id names is held, as the game resolves it: an enabled one, or a disabled one whose replacements lead to an enabled one -- made or changed here and not yet published, else the session's; a deleted one isn't.</summary>
    private bool HoldsSprite(Guid id)
    {
        if (TableNamed(GameContent.SpritesTable) is not { } sprites)
        {
            return Session.Content.HasSprite(id);
        }

        var resolved = ContentReplacements.Follow(sprites, id);
        return sprites.Contains(resolved) && !sprites.IsDeleted(resolved) && !sprites.IsDisabled(resolved);
    }

    /// <summary>What names what in the session's content.</summary>
    public ContentReferenceIndex References => _references ??= new ContentReferenceIndex(Session.Catalogs);

    /// <summary>Which mod supplied each record of the session.</summary>
    public ContentOrigins Origins => _origins ??= new ContentOrigins(Session.Content);

    public ContentEditLog Log { get; } = new();

    /// <summary>The records marked TODO in every table, kept beside the content (ContentSaving.TodoMarksPath) and written with every save.</summary>
    public TodoMarks Marks { get; } = new(saving?.TodoMarksPath);

    /// <summary>The folders each table's records are listed under, kept beside the content (ContentSaving.RecordFoldersPath) and written with every save; changed through ChangeFolders.</summary>
    public RecordFolders Folders { get; } = new(saving?.RecordFoldersPath);

    /// <summary>Everything kept about records beside the content: undone, saved and dropped with a record gone for good by one path.</summary>
    public IReadOnlyList<IKeptBesideContent> KeptBesideContent => _keptBesideContent ??= [Marks, Folders];

    private IReadOnlyList<IKeptBesideContent>? _keptBesideContent;

    /// <summary>Whether this workspace writes files at all; a test's may not.</summary>
    public bool CanSave => saving is not null;

    /// <summary>Whether a rebuilt session is being built.</summary>
    public bool IsRebuilding => _rebuild is not null;

    /// <summary>Whether anything changed that no save has written yet, in any table.</summary>
    public bool HasUnsavedChanges => _tables.Any(table => table.HasChanges) || KeptBesideContent.Any(static kept => kept.IsKept && kept.HasUnsavedChanges);

    /// <summary>Whether anything isn't yet in master as it is now -- unsaved, or a draft waiting to publish -- in any table: what the game wouldn't see.</summary>
    public bool HasUnpublishedChanges => _tables.Any(table => table.HasUnpublishedChanges);

    /// <summary>Raised on the main thread once a rebuilt session is swapped in (ReplaceSession).</summary>
    public event Action? SessionReplaced;

    public IReadOnlyList<IContentEditingTable> Tables => _tables;

    /// <summary>Moves whenever any held table's records are evaluated, added or taken away (IContentEditingTable.ProblemsVersion), so with any table's count.</summary>
    public int TablesVersion
    {
        get
        {
            var version = 0;
            foreach (var table in _tables)
            {
                version += table.ProblemsVersion;
            }

            return version;
        }
    }

    public void Register(IContentEditingTable table) => _tables.Add(table);

    public IContentEditingTable? TableNamed(string tableName) => _tables.FirstOrDefault(table => table.TableName == tableName);

    /// <summary>Where tableName is saved; null when this workspace saves nothing.</summary>
    public ContentTableFiles? FilesOf(string tableName) => saving?.Source.FilesOf(tableName);

    public bool IsMarked(string tableName, Guid id) => Marks.IsMarked(tableName, id);

    /// <summary>Applies edit to record and records it as one step, whose origin is record.</summary>
    public void Record(IContentEditingTable table, EditableContentRecord record, ContentInspectorEdit edit)
    {
        var before = record.Json;
        edit.Apply(record);
        Log.Record(new ContentEditStep(edit.Description, table.TableName, record.Id, [new ContentEditChange(table.TableName, record.Id, before, record.Json)], edit.MergeKey, edit.FieldPath));
        if (edit.MergeKey is null)
        {
            Log.SealMerging();
        }
    }

    /// <summary>Records the making of record (New, Duplicate) as one step, whose origin it is: undone, the record goes.</summary>
    /// <param name="originalId">The record it is a copy of, whose folder it joins in the same step; null for none.</param>
    public void RecordCreation(IContentEditingTable table, EditableContentRecord record, string description, Guid? originalId = null) =>
        RecordCreations(table, [record], description, originalId is { } original ? new Dictionary<Guid, Guid> { [record.Id] = original } : null);

    /// <summary>Records the making of records, all in table, as one step whose origin is the first: undone, every one of them goes.</summary>
    /// <param name="originalIds">The record each is a copy of, by the copy's id, whose folder it joins in the same step; null for none.</param>
    public void RecordCreations(IContentEditingTable table, IReadOnlyList<EditableContentRecord> records, string description, IReadOnlyDictionary<Guid, Guid>? originalIds = null)
    {
        List<ContentEditChange> changes = [.. records.Select(record => new ContentEditChange(table.TableName, record.Id, null, record.Json))];
        foreach (var record in records)
        {
            if (originalIds is not null && originalIds.TryGetValue(record.Id, out var originalId) && Folders.For(table.TableName).FolderOf(originalId) is { } folder)
            {
                changes.Add(ChangeKept(Folders, RecordFolders.RecordLogTableOf(table.TableName), record.Id, RecordFolders.LineOf(table.TableName, record.Id, folder.Id)));
            }
        }

        Log.Record(new ContentEditStep(description, table.TableName, records[0].Id, changes));
        Log.SealMerging();
    }

    /// <summary>Changes what is kept of id under logTableName to line (null takes it away) and returns the change, for the step it is part of.</summary>
    private static ContentEditChange ChangeKept(IKeptBesideContent kept, string logTableName, Guid id, string? line)
    {
        var before = kept.LineOf(logTableName, id);
        kept.Restore(logTableName, id, line);
        return new ContentEditChange(logTableName, id, before, line);
    }

    /// <summary>Changes folders and what is in them, in the order given, as one step whose origin is tableName's originId (a folder's id when no record moved): undone last first.</summary>
    public void ChangeFolders(string description, string tableName, Guid originId, IReadOnlyList<(string LogTableName, Guid Id, string? Line)> changes)
    {
        Log.Record(new ContentEditStep(description, tableName, originId, [.. changes.Select(change => ChangeKept(Folders, change.LogTableName, change.Id, change.Line))]));
        Log.SealMerging();
    }

    /// <summary>Marks tableName's record id TODO as one step whose origin it is, adding note when it isn't blank (a record already marked keeps its notes and gains it).</summary>
    public void Mark(IContentEditingTable table, Guid id, WorkshopNote? note, string description) =>
        RecordMarks(description, table.TableName, id, [(table.TableName, id, Marks.With(table.TableName, id, note))]);

    /// <summary>Marks every record of marks TODO, each with its note, as one step whose origin is originTable's originId.</summary>
    public void Mark(string description, string originTableName, Guid originId, IReadOnlyList<(string TableName, Guid Id, WorkshopNote? Note)> marks) =>
        RecordMarks(description, originTableName, originId, [.. marks.Select(mark => (mark.TableName, mark.Id, (TodoMark?)Marks.With(mark.TableName, mark.Id, mark.Note)))]);

    /// <summary>Takes away the TODO mark of table's record id as one step; null when it took one away, else why not.</summary>
    public string? Complete(IContentEditingTable table, Guid id)
    {
        if (!Marks.IsMarked(table.TableName, id))
        {
            return "It isn't marked TODO.";
        }

        CompleteMarks(table, id, [id], table.NameOf(id));
        return null;
    }

    /// <summary>Takes away the TODO marks of table's records ids as one step whose origin is originId; null when it took them away, else why not (none of them is marked).</summary>
    public string? Complete(IContentEditingTable table, Guid originId, IReadOnlyList<Guid> ids)
    {
        var marked = ids.Where(id => Marks.IsMarked(table.TableName, id)).ToList();
        if (marked.Count == 0)
        {
            return "None of them is marked TODO.";
        }

        CompleteMarks(table, originId, marked, CountText(table, marked.Count));
        return null;
    }

    private void CompleteMarks(IContentEditingTable table, Guid originId, IReadOnlyList<Guid> ids, string what) =>
        RecordMarks($"Complete {what}", table.TableName, originId, [.. ids.Select(id => (table.TableName, id, (TodoMark?)null))]);

    private void RecordMarks(string description, string originTableName, Guid originId, IReadOnlyList<(string TableName, Guid Id, TodoMark? After)> marks)
    {
        Log.Record(new ContentEditStep(description, originTableName, originId,
            [.. marks.Select(mark => ChangeKept(Marks, TodoMarks.LogTableNameOf(mark.TableName), mark.Id, mark.After is null ? null : TodoMarks.LineOf(mark.After)))]));
        Log.SealMerging();
    }

    /// <summary>Puts change back as before (undo) or after (redo): a record through its table, what is kept beside the content through its keeper.</summary>
    private void RestoreChange(ContentEditChange change, string? json)
    {
        if (KeeperOf(change) is { } keeper)
        {
            keeper.Restore(change.TableName, change.RecordId, json);
            return;
        }

        if (TableNamed(change.TableName) is not { } table)
        {
            return;
        }

        table.Restore(change.RecordId, json);
        if (json is not null && table.Contains(change.RecordId))
        {
            foreach (var kept in KeptBesideContent)
            {
                kept.PutBack(change.TableName, change.RecordId);
            }
        }
    }

    /// <summary>What change is about when it isn't a record: the TODO marks or the folders; null for a record's.</summary>
    public IKeptBesideContent? KeeperOf(ContentEditChange change) => KeptBesideContent.FirstOrDefault(kept => kept.TableOf(change.TableName) is not null);

    /// <summary>Records the taking away of records, all in table, as one step whose origin is the first: undone, every one is back.</summary>
    public void RecordRemovals(IContentEditingTable table, IReadOnlyList<EditableContentRecord> records, string description)
    {
        Log.Record(new ContentEditStep(description, table.TableName, records[0].Id, [.. records.Select(record => new ContentEditChange(table.TableName, record.Id, record.Json, null))]));
        Log.SealMerging();
    }

    /// <summary>Records the taking away of record (Delete) as one step: undone, the record is back.</summary>
    public void RecordRemoval(IContentEditingTable table, EditableContentRecord record, string description)
    {
        Log.Record(new ContentEditStep(description, table.TableName, record.Id, [new ContentEditChange(table.TableName, record.Id, record.Json, null)]));
        Log.SealMerging();
    }

    /// <summary>How every record looks, in every table held -- what a record's look is compared with.</summary>
    public IEnumerable<ContentAppearance> AllAppearances()
    {
        foreach (var table in _tables)
        {
            foreach (var appearance in table.Appearances)
            {
                yield return appearance;
            }
        }
    }

    /// <summary>Evaluates again every held record, in every table, that names tableName's id -- one step out, so a scroll shows its spell as just edited.</summary>
    public void ReevaluateRecordsNaming(string tableName, Guid id)
    {
        var namedTable = TableNamed(tableName);
        foreach (var table in _tables)
        {
            table.ReevaluateRecordsNaming(tableName, id, namedTable);
        }
    }

    /// <summary>Checks every record's look against every other's again, in every table.</summary>
    public void RefreshCrossRecordProblems()
    {
        foreach (var table in _tables)
        {
            table.RefreshCrossRecordProblems();
        }
    }

    /// <summary>Everything table's id names, as the bottom panel's Uses lists it: each record its JSON names now (saved or not), then what only the session's index sees of it.</summary>
    public IReadOnlyList<WorkshopRelatedRecord> UsesOf(IContentEditingTable table, Guid id)
    {
        var uses = new List<WorkshopRelatedRecord>();
        var named = new HashSet<Guid>();
        foreach (var reference in table.ReferencesOf(id))
        {
            if (!named.Add(reference.Id))
            {
                continue;
            }

            var held = TableNamed(reference.TableName);
            var tabTitle = held?.TabTitle ?? (SessionContentTables.Named(reference.TableName) is { } sessionTable ? ContentLinks.TabTitleFor(sessionTable.Kind) : null);
            uses.Add(new WorkshopRelatedRecord(NameOf(reference.TableName, reference.Id), KindColumnText(Singular(reference.TableName)), $"at {reference.DisplayPath}")
            {
                TabTitle = tabTitle,
                RecordId = tabTitle is null ? null : reference.Id,
            });
        }

        if (SessionContentTables.Named(table.TableName) is { } tableOfSession)
        {
            uses.AddRange(ContentLinks.UsesOf(References.Uses(tableOfSession.Kind, id).Where(reference => !named.Contains(reference.To.Id))));
        }

        return uses;
    }

    /// <summary>The name of tableName's id: a held record's as it is now, else the session's, else its Guid.</summary>
    public string NameOf(string tableName, Guid id)
    {
        if (TableNamed(tableName) is { } table && table.Contains(id))
        {
            return table.NameOf(id);
        }

        return SessionContentTables.Named(tableName)?.NameOf(Session, id) ?? ContentGuid.Format(id);
    }

    /// <summary>Everything that names tableName's id, as the bottom panel's Used By lists it.</summary>
    public IReadOnlyList<WorkshopRelatedRecord> UsedByOf(string tableName, Guid id) =>
        [.. RecordsNaming(tableName, id).Select(dependent => new WorkshopRelatedRecord(dependent.Name, KindColumnText(dependent.Kind), dependent.Relationship)
        {
            TabTitle = dependent.Table?.TabTitle ?? dependent.TabTitle,
            RecordId = dependent.Table is not null || dependent.TabTitle is not null ? dependent.Id : null,
        })];

    /// <summary>Everything that names tableName's id: the records held open (as they are now, saved or not) and what only the session's index sees -- code (a blueprint's UsesItems) and tables no tab edits.</summary>
    public IReadOnlyList<ContentDependent> RecordsNaming(string tableName, Guid id) => RecordsNaming(tableName, id, HeldRecordsNaming(tableName, new HashSet<Guid> { id }));

    /// <summary>The records held open that name each of tableName's ids, by the id named: one pass over every reference however many ids are asked about.</summary>
    private ILookup<Guid, ContentDependent> HeldRecordsNaming(string tableName, IReadOnlySet<Guid> ids) =>
        _tables
            .SelectMany(table => table.ReferencesTo(tableName, ids).Select(reference => (reference.NamedId, Dependent: new ContentDependent(reference.Name, Singular(table.TableName), $"names it at {reference.FieldPath}", table, reference.Id, null))))
            .ToLookup(static named => named.NamedId, static named => named.Dependent);

    private IReadOnlyList<ContentDependent> RecordsNaming(string tableName, Guid id, ILookup<Guid, ContentDependent> heldRecordsNaming)
    {
        List<ContentDependent> dependents = [.. heldRecordsNaming[id]];

        if (IndexedKindOf(tableName) is { } indexedKind)
        {
            foreach (var reference in References.UsedBy(indexedKind, id))
            {
                if (SessionContentTables.Of(reference.From.Kind) is { } fromTable && TableNamed(fromTable.TableName) is { } held && (held.Contains(reference.From.Id) || held.PendingRemovals.Contains(reference.From.Id)))
                {
                    continue;
                }

                dependents.Add(new ContentDependent(reference.From.Name, reference.From.Kind.ToString(), ContentLinks.UsedByText(reference.Kind), null, reference.From.Id, ContentLinks.TabTitleFor(reference.From.Kind)));
            }
        }

        return dependents;
    }

    /// <summary>The kind the reference index files tableName's records under: a session table's, or Sprite, which only code names there; null for a table the index doesn't know.</summary>
    private static ContentRecordKind? IndexedKindOf(string tableName) =>
        SessionContentTables.Named(tableName)?.Kind ?? (tableName == GameContent.SpritesTable ? ContentRecordKind.Sprite : null);

    /// <summary>Why table's id can't be deleted now -- a mod's, already deleted, or a published record something names -- or null when it can. A draft is deleted freely.</summary>
    public string? DeleteRefusal(IContentEditingTable table, Guid id) => DeleteRefusal(table, id, deletedWith: null, heldId => RecordsNaming(table.TableName, heldId));

    /// <summary>DeleteRefusal, counting only what names id from outside deletedWith -- the records of table deleted with it; recordsNaming answers what names one.</summary>
    private static string? DeleteRefusal(IContentEditingTable table, Guid id, IReadOnlySet<Guid>? deletedWith, Func<Guid, IReadOnlyList<ContentDependent>> recordsNaming)
    {
        if (!table.Contains(id))
        {
            return table.IsDeleted(id) ? "It is already deleted." : $"No {Singular(table.TableName)} is {ContentGuid.Format(id)}.";
        }

        if (table.IsReadOnly(id))
        {
            return "A mod supplies it: delete it in the mod.";
        }

        if (table.TableName == GameContent.SheetsTable && Outside(recordsNaming(id), table, deletedWith) is { Count: > 0 } sheetUsers)
        {
            return $"{DependentsText(sheetUsers)} draws from it -- see Used By.";
        }

        if (!table.IsPublished(id))
        {
            return null;
        }

        var dependents = Outside(recordsNaming(id), table, deletedWith);
        return dependents.Count == 0 ? null : $"{DependentsText(dependents)} names it -- see Used By.";
    }

    /// <summary>dependents less those of table that ids holds -- what acting on ids together doesn't count against them.</summary>
    private static IReadOnlyList<ContentDependent> Outside(IReadOnlyList<ContentDependent> dependents, IContentEditingTable table, IReadOnlySet<Guid>? ids) =>
        ids is null ? dependents : [.. dependents.Where(dependent => !ReferenceEquals(dependent.Table, table) || !ids.Contains(dependent.Id))];

    /// <summary>Why table's id can't be disabled now -- a mod's, a draft (deleted instead), or disabled already -- or null when it can.</summary>
    public string? DisableRefusal(IContentEditingTable table, Guid id)
    {
        if (!table.Contains(id))
        {
            return table.IsDeleted(id) ? "A deleted record can't be disabled; restore it first." : $"No {Singular(table.TableName)} is {ContentGuid.Format(id)}.";
        }

        if (table.IsReadOnly(id))
        {
            return "A mod supplies it: disable it in the mod.";
        }

        if (table.TableName == GameContent.SheetsTable)
        {
            return "A sheet is never disabled: it is deleted once no sprite draws from it.";
        }

        if (!table.IsPublished(id))
        {
            return $"Only a published {Singular(table.TableName)} can be disabled; a draft is deleted instead.";
        }

        return table.IsDisabled(id) ? "It is already disabled." : null;
    }

    /// <summary>Why table's id can't be enabled now -- it isn't disabled, a mod supplies it, or the table is at its limit (NewRefusal) -- or null when it can.</summary>
    public string? EnableRefusal(IContentEditingTable table, Guid id) =>
        RecordEnableRefusal(table, id) ?? NewRefusal(table);

    /// <summary>Why table's id itself can't be enabled -- it isn't disabled, or a mod supplies it -- the table's limit aside; null when it can.</summary>
    private static string? RecordEnableRefusal(IContentEditingTable table, Guid id) =>
        !table.Contains(id) || !table.IsDisabled(id) ? "It isn't disabled."
        : table.IsReadOnly(id) ? "A mod supplies it: enable it in the mod."
        : null;

    /// <summary>Why a deleted record of table can't be restored now -- it counts toward the table's limit (a disabled one doesn't) and the table is at it (NewRefusal) -- or null when it can.</summary>
    public string? RestoreRefusal(IContentEditingTable table, bool isDisabled) =>
        isDisabled ? null : NewRefusal(table);

    /// <summary>Why table can't take another record now -- it holds as many as a game can (IContentEditingTable.Capacity) -- or null when it can.</summary>
    public string? NewRefusal(IContentEditingTable table) => NewRefusal(table, adding: 1);

    /// <summary>Why table can't take adding more records now -- it would hold more than a game can -- or null when it can.</summary>
    public string? NewRefusal(IContentEditingTable table, int adding) =>
        table.Capacity is { } capacity && table.CountTowardCapacity + adding > capacity
            ? (adding == 1
                ? $"The game holds at most {capacity} {table.TableName.ToLowerInvariant()} in a session; disable or delete one to add another."
                : $"The game holds at most {capacity} {table.TableName.ToLowerInvariant()} in a session, and {adding} more would make {table.CountTowardCapacity + adding}.")
            : null;

    /// <summary>Takes table's id away as one step; returns why it couldn't (DeleteRefusal), or null once it is deleted.</summary>
    public string? Delete(IContentEditingTable table, Guid id) =>
        Delete(table, [id], DeleteRefusal(table, id), table.NameOf(id));

    /// <summary>What Delete does for one record or several, unless refusal says why not; what names them in the step.</summary>
    private static string? Delete(IContentEditingTable table, IReadOnlyList<Guid> ids, string? refusal, string what)
    {
        if (refusal is null)
        {
            table.Delete(ids, $"Delete {what}");
        }

        return refusal;
    }

    /// <summary>What disabling table's id touches: each record that names it, and for Cascade every published record that would be disabled with it, in turn -- drafts and what can't be edited here listed apart.</summary>
    public ContentDisablePlan PlanDisable(IContentEditingTable table, Guid id) => PlanDisable(table, [id]);

    /// <summary>What disabling every one of table's ids together touches: PlanDisable over them all, counting only what names them from outside ids.</summary>
    public ContentDisablePlan PlanDisable(IContentEditingTable table, IReadOnlyCollection<Guid> ids)
    {
        var set = ids.ToHashSet();
        var heldRecordsNaming = HeldRecordsNaming(table.TableName, set);
        var direct = ids.SelectMany(id => Outside(RecordsNaming(table.TableName, id, heldRecordsNaming), table, set))
            .Where(dependent => dependent.Table is not { } held || !held.IsDisabled(dependent.Id))
            .DistinctBy(static dependent => (dependent.Table?.TableName ?? dependent.TabTitle ?? dependent.Kind, dependent.Id))
            .ToList();
        var cascaded = new List<ContentDependent>();
        var notEditable = new List<ContentDependent>();
        var drafts = new List<ContentDependent>();
        var visited = set.Select(id => new ContentRecordKey(table.TableName, id)).ToHashSet();
        var queue = new Queue<ContentDependent>(direct);
        while (queue.TryDequeue(out var dependent))
        {
            if (dependent.Table is not { } held)
            {
                notEditable.Add(dependent);
                continue;
            }

            if (!visited.Add(new ContentRecordKey(held.TableName, dependent.Id)) || held.IsDisabled(dependent.Id))
            {
                continue;
            }

            if (!held.IsPublished(dependent.Id))
            {
                drafts.Add(dependent);
                continue;
            }

            cascaded.Add(dependent);
            foreach (var next in RecordsNaming(held.TableName, dependent.Id))
            {
                queue.Enqueue(next);
            }
        }

        return new ContentDisablePlan(direct, cascaded, notEditable, drafts);
    }

    /// <summary>Disables table's id, replaced by replacement or by nothing, as one step; returns why it couldn't (DisableRefusal), or null once it is disabled.</summary>
    public string? Disable(IContentEditingTable table, Guid id, Guid? replacement) =>
        Disable(table, [id], replacement, DisableRefusal(table, id), table.NameOf(id));

    /// <summary>What Disable does for one record or several, unless refusal says why not; what names them in the step.</summary>
    private string? Disable(IContentEditingTable table, IReadOnlyList<Guid> ids, Guid? replacement, string? refusal, string what)
    {
        if (refusal is null)
        {
            ApplyStep($"Disable {what}", table, ids[0], [.. ids.Select(id => (table, id, (Action<EditableContentRecord>)(record => SetDisabled(record, replacement))))],
                FieldPathOf(replacement is null ? ContentTable.DisabledKey : ContentTable.ReplacementKey));
        }

        return refusal;
    }

    /// <summary>Disables table's id and every published record its plan cascades to, as one step; returns why it couldn't -- the record's own refusal, or anything that can't be edited here naming one of them -- or null once they are disabled.</summary>
    public string? DisableWithCascade(IContentEditingTable table, Guid id, out int cascadedCount) =>
        DisableWithCascade(table, [id], DisableRefusal(table, id), $"{table.NameOf(id)} and what names it", out cascadedCount);

    /// <summary>What DisableWithCascade does for one record or several, unless refusal says why not; what names them, and what goes with them, in the step.</summary>
    private string? DisableWithCascade(IContentEditingTable table, IReadOnlyList<Guid> ids, string? refusal, string what, out int cascadedCount)
    {
        cascadedCount = 0;
        if (!table.OffersCascade)
        {
            return $"Disabling a {Singular(table.TableName)} never disables what names it.";
        }

        if (refusal is not null)
        {
            return refusal;
        }

        var plan = PlanDisable(table, ids);
        if (plan.CascadeRefusal is { } cascadeRefusal)
        {
            return cascadeRefusal;
        }

        ApplyStep($"Disable {what}", table, ids[0],
            [.. ids.Select(id => (table, id, (Action<EditableContentRecord>)(record => SetDisabled(record, null)))), .. plan.Cascaded.Select(dependent => (dependent.Table!, dependent.Id, (Action<EditableContentRecord>)(record => SetDisabled(record, null))))],
            FieldPathOf(ContentTable.DisabledKey));
        cascadedCount = plan.Cascaded.Count;
        return null;
    }

    /// <summary>Enables table's id -- its "off" and "rep" taken away -- as one step; returns why it couldn't (EnableRefusal), or null once it is enabled.</summary>
    public string? Enable(IContentEditingTable table, Guid id) =>
        Enable(table, [id], EnableRefusal(table, id), table.NameOf(id));

    /// <summary>What Enable does for one record or several, unless refusal says why not; what names them in the step.</summary>
    private string? Enable(IContentEditingTable table, IReadOnlyList<Guid> ids, string? refusal, string what)
    {
        if (refusal is null)
        {
            ApplyStep($"Enable {what}", table, ids[0], [.. ids.Select(id => (table, id, (Action<EditableContentRecord>)(static record =>
            {
                record.RemoveField(ContentPath.Root, ContentTable.DisabledKey);
                record.RemoveField(ContentPath.Root, ContentTable.ReplacementKey);
            })))], FieldPathOf(ContentTable.DisabledKey));
        }

        return refusal;
    }

    /// <summary>Each of table's ids that can't be deleted with the rest, and why -- what names one from among ids doesn't count (DeleteRefusal); none when all can.</summary>
    public IReadOnlyList<ContentRefusal> DeleteRefusals(IContentEditingTable table, IReadOnlyList<Guid> ids)
    {
        var set = ids.ToHashSet();
        var heldRecordsNaming = HeldRecordsNaming(table.TableName, set);
        return RefusalsOf(table, ids, id => DeleteRefusal(table, id, set, namedId => RecordsNaming(table.TableName, namedId, heldRecordsNaming)));
    }

    /// <summary>Each of table's ids that can't be disabled, and why (DisableRefusal); none when all can.</summary>
    public IReadOnlyList<ContentRefusal> DisableRefusals(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        RefusalsOf(table, ids, id => DisableRefusal(table, id));

    /// <summary>Each of table's ids that can't be enabled, and why -- one that isn't disabled; then, when all are, the table's limit counted after them all; none when all can.</summary>
    public IReadOnlyList<ContentRefusal> EnableRefusals(IContentEditingTable table, IReadOnlyList<Guid> ids)
    {
        var refused = RefusalsOf(table, ids, id => RecordEnableRefusal(table, id));
        return refused.Count > 0 ? refused
            : NewRefusal(table, ids.Count) is { } limit ? [new ContentRefusal(null, limit)]
            : [];
    }

    /// <summary>Why deleted records of table, restoringCount of them counting toward its limit (a disabled one doesn't), can't all be restored -- the limit counted after them all -- or null when they can.</summary>
    public string? RestoreRefusal(IContentEditingTable table, int restoringCount) =>
        restoringCount == 0 ? null : NewRefusal(table, restoringCount);

    private static IReadOnlyList<ContentRefusal> RefusalsOf(IContentEditingTable table, IReadOnlyList<Guid> ids, Func<Guid, string?> refusalOf) =>
        [.. ids.Select(id => refusalOf(id) is { } refusal ? new ContentRefusal(table.NameOf(id), refusal) : null).OfType<ContentRefusal>()];

    /// <summary>refusals as why a command on several records can't run (RefusalsText); null when there is none.</summary>
    private static string? RefusalOf(IReadOnlyList<ContentRefusal> refusals) => refusals.Count == 0 ? null : RefusalsText(refusals);

    /// <summary>refusals as one line: each by its record's name and why, up to five, then how many more.</summary>
    public static string RefusalsText(IReadOnlyList<ContentRefusal> refusals)
    {
        const int Named = 5;
        var named = string.Join(" ", refusals.Take(Named).Select(static refusal => refusal.Name is { } name ? $"{name}: {refusal.Reason}" : refusal.Reason));
        return refusals.Count > Named ? $"{named} And {refusals.Count - Named} more." : named;
    }

    /// <summary>
    /// Pastes text -- a table excerpt (CopyText), or record lines with no header -- into table as new records, one step
    /// ("Paste 3 items"): each with a new Guid and an unused name (its own and copySuffix, at nameKey), with neither "off"
    /// nor "rep" nor any of droppedKeys, its references left where they point. Refused as a whole, naming the line, for a header naming another
    /// table or a line that doesn't decode through table's codec; and at the table's limit, counted after them all. A line
    /// that decodes but fails its checks is pasted, a record with its problems. Returns why it couldn't, or null with made
    /// the records it made.
    /// </summary>
    public string? Paste<T>(ContentEditingTable<T> table, string text, string nameKey, string copySuffix, out IReadOnlyList<ContentRecordDocument<T>> made, IReadOnlyCollection<string>? droppedKeys = null)
        where T : class
    {
        made = [];
        var lines = text.Split('\n').Select(static line => line.TrimEnd('\r')).Select((line, index) => (Line: line, Number: index + 1)).Where(static line => line.Line.Trim().Length > 0).ToList();
        if (lines.Count > 0 && HeaderTableOf(lines[0].Line) is { } headerTable)
        {
            if (headerTable != table.TableName)
            {
                return TableNamed(headerTable) is { } other
                    ? $"These are {headerTable} records: paste them in the {other.TabTitle} tab."
                    : $"These are {headerTable} records, not {table.TableName}.";
            }

            lines.RemoveAt(0);
        }

        if (lines.Count == 0)
        {
            return "The clipboard holds no records.";
        }

        var namesGiven = new HashSet<string>(StringComparer.Ordinal);
        var jsons = new List<string>(lines.Count);
        foreach (var (line, number) in lines)
        {
            JsonObject? record;
            try
            {
                record = JsonNode.Parse(line, documentOptions: ContentTableFiles.NoRepeatedKeys) as JsonObject;
            }
            catch (JsonException)
            {
                record = null;
            }

            if (record is null)
            {
                return $"Line {number} isn't a record: nothing pasted.";
            }

            var name = record[nameKey] is JsonValue value && value.TryGetValue<string>(out var held) && held.Length > 0 ? held : Singular(table.TableName);
            MakeCopy(record, table, name, nameKey, copySuffix, namesGiven, droppedKeys);
            var json = record.ToJsonString();
            if (table.Decode(json, out var failure) is null)
            {
                return $"Line {number} isn't {Article(Singular(table.TableName))}: {failure} Nothing pasted.";
            }

            jsons.Add(json);
        }

        if (NewRefusal(table, jsons.Count) is { } limit)
        {
            return limit;
        }

        made = table.CreateNew(jsons, $"Paste {CountText(table, jsons.Count)}");
        return null;
    }

    /// <summary>Makes record, another's line, a copy of it for table: a new Guid and an unused name (name and copySuffix, at nameKey, unused by namesGiven too, which then holds it), with neither "off" nor "rep" nor any of droppedKeys.</summary>
    /// <returns>The copy's Guid.</returns>
    public static Guid MakeCopy<T>(JsonObject record, ContentEditingTable<T> table, string name, string nameKey, string copySuffix, HashSet<string> namesGiven, IReadOnlyCollection<string>? droppedKeys)
        where T : class
    {
        var id = Guid.NewGuid();
        var unusedName = table.UnusedName(name + copySuffix, namesGiven);
        namesGiven.Add(unusedName);
        record[ContentTable.IdKey] = ContentGuid.Format(id);
        record[nameKey] = unusedName;
        record.Remove(ContentTable.DisabledKey);
        record.Remove(ContentTable.ReplacementKey);
        foreach (var key in droppedKeys ?? [])
        {
            record.Remove(key);
        }

        return id;
    }

    /// <summary>The table line names when it is a table's header line; null when it isn't one.</summary>
    private static string? HeaderTableOf(string line)
    {
        try
        {
            return JsonNode.Parse(line, documentOptions: ContentTableFiles.NoRepeatedKeys) is JsonObject header && header.ContainsKey(ContentTable.FormatKey) && header[ContentTable.TableKey] is JsonValue table && table.TryGetValue<string>(out var name) ? name : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Article(string noun) => noun.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(noun[0])) ? $"an {noun}" : $"a {noun}";

    /// <summary>"3 items": count records of table, as a step or status line counts them.</summary>
    public static string CountText(IContentEditingTable table, int count) => $"{count} {table.TableName.ToLowerInvariant()}";

    /// <summary>Takes every one of table's ids away as one step whose origin is the first; returns why it couldn't (DeleteRefusals, refused as a whole), or null once they are deleted.</summary>
    public string? Delete(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        Delete(table, ids, RefusalOf(DeleteRefusals(table, ids)), CountText(table, ids.Count));

    /// <summary>Disables every one of table's ids, with nothing in their places, as one step whose origin is the first; returns why it couldn't (DisableRefusals, refused as a whole), or null once they are disabled.</summary>
    public string? Disable(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        Disable(table, ids, replacement: null, RefusalOf(DisableRefusals(table, ids)), CountText(table, ids.Count));

    /// <summary>Disables every one of table's ids and every published record their plan cascades to (PlanDisable over them all), as one step; returns why it couldn't, or null once they are disabled.</summary>
    public string? DisableWithCascade(IContentEditingTable table, IReadOnlyList<Guid> ids, out int cascadedCount) =>
        DisableWithCascade(table, ids, RefusalOf(DisableRefusals(table, ids)), $"{CountText(table, ids.Count)} and what names them", out cascadedCount);

    /// <summary>Enables every one of table's ids as one step whose origin is the first; returns why it couldn't (EnableRefusals, refused as a whole), or null once they are enabled.</summary>
    public string? Enable(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        Enable(table, ids, RefusalOf(EnableRefusals(table, ids)), CountText(table, ids.Count));

    /// <summary>Puts every one of table's ids back as master has it, as one step whose origin is the first -- each master holds and that differs from it; returns how many it reverted.</summary>
    public int RevertToMaster(IContentEditingTable table, IReadOnlyList<(Guid Id, string MasterLine)> records)
    {
        if (records.Count == 0)
        {
            return 0;
        }

        ApplyStep($"Revert {CountText(table, records.Count)} to master", table, records[0].Id, [.. records.Select(record => (table, record.Id, (Action<EditableContentRecord>)(held => held.Restore(record.MasterLine))))], originFieldPath: null);
        return records.Count;
    }

    /// <summary>The path of a key at the top of a record, as a step names the field it changed.</summary>
    private static string FieldPathOf(string key) => ContentPath.Root.Key(key).Text;

    private void SetDisabled(EditableContentRecord record, Guid? replacement)
    {
        var schema = Types.GetValueCodec(record.ValueType).Schema;
        record.SetField(ContentPath.Root, schema, ContentTable.DisabledKey, JsonValue.Create(true));
        if (replacement is { } replacementId)
        {
            record.SetField(ContentPath.Root, schema, ContentTable.ReplacementKey, JsonValue.Create(ContentGuid.Format(replacementId)));
        }
        else
        {
            record.RemoveField(ContentPath.Root, ContentTable.ReplacementKey);
        }
    }

    /// <summary>Why a new record of tableName can't be made from a reference to it now -- the table makes none, or is at its limit (NewRefusal) -- or null when it can.</summary>
    public string? NewReferencedRefusal(string tableName) => TableNamed(tableName) switch
    {
        null or { NewRecords: null } => $"{tableName} records can't be made here.",
        var table => NewRefusal(table),
    };

    /// <summary>
    /// Makes a new record of tableName and points originTable's originId at it (pointAt, given the new record's id) as
    /// one step: undone, the reference is back as it was and the new record gone. Returns why it couldn't
    /// (NewReferencedRefusal, or a new record that doesn't decode -- then nothing changes and nothing is logged), or null
    /// with createdId the new record's.
    /// </summary>
    /// <param name="originFieldPath">The reference's field, which undo and redo go back to.</param>
    /// <param name="fieldsOf">The new record's fields given its name, when the reference needs other than its table's own; null for the table's.</param>
    public string? CreateReferenced(IContentEditingTable originTable, Guid originId, string tableName, Func<Guid, Action<EditableContentRecord>> pointAt, string originFieldPath, out Guid createdId, Func<string, JsonObject>? fieldsOf = null)
    {
        createdId = Guid.Empty;
        if (NewReferencedRefusal(tableName) is { } refusal)
        {
            return refusal;
        }

        var table = TableNamed(tableName)!;
        var json = table.NewRecordJson(out var id, out var name, fieldsOf);
        table.Restore(id, json);
        if (!table.Contains(id))
        {
            return $"The new {table.NewRecords!.SingularName} doesn't decode, so nothing was made: {json}";
        }

        var before = originTable.JsonOf(originId);
        originTable.Change(originId, pointAt(id));
        Log.Record(new ContentEditStep($"New {table.NewRecords!.SingularName} {name} for {originTable.NameOf(originId)}", originTable.TableName, originId,
            [new ContentEditChange(table.TableName, id, null, json), new ContentEditChange(originTable.TableName, originId, before, originTable.JsonOf(originId))],
            OriginFieldPath: originFieldPath));
        Log.SealMerging();
        createdId = id;
        return null;
    }

    /// <summary>Points originTable's originId at table's id through pointAt -- what Select does -- as one step whose field is fieldPath; returns why not when the origin can't be changed or id can't be chosen, else null.</summary>
    public string? SelectReferenced(IContentEditingTable originTable, Guid originId, IContentEditingTable table, Guid id, Action<EditableContentRecord> pointAt, string fieldPath, Func<Guid, string?>? refusalOf = null)
    {
        if (!originTable.Contains(originId) || originTable.IsDeleted(originId))
        {
            return $"What asked for it is gone from the {originTable.TabTitle} tab, so nothing was chosen.";
        }

        if (originTable.IsReadOnly(originId))
        {
            return $"{originTable.NameOf(originId)} is a mod's record, shown and never edited.";
        }

        if (!HoldsPlaceOf(fieldPath, originTable.JsonOf(originId)))
        {
            return $"{originTable.NameOf(originId)} no longer has the field that asked for it, so nothing was chosen. Cancel goes back to it.";
        }

        if (SelectRefusal(table, id, refusalOf) is { } refusal)
        {
            return refusal;
        }

        ApplyStep($"Select {table.NameOf(id)} for {originTable.NameOf(originId)}", originTable, originId, [(originTable, originId, pointAt)], fieldPath);
        return null;
    }

    /// <summary>Whether the record json is of still holds the object fieldPath is a key of -- an undo can take it away while a Select waits.</summary>
    private static bool HoldsPlaceOf(string fieldPath, string json) =>
        !ContentPath.TryParse(fieldPath, out var path) || path.IsRoot || new EditableContentRecord(string.Empty, typeof(object), json).Find(path.Parent) is JsonObject;

    /// <summary>Why table's id can't be chosen by a Select -- deleted, disabled, or refused by what asked (refusalOf); null when it can.</summary>
    public static string? SelectRefusal(IContentEditingTable table, Guid id, Func<Guid, string?>? refusalOf = null) =>
        !table.Contains(id) || table.IsDeleted(id) ? $"{table.NameOf(id)} is deleted: restore it first, or choose another."
        : table.IsDisabled(id) ? $"{table.NameOf(id)} is disabled: the game loads what replaces it. Enable it first, or choose another."
        : refusalOf?.Invoke(id);

    /// <summary>Applies each change to its record, in order, as one step of the log whose origin is originTable's originId.</summary>
    private void ApplyStep(string description, IContentEditingTable originTable, Guid originId, IReadOnlyList<(IContentEditingTable Table, Guid Id, Action<EditableContentRecord> Change)> changes, string? originFieldPath)
    {
        var recorded = new List<ContentEditChange>();
        foreach (var (table, id, change) in changes)
        {
            var before = table.JsonOf(id);
            table.Change(id, change);
            recorded.Add(new ContentEditChange(table.TableName, id, before, table.JsonOf(id)));
        }

        Log.Record(new ContentEditStep(description, originTable.TableName, originId, recorded, OriginFieldPath: originFieldPath));
        Log.SealMerging();
    }

    /// <summary>The name of tableName's id when it is held, disabled, and its replacements end in nothing (or come back round); null otherwise.</summary>
    public string? ResolvesToNothing(string tableName, Guid id)
    {
        if (TableNamed(tableName) is not { } table || !table.IsDisabled(id))
        {
            return null;
        }

        var visited = new HashSet<Guid>();
        for (Guid? current = id; current is { } currentId; current = table.ReplacementOf(currentId))
        {
            if (!table.Contains(currentId) || !table.IsDisabled(currentId))
            {
                return null;
            }

            if (!visited.Add(currentId))
            {
                break;
            }
        }

        return table.NameOf(id);
    }

    /// <summary>Why replacement can't replace table's id: it isn't a published record of the table, or following replacements from it comes back to id; null when it can.</summary>
    public string? ReplacementProblem(IContentEditingTable table, Guid id, Guid replacement)
    {
        if (!table.Contains(replacement))
        {
            return $"Replaced by {ContentGuid.Format(replacement)}, which no {Singular(table.TableName)} is.";
        }

        if (!table.IsPublished(replacement))
        {
            return $"Replaced by {table.NameOf(replacement)}, which isn't published.";
        }

        var chain = new List<string> { table.NameOf(id) };
        var visited = new HashSet<Guid> { id };
        for (Guid? current = replacement; current is { } currentId; current = table.IsDisabled(currentId) ? table.ReplacementOf(currentId) : null)
        {
            chain.Add(table.NameOf(currentId));
            if (!visited.Add(currentId))
            {
                return $"Replacements come back round: {string.Join(" -> ", chain)}.";
            }
        }

        return null;
    }

    /// <summary>Saves every record that changed to Drafts (Save), or tries to publish it (Publish) -- or only the records named -- and starts a rebuild when anything was written; an empty report when this workspace saves nothing.</summary>
    public ContentSaveReport Save(IReadOnlySet<ContentRecordKey>? only, bool publishes)
    {
        if (saving is null)
        {
            return ContentSaveReport.Failed("Nothing is saved here.");
        }

        var report = new ContentSaver(saving.Source, _tables).Save(only, publishes);
        if (report.Results.Count > 0 || report.RemovedCount > 0 || report.RefusedRemovals.Count > 0)
        {
            RequestRebuild();
        }

        var savedBesideContent = new List<string>();
        var failures = new List<string>();
        if (report.WriteFailure is { } recordsFailure)
        {
            failures.Add(recordsFailure);
        }

        foreach (var kept in KeptBesideContent)
        {
            kept.ForgetRecordsGone(IsGoneForGood);
            var isUnsaved = kept.IsKept && kept.HasUnsavedChanges;
            if (kept.Write() is { } failure)
            {
                failures.Add(failure);
            }
            else if (isUnsaved)
            {
                savedBesideContent.Add(kept.Name);
            }
        }

        return report with { SavedBesideContent = savedBesideContent, WriteFailure = failures.Count == 0 ? null : string.Join(" ", failures) };
    }

    /// <summary>Whether tableName is held and has id no more, deleted or not: its deletion was made final.</summary>
    private bool IsGoneForGood(string tableName, Guid id) =>
        TableNamed(tableName) is { } table && !table.Contains(id) && !table.IsDeleted(id);

    /// <summary>Starts building a session over what is saved, on a worker; while one builds, another is started once it finishes.</summary>
    public void RequestRebuild()
    {
        if (saving is null)
        {
            return;
        }

        if (_rebuild is not null)
        {
            _isRebuildPending = true;
            return;
        }

        _rebuild = Task.Run(saving.BuildSession);
    }

    /// <summary>The rebuilt session once the latest rebuild is built -- on the main thread, between frames; null while none has finished, and failure set when it threw. Swap it in with ReplaceSession.</summary>
    public GameSession? TakeRebuiltSession(out string? failure)
    {
        failure = null;
        if (_rebuild is not { IsCompleted: true } rebuild)
        {
            return null;
        }

        _rebuild = null;
        if (_isRebuildPending)
        {
            _isRebuildPending = false;
            RequestRebuild();
            return null;
        }

        if (rebuild.IsFaulted)
        {
            failure = rebuild.Exception?.GetBaseException().Message;
            return null;
        }

        return rebuild.Result;
    }

    /// <summary>Makes rebuilt the session every table is checked against and every tab reads, then raises SessionReplaced.</summary>
    public void ReplaceSession(GameSession rebuilt)
    {
        Session = rebuilt;
        _references = null;
        _origins = null;
        _checks = null;
        _types = null;
        SessionVersion++;
        foreach (var table in _tables)
        {
            table.EvaluateAll();
        }

        SessionReplaced?.Invoke();
    }

    /// <summary>Undoes the latest step -- each record it changed put back, last first, so a record made in the step outlasts what named it -- and returns it; null when there is none.</summary>
    public ContentEditStep? Undo()
    {
        if (Log.Undo() is not { } step)
        {
            return null;
        }

        for (var index = step.Changes.Count - 1; index >= 0; index--)
        {
            var change = step.Changes[index];
            RestoreChange(change, change.Before);
        }

        return step;
    }

    /// <summary>Redoes the step undone last and returns it; null when there is none.</summary>
    public ContentEditStep? Redo()
    {
        if (Log.Redo() is not { } step)
        {
            return null;
        }

        foreach (var change in step.Changes)
        {
            RestoreChange(change, change.After);
        }

        return step;
    }

    /// <summary>"item" for Items, "immunity" for Immunities: one record of tableName, lower case.</summary>
    public static string Singular(string tableName)
    {
        var singular = tableName.EndsWith("ies", StringComparison.Ordinal) ? tableName[..^3] + "y"
            : tableName.EndsWith('s') ? tableName[..^1]
            : tableName;
        return singular.ToLowerInvariant();
    }

    /// <summary>A kind as the bottom panel's Kind column shows it: "Immunity" for "immunity".</summary>
    public static string KindColumnText(string kind) => kind.Length == 0 ? kind : char.ToUpperInvariant(kind[0]) + kind[1..];

    private static string DependentsText(IReadOnlyList<ContentDependent> dependents) =>
        dependents.Count <= 2 ? string.Join(" and ", dependents.Select(dependent => $"{dependent.Kind} {dependent.Name}")) : $"{dependents[0].Kind} {dependents[0].Name} and {dependents.Count - 1} more";

    /// <summary>Whether tableName holds id: a record held open, else one the session has; false for a table no record can name.</summary>
    public bool Exists(string tableName, Guid id)
    {
        if (TableNamed(tableName) is { } table)
        {
            return table.Contains(id);
        }

        if (tableName == GameContent.SpritesTable)
        {
            return Session.Content.HasSprite(id);
        }

        return SessionContentTables.Named(tableName) is { } sessionTable && sessionTable.NameOf(Session, id) is not null;
    }

    /// <summary>Every held record that differs from master and would load as it stands, by table file -- a Drafts layer over a build (HeldEditsLayerName) is how a preview built from the session's content shows the edits; empty when nothing differs.</summary>
    public IReadOnlyDictionary<string, string> HeldEditsFiles()
    {
        var textByPath = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var table in _tables)
        {
            if (table.HeldEditsText() is { } text)
            {
                textByPath[GameContent.FileNameOf(table.TableName)] = text;
            }
        }

        return textByPath;
    }

    /// <summary>The definition id stands for: a held record's as it last decoded -- a disabled one's replacement, as the game resolves it -- else (an aura, or a scroll's spell) the session's content.</summary>
    public bool TryResolve<T>(Guid id, [MaybeNullWhen(false)] out T value)
        where T : class
    {
        foreach (var table in _tables)
        {
            if (table.ValueType != typeof(T))
            {
                continue;
            }

            if (table.DefinitionOf(ContentReplacements.Follow(table, id)) is T held)
            {
                value = held;
                return true;
            }
        }

        if (typeof(T) == typeof(AuraDefinition) && Session.Content.AuraTable.TryLoad(id, out var aura))
        {
            value = (T)(object)aura;
            return true;
        }

        if (typeof(T) == typeof(ActionDefinition) && Session.Content.ActionTable.TryLoad(id, out var action))
        {
            value = (T)(object)action;
            return true;
        }

        if (typeof(T) == typeof(Game.Terrain.TerrainDefinition) && Session.Catalogs.Terrain.TryGet(id, out var terrain))
        {
            value = (T)(object)terrain;
            return true;
        }

        value = null;
        return false;
    }
}
