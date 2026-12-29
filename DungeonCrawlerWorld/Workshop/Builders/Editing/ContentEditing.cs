using Game.Bootstrap;
using Workshop;
using Workshop.Editing;
using Workshop.Notes;

namespace Builders.Editing;

/// <summary>What a tab shows of its table: whether it is open, and selecting a record in it.</summary>
public interface IContentTableView
{
    string TableName { get; }

    bool IsOpen { get; }

    void ShowRecord(Guid id, bool rebuildInspector);

    /// <summary>Selects every record of ids the tab holds, focused shown -- after a step that changed several.</summary>
    void ShowRecords(IReadOnlyList<Guid> ids, Guid focused, bool rebuildInspector);

    /// <summary>Takes the player to fieldPath of the record shown: opens what hides it and focuses its control.</summary>
    void FocusField(string fieldPath);
}

/// <summary>
/// The side of the workspace the tabs and the shell talk to: every command on records, saving, publishing, undo and redo,
/// each answered with what the status line says, and the session swapped in between frames.
/// </summary>
/// <remarks>
/// <para>
/// The workspace decides and does; this says what happened, puts back or commits text typed into the open tab's inspector
/// first (the field text the open tab attaches), and takes the player to what undo or redo changed: a tab already open
/// that shows a record of the step stays, with that record selected (the step's origin when it shows it); otherwise the
/// origin's tab opens on it.
/// </para>
/// <para>
/// A rebuilt session is swapped in in one order, here: first replaceSessionServices (the element factories whose windows
/// read the session), then the workspace's session, whose SessionReplaced reopens the tabs -- so no tab reopens onto a
/// window built over the old session.
/// </para>
/// </remarks>
/// <param name="replaceSessionServices">Rebinds what reads the session outside the tabs (window factories) to a rebuilt one, before any tab reopens.</param>
public sealed class ContentEditing(ContentWorkspace workspace, Action<GameSession>? replaceSessionServices = null)
{
    private readonly Dictionary<string, IContentTableView> _views = new(StringComparer.Ordinal);
    private IUncommittedFieldText? _fieldText;
    private readonly List<Action> _eachUpdate = [];
    private readonly List<IContentSaveCheck> _saveChecks = [];

    public ContentWorkspace Workspace { get; } = workspace;

    /// <summary>The "Select..." waiting for a record to be chosen on its table's tab; null when none is.</summary>
    public ContentReferencePick? PendingPick { get; private set; }

    /// <summary>Starts choosing a record for pick, replacing any pick still waiting.</summary>
    public void BeginPick(ContentReferencePick pick) => PendingPick = pick;

    /// <summary>Ends the waiting pick, chosen or cancelled.</summary>
    public void EndPick() => PendingPick = null;

    /// <summary>Runs update at the start of every Update, between frames: what follows the held records outside any tab (the Workshop's sprite manifest, HeldSprites).</summary>
    public void RunEachUpdate(Action update) => _eachUpdate.Add(update);

    /// <summary>Shows its table's records: the tab that edits it.</summary>
    public void RegisterView(IContentTableView view) => _views[view.TableName] = view;

    /// <summary>The open tab's inspector: what undo puts back and a save commits first, until DetachFieldText.</summary>
    public void AttachFieldText(IUncommittedFieldText fieldText) => _fieldText = fieldText;

    public void DetachFieldText(IUncommittedFieldText fieldText)
    {
        if (ReferenceEquals(_fieldText, fieldText))
        {
            _fieldText = null;
        }
    }

    /// <summary>Commits text typed in the open tab's inspector, so what looks for changes sees it.</summary>
    public void CommitTypedText() => _fieldText?.CommitUncommitted();

    /// <summary>Whether a field of the open tab's inspector holds focus.</summary>
    public bool IsFieldFocused => _fieldText?.IsFieldFocused == true;

    /// <summary>Asks check before every save and publish that goes through the ...Checked methods.</summary>
    public void AddSaveCheck(IContentSaveCheck check) => _saveChecks.Add(check);

    /// <summary>Save, once the save checks have been asked: a question when any finds something, whose OK marks what they found TODO and then saves.</summary>
    public WorkshopSaveOutcome SaveChecked() => Checked(only: null, publishes: false, Save);

    /// <summary>PublishAll, once the save checks have been asked; see SaveChecked.</summary>
    public WorkshopSaveOutcome PublishAllChecked() => Checked(only: null, publishes: true, PublishAll);

    /// <summary>Publish of table's id, once the save checks have been asked of it; see SaveChecked.</summary>
    public WorkshopSaveOutcome PublishChecked(IContentEditingTable table, Guid id) =>
        Checked(new HashSet<ContentRecordKey> { new(table.TableName, id) }, publishes: true, () => Publish(table, id));

    /// <summary>SaveAsDraft of table's id, once the save checks have been asked of it; see SaveChecked.</summary>
    public WorkshopSaveOutcome SaveAsDraftChecked(IContentEditingTable table, Guid id) =>
        Checked(new HashSet<ContentRecordKey> { new(table.TableName, id) }, publishes: false, () => SaveAsDraft(table, id));

    /// <summary>Whether a save's question is open and not yet answered: every checked save is refused until it is.</summary>
    public bool IsAsking { get; private set; }

    private WorkshopSaveOutcome Checked(IReadOnlySet<ContentRecordKey>? only, bool publishes, Func<string> save)
    {
        if (IsAsking)
        {
            return WorkshopSaveOutcome.Done("Answer the question that is open first.");
        }

        _fieldText?.CommitUncommitted();
        if (!Workspace.CanSave)
        {
            return WorkshopSaveOutcome.Done(save());
        }

        var results = _saveChecks.Select(check => check.Check(only)).OfType<ContentSaveCheckResult>().ToList();
        if (results.Count == 0)
        {
            return WorkshopSaveOutcome.Done(save());
        }

        var verb = publishes ? "Publish" : "Save";
        var marks = results.SelectMany(static result => result.Marks).ToList();
        var question = new WorkshopQuestion(
            $"{verb} {string.Join(" and ", results.Select(static result => result.Subject))}?",
            $"{string.Join(" ", results.Select(static result => result.Message))} {WorkshopQuestionDialog.ConfirmLabel} marks them TODO and {(publishes ? "publishes" : "saves")}.",
            [.. marks.Select(static mark => mark.Row)],
            () =>
            {
                IsAsking = false;
                Workspace.Mark(string.Join("; ", results.Select(static result => result.StepDescription)), marks[0].Table.TableName, marks[0].Id,
                    [.. marks.Select(static mark => (mark.Table.TableName, mark.Id, (WorkshopNote?)mark.Note))]);
                return save();
            })
        {
            CancelledStatus = publishes ? "Nothing published." : "Nothing saved.",
            Answered = () => IsAsking = false,
        };
        IsAsking = true;
        return WorkshopSaveOutcome.Asks(question);
    }

    /// <summary>Saves every record that changed to Drafts, master untouched, and records each deletion there, asking no save check (SaveChecked asks them).</summary>
    public string Save()
    {
        _fieldText?.CommitUncommitted();
        if (!Workspace.CanSave)
        {
            return "Nothing is saved here.";
        }

        var report = Workspace.Save(only: null, publishes: false);
        return report.IsEmpty ? "Nothing to save." : Describe(report);
    }

    /// <summary>Tries to publish every record that changed and every draft, and every deletion (Ctrl+Shift+S): what fails or names a draft is saved to Drafts instead.</summary>
    public string PublishAll()
    {
        _fieldText?.CommitUncommitted();
        if (!Workspace.CanSave)
        {
            return "Nothing is saved here.";
        }

        var report = Workspace.Save(only: null, publishes: true);
        return report.IsEmpty ? "Nothing to publish." : Describe(report);
    }

    /// <summary>Tries to publish id alone -- its deletion, when it is deleted; when anything keeps it out of master, it is saved to Drafts instead, with why.</summary>
    public string Publish(IContentEditingTable table, Guid id)
    {
        _fieldText?.CommitUncommitted();
        if (!Workspace.CanSave)
        {
            return "Nothing is saved here.";
        }

        var name = table.NameOf(id);
        var isDeletion = table.IsDeleted(id);
        var key = new ContentRecordKey(table.TableName, id);
        var report = Workspace.Save(new HashSet<ContentRecordKey> { key }, publishes: true);
        if (report.WriteFailure is { } failure)
        {
            return failure;
        }

        if (isDeletion)
        {
            return !table.IsDeleted(id)
                ? $"Deleted {name} for good."
                : $"Not deleted from master, the deletion saved as a draft: {string.Join(" ", report.RefusedRemovals.GetValueOrDefault(key) ?? [])}";
        }

        return report.Results.FirstOrDefault(result => result.TableName == key.TableName && result.Id == key.Id) is { Destination: ContentSaveDestination.Drafts } drafted
            ? $"Not published, saved as a draft: {(drafted.Reasons.Count > 0 ? string.Join(" ", drafted.Reasons) : "it has errors -- see the Error List.")}"
            : $"Published {name}.";
    }

    /// <summary>Saves id alone to Drafts -- its deletion, when it is deleted; a master record keeps its published line.</summary>
    public string SaveAsDraft(IContentEditingTable table, Guid id)
    {
        _fieldText?.CommitUncommitted();
        if (!Workspace.CanSave)
        {
            return "Nothing is saved here.";
        }

        var name = table.NameOf(id);
        var isDeletion = table.IsDeleted(id);
        var report = Workspace.Save(new HashSet<ContentRecordKey> { new(table.TableName, id) }, publishes: false);
        if (report.WriteFailure is { } failure)
        {
            return failure;
        }

        if (isDeletion)
        {
            return table.IsDeleted(id) ? $"Saved the deletion of {name} as a draft." : $"Deleted {name} for good.";
        }

        return $"Saved {name} as a draft.";
    }

    /// <summary>Deletes id, when the workspace allows it.</summary>
    public string Delete(IContentEditingTable table, Guid id)
    {
        var name = table.NameOf(id);
        var isPublished = table.IsPublished(id);
        if (Workspace.Delete(table, id) is { } refusal)
        {
            return $"Can't delete {name}: {refusal}";
        }

        return isPublished ? $"Deleted {name}: publishing takes it out of master."
            : table.IsDeleted(id) ? $"Deleted {name}: saving takes it out of Drafts."
            : $"Deleted {name}.";
    }

    /// <summary>Disables id, replaced by replacement or by nothing, when the workspace allows it.</summary>
    public string Disable(IContentEditingTable table, Guid id, Guid? replacement)
    {
        var name = table.NameOf(id);
        var refusal = Workspace.Disable(table, id, replacement);
        return DisabledText(refusal, replacement is { } replacementId ? $"{name}, replaced by {table.NameOf(replacementId)}" : name);
    }

    /// <summary>Disables id and every published record that names it, in turn, when the workspace allows it.</summary>
    public string DisableWithCascade(IContentEditingTable table, Guid id)
    {
        var name = table.NameOf(id);
        var refusal = Workspace.DisableWithCascade(table, id, out var cascadedCount);
        return DisabledText(refusal, $"{name} and {cascadedCount} more");
    }

    /// <summary>Publish of every one of table's ids, once the save checks have been asked of them all -- one question for the set; see SaveChecked.</summary>
    public WorkshopSaveOutcome PublishChecked(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        Checked(KeysOf(table, ids), publishes: true, () => Save(table, ids, publishes: true));

    /// <summary>SaveAsDraft of every one of table's ids, once the save checks have been asked of them all; see SaveChecked.</summary>
    public WorkshopSaveOutcome SaveAsDraftChecked(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        Checked(KeysOf(table, ids), publishes: false, () => Save(table, ids, publishes: false));

    private static HashSet<ContentRecordKey> KeysOf(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        [.. ids.Select(id => new ContentRecordKey(table.TableName, id))];

    /// <summary>Publishes or saves to Drafts table's ids alone, deletions included, as one save.</summary>
    private string Save(IContentEditingTable table, IReadOnlyList<Guid> ids, bool publishes)
    {
        _fieldText?.CommitUncommitted();
        if (!Workspace.CanSave)
        {
            return "Nothing is saved here.";
        }

        var report = Workspace.Save(KeysOf(table, ids), publishes);
        return report.IsEmpty ? (publishes ? "Nothing to publish." : "Nothing to save.") : Describe(report);
    }

    /// <summary>Deletes every one of table's ids as one step, when the workspace allows it for them all.</summary>
    public string Delete(IContentEditingTable table, IReadOnlyList<Guid> ids)
    {
        var count = ContentWorkspace.CountText(table, ids.Count);
        return Workspace.Delete(table, ids) is { } refusal ? $"Can't delete {count}: {refusal}" : $"Deleted {count}: saving or publishing takes them out.";
    }

    /// <summary>Disables every one of table's ids, with nothing in their places, as one step, when the workspace allows it for them all.</summary>
    public string Disable(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        DisabledText(Workspace.Disable(table, ids), ContentWorkspace.CountText(table, ids.Count));

    private static string DisabledText(string? refusal, string what) => refusal is null ? $"Disabled {what}." : $"Not disabled: {refusal}";

    private static string EnabledText(string? refusal, string what) => refusal is null ? $"Enabled {what}." : $"Not enabled: {refusal}";

    /// <summary>Disables every one of table's ids and every published record that names them, in turn, as one step, when the workspace allows it.</summary>
    public string DisableWithCascade(IContentEditingTable table, IReadOnlyList<Guid> ids)
    {
        var count = ContentWorkspace.CountText(table, ids.Count);
        var refusal = Workspace.DisableWithCascade(table, ids, out var cascadedCount);
        return DisabledText(refusal, $"{count} and {cascadedCount} more");
    }

    /// <summary>Enables every one of table's ids as one step, when the workspace allows it for them all.</summary>
    public string Enable(IContentEditingTable table, IReadOnlyList<Guid> ids) =>
        EnabledText(Workspace.Enable(table, ids), ContentWorkspace.CountText(table, ids.Count));

    public string Enable(IContentEditingTable table, Guid id)
    {
        var name = table.NameOf(id);
        return EnabledText(Workspace.Enable(table, id), name);
    }

    /// <summary>Puts back typed text if there is any, else undoes the latest step and takes the player to it -- through navigator, when another tab must open.</summary>
    public string Undo(TabNavigator? navigator)
    {
        if (_fieldText?.RevertUncommitted() == true)
        {
            return "Put back what was typed.";
        }

        if (Workspace.Undo() is not { } step)
        {
            return "Nothing to undo.";
        }

        TakeThePlayerTo(step, navigator);
        return $"Undid {step.Description}: {Count(step)}.";
    }

    /// <summary>Redoes the step undone last and takes the player to it.</summary>
    public string Redo(TabNavigator? navigator)
    {
        CommitTypedText();
        if (Workspace.Redo() is not { } step)
        {
            return "Nothing to redo.";
        }

        TakeThePlayerTo(step, navigator);
        return $"Redid {step.Description}: {Count(step)}.";
    }

    /// <summary>Swaps in a rebuilt session once it is built -- between frames, on the main thread; returns a status line when something finished.</summary>
    public string? Update()
    {
        foreach (var update in _eachUpdate)
        {
            update();
        }

        if (Workspace.TakeRebuiltSession(out var failure) is not { } rebuilt)
        {
            return failure is null ? null : $"Rebuilding failed: {failure}";
        }

        CommitTypedText();
        replaceSessionServices?.Invoke(rebuilt);
        Workspace.ReplaceSession(rebuilt);
        return "Rebuilt.";
    }

    /// <summary>The open tab when it shows a record of the step (the origin if it is one of them), else the origin's tab -- always a record the step left in place, never one it took away (a New undone) -- with the control of the field the step changed focused, when the record shown is its origin. A step on folders alone, with no record moved, opens their tab.</summary>
    private void TakeThePlayerTo(ContentEditStep step, TabNavigator? navigator)
    {
        foreach (var change in step.Changes)
        {
            if (_views.GetValueOrDefault(TableNameOf(change)) is { IsOpen: true } openView && Workspace.TableNamed(TableNameOf(change)) is { } openTable && ShownRecordOf(step, openTable) is { } shown)
            {
                var stepRecords = RecordsOf(step, openTable);
                if (stepRecords.Count > 1)
                {
                    openView.ShowRecords(stepRecords, shown, rebuildInspector: true);
                }
                else
                {
                    openView.ShowRecord(shown, rebuildInspector: true);
                }

                if (FieldPathShownFor(step, openTable, shown) is { } fieldPath)
                {
                    openView.FocusField(fieldPath);
                }

                return;
            }
        }

        if (Workspace.TableNamed(step.OriginTableName) is { } originTable && ShownRecordOf(step, originTable) is { } origin)
        {
            navigator?.RequestOpenRecord(originTable.TabTitle, origin, FieldPathShownFor(step, originTable, origin));
        }
        else if (step.Changes.All(change => Workspace.KeeperOf(change) is not null) && _views.GetValueOrDefault(step.OriginTableName) is { IsOpen: false } && Workspace.TableNamed(step.OriginTableName) is { } folderedTable)
        {
            navigator?.RequestOpenTab(folderedTable.TabTitle);
        }
    }

    /// <summary>The field the step changed, when the record shown is the step's origin; null otherwise (another record of the step has no field of its own named).</summary>
    private static string? FieldPathShownFor(ContentEditStep step, IContentEditingTable table, Guid shown) =>
        step.OriginTableName == table.TableName && step.OriginRecordId == shown ? step.OriginFieldPath : null;

    /// <summary>The table change is to -- a TODO mark's or a folder's, the table of the records it is about.</summary>
    private string TableNameOf(ContentEditChange change) => Workspace.KeeperOf(change)?.TableOf(change.TableName) ?? change.TableName;

    /// <summary>Every record of the step that table holds (a record the step took away left out), once each, in the step's order.</summary>
    private IReadOnlyList<Guid> RecordsOf(ContentEditStep step, IContentEditingTable table) =>
        [.. step.Changes.Where(change => TableNameOf(change) == table.TableName && table.Contains(change.RecordId)).Select(static change => change.RecordId).Distinct()];

    /// <summary>The step's origin when table holds it, else the first of the step's records table holds; null for none.</summary>
    private Guid? ShownRecordOf(ContentEditStep step, IContentEditingTable table)
    {
        if (step.OriginTableName == table.TableName && table.Contains(step.OriginRecordId))
        {
            return step.OriginRecordId;
        }

        foreach (var change in step.Changes)
        {
            if (TableNameOf(change) == table.TableName && table.Contains(change.RecordId))
            {
                return change.RecordId;
            }
        }

        return null;
    }

    /// <summary>"1 item, 2 actions, 3 TODO marks": how many records of each table, marks and folders the step changed; what became of a record's folder isn't counted when the record itself is.</summary>
    private string Count(ContentEditStep step)
    {
        var records = step.Changes.Where(change => Workspace.KeeperOf(change) is null).ToList();
        var recordKeys = records.Select(static change => (change.TableName, change.RecordId)).ToHashSet();
        IEnumerable<string> counts =
        [
            .. records.GroupBy(static change => change.TableName).Select(static group => $"{group.Count()} {(group.Count() == 1 ? ContentWorkspace.Singular(group.Key) : group.Key.ToLowerInvariant())}"),
            .. step.Changes
                .Where(change => Workspace.KeeperOf(change) is not null && !recordKeys.Contains((TableNameOf(change), change.RecordId)))
                .GroupBy(change => Workspace.KeeperOf(change)!)
                .Select(static group => group.Key.CountText([.. group])),
        ];
        return string.Join(", ", counts);
    }

    /// <summary>"Saved 1 to master, 1 to Drafts; removed 1." -- after why a table couldn't be written, when one couldn't.</summary>
    private static string Describe(ContentSaveReport report)
    {
        if (report.WriteFailure is { } failure)
        {
            return report.Results.Count == 0 && report.RemovedCount == 0 ? failure : $"{failure} Before it: {DescribeSaved(report)}";
        }

        return DescribeSaved(report);
    }

    private static string DescribeSaved(ContentSaveReport report)
    {
        if (report.Results.Count == 0 && report.RemovedCount == 0 && report.RefusedRemovals.Count == 0)
        {
            return $"Saved {string.Join(" and ", report.SavedBesideContent.Select(static name => $"the {name}"))}.";
        }

        var parts = new List<string>();
        var toMaster = report.Results.Count(result => result.Destination == ContentSaveDestination.Master);
        var toDrafts = report.Results.Count - toMaster;
        if (toMaster > 0)
        {
            parts.Add($"{toMaster} to master");
        }

        if (toDrafts > 0)
        {
            parts.Add($"{toDrafts} to Drafts");
        }

        var saved = parts.Count > 0 ? $"Saved {string.Join(", ", parts)}" : "Saved";
        var removed = report.RemovedCount > 0 ? $"; removed {report.RemovedCount}" : string.Empty;
        var kept = report.RefusedRemovals.Count > 0 ? $"; kept {report.RefusedRemovals.Count} deletion(s) in Drafts -- see the Error List" : string.Empty;
        return $"{saved}{removed}{kept}. Rebuilding.";
    }
}
