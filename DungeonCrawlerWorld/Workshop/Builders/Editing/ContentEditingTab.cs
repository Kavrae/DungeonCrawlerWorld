using System.Text.Json.Nodes;
using Builders.Browsing;
using Engine.Content;
using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI.Details;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Fields;
using UIEngine.UI.Filtering;
using Workshop;
using Workshop.Editing;
using Workshop.Notes;

namespace Builders.Editing;

/// <summary>A tab that edits one table: every record the Workshop holds in a browser, the selected one's fields in the inspector, generated from its schema, its preview as it reads now, and what it uses and is used by.</summary>
/// <remarks>
/// <para>
/// Everything but what is the table's own: a tab for a table is its title, nouns, browser sections, row look, preview and
/// a new record's starting fields (ItemsTab). Each edit is applied through the workspace's undo log, and the record is
/// evaluated again -- its values checked, decoded through the real codec and the definition checked -- before the preview
/// shows it. A record that doesn't decode keeps its last good preview, with why above the inspector. A mod's record is
/// shown, never edited.
/// </para>
/// <para>
/// Over the inspector, and on a row's right-click menu, are what can be done to the record: Publish (to master, or to
/// Drafts with its reasons when anything keeps it out), Save as Draft, Disable or Enable (a published record; asking, when
/// anything names it, between a replacement and a cascade), Duplicate (an unsaved copy), Delete (a draft freely; a master
/// record only while nothing names it). A row reads "*" while unsaved, then Disabled (greyed, with what replaces it),
/// Draft and "(!)" for errors. The tab reopens on the workspace's session whenever it is rebuilt.
/// </para>
/// <para>
/// A deleted record stays listed, greyed and Deleted, until its deletion is final -- a master record's once published, a
/// draft's once saved -- and is then gone. Until then it is shown but not edited, and Restore, in Delete's place, brings
/// it back.
/// </para>
/// </remarks>
public abstract class ContentEditingTab<T, TPreview> : RecordBrowserTab<ContentRecordDocument<T>, TPreview>, IWorkshopEditingTab, IContentTableView
    where T : class
    where TPreview : Window
{
    private const string LastGoodSuffix = " (last good)";
    private const string CopySuffix = " copy";
    private const float DisableDialogWidth = 560f;
    private const float DisableDialogHeight = 280f;

    private readonly ContentInspector _inspector;

    private Window? _inspectorHost;
    private IReadOnlyList<WorkshopProblem> _problems = [];
    private int _problemsBuiltForVersion = -1;
    private bool _isRefreshRequested;

    protected ContentEditingTab(ContentEditingTable<T> table, ContentEditing editing, IContentInspectorSource inspectorSource, ElementPoolService elementPool)
    {
        Table = table;
        Editing = editing;
        _inspector = new ContentInspector(elementPool, editing.Workspace.Types, inspectorSource, element => Context.FocusElement(element));
        _inspector.EditRequested += OnEditRequested;
        _inspector.NewReferenceRequested += OnNewReferenceRequested;
        _inspector.SelectReferenceRequested += OnSelectReferenceRequested;
        _inspector.ComparisonOf = record => SelectedRecord is { } document && ReferenceEquals(document.Record, record) ? MasterComparisonOf(document) : null;
        Table.DocumentChanged += OnDocumentChanged;
        Table.DocumentRemoved += OnDocumentRemoved;
        editing.RegisterView(this);
        editing.Workspace.SessionReplaced += Reopen;
    }

    protected ContentEditingTable<T> Table { get; }

    protected ContentEditing Editing { get; }

    protected ContentWorkspace Workspace => Editing.Workspace;

    /// <summary>The path of the inspector's field that holds focus; null when none does.</summary>
    protected ContentPath? InspectorFocusedPath => _inspector.FocusedPath;

    /// <summary>One record of the table, lower case ("item").</summary>
    protected abstract string SingularName { get; }

    /// <summary>The key of a record's name, which a duplicate's is written to.</summary>
    protected abstract string NameKey { get; }

    /// <summary>The keys a copy -- Duplicate or Paste -- leaves out, besides "off" and "rep": what makes a record the one it is (an action's Core); none by default.</summary>
    protected virtual IReadOnlyCollection<string> KeysCopiesDrop => [];

    /// <summary>The browser's sections over definitions, filtered by search.</summary>
    protected abstract IReadOnlyList<RecordBrowserSection<T>> SectionsOf(IEnumerable<T> definitions, string search);

    /// <summary>How definition's row reads, before the markers.</summary>
    protected abstract RecordRowAppearance LookOf(T definition);

    /// <summary>Shows definition in the preview, every row built to contentWidth.</summary>
    protected abstract void ShowDefinition(TPreview preview, T definition, float contentWidth);

    /// <summary>What a column of Compare Previews shows for definition: the preview's own content, built a section at a time beside the other versions'.</summary>
    protected abstract IDetailsContent DetailsContentOf(T definition);

    /// <summary>What every element the tab builds takes.</summary>
    protected ElementServices ElementServices => Context.UiEngine.ElementServices;

    protected override string BrowserTitle => BrowserTitleSuffix is { } suffix ? Title + suffix : $"{Title} ({Table.Documents.Count})";

    /// <summary>A table with a limit: how many of it a game would hold, over the limit (" 12/256").</summary>
    protected override string? BrowserTitleSuffix => Table.Capacity is { } capacity ? $" {Table.CountTowardCapacity}/{capacity}" : null;

    protected override bool HasInspector => true;

    /// <summary>Whether the browser lists the table's records in the user's own folders (ContentWorkspace.Folders) rather than under headings; false by default.</summary>
    protected virtual bool HasFolders => false;

    private RecordBrowserFolders? _folders;

    protected sealed override RecordBrowserFolders? Folders => !HasFolders ? null
        : _folders ??= new RecordBrowserFolders(Workspace.Folders.For(Table.TableName), new RecordFolderEdits(Workspace, Table, status => Context.Status.Show(status)));

    protected override string? NewRecordLabel => "New";

    protected override string? NewRecordTooltip => Table.Capacity is { } capacity
        ? $"Make a new {SingularName}: Ctrl+S saves it as a draft, Publish puts it in master. A game holds at most {capacity}, counted in the title -- a save's crafted {Table.TableName.ToLowerInvariant()} among them, which the count can't see, so a game can reach the limit with fewer."
        : $"Make a new {SingularName}: Ctrl+S saves it as a draft, Publish puts it in master";

    protected override string? NewRecordRefusal => Workspace.NewRefusal(Table);

    protected override IEnumerable<ContentRecordDocument<T>> AllRecords => [.. Table.Documents, .. Table.DeletedDocuments];

    /// <summary>Show only, the table's own groups (TableFilterGroups), then Source: master and each mod that supplied a record of the table.</summary>
    protected override IReadOnlyList<ListFilterGroup<ContentRecordDocument<T>>> FilterGroups =>
    [
        ContentRecordFilters.ShowOnly(Table),
        .. TableFilterGroups,
        RecordFilterGroups.Source(AllRecords, static document => document.ModName),
    ];

    /// <summary>The table's own filter groups, between Show only and Source -- none by default.</summary>
    protected virtual IReadOnlyList<ListFilterGroup<ContentRecordDocument<T>>> TableFilterGroups => [];

    protected override Guid IdOf(ContentRecordDocument<T> document) => document.Id;

    public bool HasUnsavedChanges => Table.HasChanges;

    public int ProblemsVersion => Table.ProblemsVersion;

    public IReadOnlyList<WorkshopProblem> Problems
    {
        get
        {
            if (_problemsBuiltForVersion != Table.ProblemsVersion)
            {
                _problemsBuiltForVersion = Table.ProblemsVersion;
                _problems = [.. Table.Problems()];
            }

            return _problems;
        }
    }

    public IReadOnlyList<WorkshopPendingRecord> PendingPublish
    {
        get
        {
            if (_pendingBuiltForVersion != Table.ProblemsVersion)
            {
                _pendingBuiltForVersion = Table.ProblemsVersion;
                _pendingPublish = [.. Table.PendingPublish()];
            }

            return _pendingPublish;
        }
    }

    private IReadOnlyList<WorkshopPendingRecord> _pendingPublish = [];
    private int _pendingBuiltForVersion = -1;

    /// <summary>The TODO marks' version the rows and commands were last refreshed for.</summary>
    private int _marksShownVersion;

    bool IContentTableView.IsOpen => IsOpen;

    string IContentTableView.TableName => Table.TableName;

    /// <summary>A record with only its starting fields, named "New {singular}", numbered past any already called that -- made through the workspace's log, so undo takes it away.</summary>
    protected override ContentRecordDocument<T>? CreateNewRecord()
    {
        var json = Table.NewRecordJson(out _, out var name);
        return Table.CreateNew(json, $"New {SingularName} {name}");
    }

    protected override IReadOnlyList<RecordBrowserSection<ContentRecordDocument<T>>> BuildSections(string search)
    {
        var documentsByDefinition = new Dictionary<T, ContentRecordDocument<T>>(ReferenceEqualityComparer.Instance);
        foreach (var document in AllRecords)
        {
            documentsByDefinition.TryAdd(document.LastGood, document);
        }

        return [.. SectionsOf(documentsByDefinition.Keys, search)
            .Select(section => new RecordBrowserSection<ContentRecordDocument<T>>(section.Heading, [.. section.Records.Select(definition => documentsByDefinition[definition])]))];
    }

    protected override RecordRowAppearance AppearanceOf(ContentRecordDocument<T> document)
    {
        var look = LookOf(document.LastGood);
        var state = Table.StateOf(document);
        var replacementName = document.Replacement is { } replacement ? Table.NameOf(replacement) : null;
        return look with
        {
            Name = LabelOf(document, look.Name),
            Markers = ContentRecordMarkers.Of(state, replacementName, Workspace.Marks.Find(Table.TableName, document.Id)?.NotesText),
            IsDimmed = ContentRecordMarkers.IsDimmed(state),
        };
    }

    /// <summary>name, then the mod that supplied the record ("[ExampleMod]"), or the mod the game loads in its place ("[replaced by ExampleMod]").</summary>
    private string LabelOf(ContentRecordDocument<T> document, string name) =>
        document.ReplacedInGameBy is { } mod ? $"{name} [replaced by {mod}]" : Workspace.Origins.Label(Table.TableName, document.Id, name);

    protected override void ShowInPreview(TPreview preview, ContentRecordDocument<T> document, float contentWidth) =>
        ShowDefinition(preview, document.LastGood, contentWidth);

    protected override string PreviewTitleFor(ContentRecordDocument<T> document) =>
        document.DecodeFailure is null ? PreviewTitle : PreviewTitle + LastGoodSuffix;

    protected override IReadOnlyList<WorkshopRelatedRecord> UsesOf(ContentRecordDocument<T> document) =>
        Workspace.UsesOf(Table, document.Id);

    protected override IReadOnlyList<WorkshopRelatedRecord> UsedByOf(ContentRecordDocument<T> document) =>
        Workspace.UsedByOf(Table.TableName, document.Id);

    protected override IReadOnlyList<RecordCommand> CommandsFor(ContentRecordDocument<T> document) =>
        [.. PickCommandsFor(document), .. RecordCommandsFor(document), .. CompleteCommandsFor(document)];

    /// <summary>Mark as TODO, on the row's menu of a record that isn't marked; a tab adding menu commands of its own puts these after them.</summary>
    protected override IReadOnlyList<RecordCommand> MenuOnlyCommandsFor(ContentRecordDocument<T> document) =>
        document.IsReadOnly || Workspace.Marks.IsMarked(Table.TableName, document.Id)
            ? []
            : [new RecordCommand(MarkTodoLabel, "Mark it as a task to come back to, with notes on why: the row shows a green 📌 until Complete", true, () => MarkTodo(document))];

    /// <summary>Complete, in the command bar and on the row's menu of a record marked TODO.</summary>
    private IReadOnlyList<RecordCommand> CompleteCommandsFor(ContentRecordDocument<T> document) =>
        !document.IsReadOnly && Workspace.Marks.Find(Table.TableName, document.Id) is { } mark
            ? [new RecordCommand(CompleteLabel, mark.Notes.Count == 0 ? "Complete the TODO task." : FormattedText.Format($"Complete the TODO task :\n{mark.NotesText}"), true, () => CompleteTodo(document))]
            : [];

    /// <summary>
    /// While several are selected, the commands a record has, each acting on every one of documents as one step: Publish
    /// and Save as Draft (one save), Revert All, Disable or Enable, Duplicate, Delete or Restore -- refused as a whole when
    /// any one refuses, naming which -- and Complete for those marked TODO; Compare, which shows one record, disabled.
    /// </summary>
    protected override IReadOnlyList<RecordCommand> CommandsFor(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        var count = CountOf(documents.Count);
        var ids = FocusedFirst(documents);
        var allDeleted = documents.All(document => Table.IsDeleted(document.Id));
        var toPublish = documents.Where(document => !document.IsReadOnly && (Table.IsDeleted(document.Id) || !(document.IsInMaster && !document.IsDraft && !document.IsChanged))).ToList();
        var toSave = documents.Where(document => !document.IsReadOnly && (Table.IsDeleted(document.Id) ? Table.IsDeletionUnsaved(document) : document.IsChanged)).ToList();
        var moved = documents.Where(static document => !document.IsReadOnly && document.MasterMovedTo is not null).ToList();
        RecordCommand[] reloadMaster = moved.Count == 0
            ? []
            : [new RecordCommand("Reload Master", $"Master changed on disk for {CountOf(moved.Count)} since they were opened: compare each with master as it is now, keeping your edits.", true, () => ReloadMaster(moved))];
        return
        [
            .. reloadMaster,
            new RecordCommand("Publish", toPublish.Count == 0 ? "Already published, every one." : $"Attempt to update the master file with {CountOf(toPublish.Count)}{HiddenNote}. Failures will save as drafts.", toPublish.Count > 0, () => RunSave(Editing.PublishChecked(Table, [.. toPublish.Select(static document => document.Id)]))),
            new RecordCommand("Save as Draft", toSave.Count == 0 ? "Nothing to save: every one is saved or as published." : $"Save {CountOf(toSave.Count)}{HiddenNote} to a draft file. Master will not be updated.", toSave.Count > 0, () => RunSave(Editing.SaveAsDraftChecked(Table, [.. toSave.Select(static document => document.Id)]))),
            RevertAllCommand(documents),
            allDeleted ? new RecordCommand("Disable", $"A deleted {SingularName} can't be disabled; restore them first.", false, static () => { })
                : documents.All(static document => document.IsDisabled) ? EnableCommand(ids, count)
                : DisableCommand(ids, count),
            .. DuplicateCommands(documents),
            .. ClipboardCommands(documents),
            CompareCommand with { IsEnabled = false, Tooltip = CompareOneTooltip },
            allDeleted ? RestoreCommand(documents, count) : DeleteCommand(ids, count),
            .. CompleteCommandsFor(documents),
        ];
    }

    /// <summary>" -- 1 isn't in the filtered list" while the list hides some of the selection, a closed folder's too; nothing otherwise.</summary>
    private string HiddenNote => HiddenSelectedCount switch
    {
        0 => string.Empty,
        1 when HasFolders => " -- 1 isn't shown in the list",
        var hidden when HasFolders => $" -- {hidden} aren't shown in the list",
        1 => " -- 1 isn't in the filtered list",
        var hidden => $" -- {hidden} aren't in the filtered list",
    };

    /// <summary>The ids of documents, the focused one first -- the origin of a step over them all.</summary>
    private IReadOnlyList<Guid> FocusedFirst(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        var origin = OriginOf(documents);
        return [origin, .. documents.Select(static document => document.Id).Where(id => id != origin)];
    }

    private RecordCommand DeleteCommand(IReadOnlyList<Guid> ids, string count) =>
        Workspace.DeleteRefusals(Table, ids) is { Count: > 0 } refusals
            ? new RecordCommand("Delete", $"Can't delete {count}: {ContentWorkspace.RefusalsText(refusals)}", false, () => Context.Status.Show(Editing.Delete(Table, ids))) { Key = Keys.Delete }
            : new RecordCommand("Delete", $"Delete {count}{HiddenNote}: published ones leave master on the next publish, drafts on the next save.", true, () => Context.Status.Show(Editing.Delete(Table, ids))) { Key = Keys.Delete };

    private RecordCommand EnableCommand(IReadOnlyList<Guid> ids, string count) =>
        Workspace.EnableRefusals(Table, ids) is { Count: > 0 } refusals
            ? new RecordCommand("Enable", $"Can't enable {count}: {ContentWorkspace.RefusalsText(refusals)}", false, static () => { })
            : new RecordCommand("Enable", $"Load {count}{HiddenNote} again: the game sees them on the next publish.", true, () => Context.Status.Show(Editing.Enable(Table, ids)));

    private RecordCommand DisableCommand(IReadOnlyList<Guid> ids, string count) =>
        Workspace.DisableRefusals(Table, ids) is { Count: > 0 } refusals
            ? new RecordCommand("Disable", $"Can't disable {count}: {ContentWorkspace.RefusalsText(refusals)}", false, static () => { })
            : new RecordCommand("Disable", $"Keep {count}{HiddenNote} whole in master but never load them -- asking first what to do about whatever names them.", true, () => Disable(ids, count));

    private RecordCommand RestoreCommand(IReadOnlyList<ContentRecordDocument<T>> documents, string count) =>
        Workspace.RestoreRefusal(Table, documents.Count(static document => !document.IsDisabled)) is { } refusal
            ? new RecordCommand("Restore", $"Can't restore {count}: {refusal}", false, static () => { })
            : new RecordCommand("Restore", $"Bring {count}{HiddenNote} back as they were.", true, () => RestoreDeleted(documents));

    /// <summary>Revert All for every one of documents master holds and that differs from it, as one step; refused when none does.</summary>
    private RecordCommand RevertAllCommand(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        var reverting = documents
            .Where(document => !document.IsReadOnly && !Table.IsDeleted(document.Id) && document.MasterLine is not null && (document.DifferencesFromMaster(Workspace.Types)?.Count ?? 0) > 0)
            .Select(static document => (document.Id, MasterLine: document.MasterJson!))
            .ToList();
        return reverting.Count == 0
            ? new RecordCommand("Revert All", "Nothing to revert: none of them differs from master.", false, static () => { })
            : new RecordCommand("Revert All", $"Put {CountOf(reverting.Count)}{HiddenNote} back as master has them.", true, () =>
            {
                var reverted = Workspace.RevertToMaster(Table, reverting);
                Context.Status.Show($"Reverted {CountOf(reverted)} to master: save to keep it.");
            });
    }

    private void ReloadMaster(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        var reloaded = documents.Count(document => Table.ReloadMaster(document.Id));
        Context.Status.Show($"{CountOf(reloaded)} are compared with master as it is on disk now; Changes shows what publishing would write over.");
    }

    /// <summary>Duplicate for every one of documents, as one step, the copies then selected; refused for a mod's record or past the table's limit, counted after them all.</summary>
    private IReadOnlyList<RecordCommand> DuplicateCommands(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        if (!OffersDuplicate)
        {
            return [];
        }

        var refusal = documents.Any(static document => document.IsReadOnly) ? "A mod supplies some of them: duplicate those in the mod."
            : Workspace.NewRefusal(Table, documents.Count);
        return refusal is not null
            ? [new RecordCommand("Duplicate", $"Can't duplicate {CountOf(documents.Count)}: {refusal}", false, static () => { })]
            : [new RecordCommand("Duplicate", $"Make a copy of each of {CountOf(documents.Count)}{HiddenNote} under a new Guid.", true, () => Duplicate(documents))];
    }

    private void Duplicate(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        var namesGiven = new HashSet<string>(StringComparer.Ordinal);
        var originalIds = new Dictionary<Guid, Guid>();
        var copies = documents.Select(document => CopyJsonOf(document, namesGiven, originalIds)).OfType<string>().ToList();
        var made = Table.CreateNew(copies, $"Duplicate {CountOf(copies.Count)}", originalIds);
        if (made.Count == 0)
        {
            Context.Status.Show($"Can't duplicate {CountOf(documents.Count)}: they don't decode.");
            return;
        }

        RefreshRows();
        SelectRecords(made, made[0]);
        Context.Status.Show($"Made {CountOf(made.Count)}.");
    }

    private void RestoreDeleted(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        var count = CountOf(documents.Count);
        if (Workspace.RestoreRefusal(Table, documents.Count(static document => !document.IsDisabled)) is { } refusal)
        {
            Context.Status.Show($"Can't restore {count}: {refusal}");
            return;
        }

        if (!Table.RestoreDeleted(documents, $"Restore {count}"))
        {
            return;
        }

        RefreshRows();
        SelectRecords(documents, SelectedRecord is { } focused && documents.Contains(focused) ? focused : documents[0]);
        Context.Status.Show($"Restored {count}.");
    }

    /// <summary>Disables ids at once when nothing outside them names any of them; otherwise asks, listing what does: Confirm With Cascade (refused while code names any of it) -- or, for a table that offers none, Confirm With No Replacement --, Cancel. A set has no replacement: one is chosen a record at a time.</summary>
    private void Disable(IReadOnlyList<Guid> ids, string count)
    {
        var plan = Workspace.PlanDisable(Table, ids);
        if (plan.Direct.Count == 0)
        {
            Context.Status.Show(Editing.Disable(Table, ids));
            return;
        }

        var confirm = ConfirmDisable(plan, () => Editing.DisableWithCascade(Table, ids), () => Editing.Disable(Table, ids),
            $"Disable them and the {plan.Cascaded.Count} published record(s) that name them, in turn, as one step.",
            "Disable them with nothing in their places: whatever names them shows its glyph.");
        var dialog = ShowDisableDialog(count, [confirm.Button], plan, choices: null, static _ => { });
        dialog.Buttons[0].Enabled = confirm.IsEnabled;
        dialog.Buttons[0].TooltipText = confirm.Tooltip;
    }

    /// <summary>The Disable dialog's button for what names the records: Confirm With Cascade, refused while code names any of it, or, for a table that offers none, Confirm With No Replacement.</summary>
    private (DialogButton Button, bool IsEnabled, string Tooltip) ConfirmDisable(ContentDisablePlan plan, Func<string> disableWithCascade, Func<string> disable, string cascadeTooltip, string noReplacementTooltip) =>
        Table.OffersCascade
            ? (new DialogButton("Confirm With Cascade", () => Context.Status.Show(disableWithCascade())), plan.CascadeRefusal is null, plan.CascadeRefusal ?? cascadeTooltip)
            : (new DialogButton("Confirm With No Replacement", () => Context.Status.Show(disable())), true, noReplacementTooltip);

    /// <summary>The dialog Disable asks with: confirmButtons, then Cancel, under what names the records (FillDisableBody).</summary>
    private ModalDialog ShowDisableDialog(string what, IReadOnlyList<DialogButton> confirmButtons, ContentDisablePlan plan, IReadOnlyList<ContentReferenceChoice>? choices, Action<Guid?> chosen)
    {
        var bodySize = new Vector2(DisableDialogWidth, DisableDialogHeight);
        return ModalDialog.Show(Context.UiEngine.ElementPoolService, Context.Layers, ScreenBounds, new ModalDialogRequest($"Disable {what}",
            [.. confirmButtons, new DialogButton("Cancel", () => { })], CancelButtonIndex: confirmButtons.Count)
        {
            BodySize = bodySize,
            FillBody = body => FillDisableBody(body, plan, choices, bodySize, chosen),
        });
    }

    private Rectangle ScreenBounds
    {
        get
        {
            var screen = Context.UiEngine.RenderService.ScreenSize;
            return new Rectangle(0, 0, (int)screen.X, (int)screen.Y);
        }
    }

    /// <summary>TODO..., on the row's menu while several are selected, for every one of documents not yet marked.</summary>
    protected override IReadOnlyList<RecordCommand> MenuOnlyCommandsFor(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        var unmarked = documents.Where(document => !document.IsReadOnly && !Workspace.Marks.IsMarked(Table.TableName, document.Id)).ToList();
        return unmarked.Count == 0
            ? []
            : [new RecordCommand(MarkTodoLabel, $"Mark {CountOf(unmarked.Count)} as tasks to come back to, with one note on why: each row shows a green 📌 until Complete", true, () => MarkTodo(unmarked))];
    }

    /// <summary>Complete, for every one of documents marked TODO, as one step.</summary>
    private IReadOnlyList<RecordCommand> CompleteCommandsFor(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        var marked = documents.Where(document => !document.IsReadOnly && Workspace.Marks.IsMarked(Table.TableName, document.Id)).ToList();
        return marked.Count == 0
            ? []
            : [new RecordCommand(CompleteLabel, $"Complete the TODO tasks of {CountOf(marked.Count)}.", true, () => CompleteTodo(marked))];
    }

    /// <summary>"3 items": count records of the table.</summary>
    private string CountOf(int count) => $"{count} {Table.TableName.ToLowerInvariant()}";

    /// <summary>The record of documents shown, when it is one of them, else the first -- the origin of a step over them all.</summary>
    private Guid OriginOf(IReadOnlyList<ContentRecordDocument<T>> documents) =>
        SelectedRecord is { } focused && documents.Contains(focused) ? focused.Id : documents[0].Id;

    /// <summary>Asks for one note (TextEntryDialog), then marks every one of documents TODO with it as one step; Cancel marks nothing.</summary>
    private void MarkTodo(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        AskForTodoNote(CountOf(documents.Count), (note, description) =>
            Workspace.Mark(description, Table.TableName, OriginOf(documents), [.. documents.Select(document => (Table.TableName, document.Id, (WorkshopNote?)note))]));
    }

    /// <summary>Asks for a note, then has mark mark what with it, as the step it is given the description of; Cancel marks nothing.</summary>
    private void AskForTodoNote(string what, Action<WorkshopNote, string> mark)
    {
        var box = TextEntryDialog.Show(Context.UiEngine.ElementPoolService, Context.Layers, ScreenBounds,
            new TextEntryRequest($"Mark {what} as TODO", "Notes (optional)"),
            text =>
            {
                mark(new WorkshopNote(text, DateOnly.FromDateTime(DateTime.Now)), $"Mark {what} as TODO");
                Context.Status.Show($"Marked {what} as TODO.");
            });
        Context.FocusElement(box);
    }

    private void CompleteTodo(IReadOnlyList<ContentRecordDocument<T>> documents) =>
        ShowCompleted(CountOf(documents.Count), Workspace.Complete(Table, OriginOf(documents), [.. documents.Select(static document => document.Id)]));

    private void ShowCompleted(string what, string? refusal) =>
        Context.Status.Show(refusal is null ? $"Completed {what}." : $"Can't complete {what}: {refusal}");

    public const string MarkTodoLabel = "TODO...";
    public const string CompleteLabel = "Complete";

    /// <summary>Asks for a note (TextEntryDialog), then marks the record TODO with it as one step -- a blank note marks it with none; Cancel marks nothing.</summary>
    private void MarkTodo(ContentRecordDocument<T> document)
    {
        AskForTodoNote(Table.NameOf(document.Id), (note, description) => Workspace.Mark(Table, document.Id, note, description));
    }

    private void CompleteTodo(ContentRecordDocument<T> document) =>
        ShowCompleted(Table.NameOf(document.Id), Workspace.Complete(Table, document.Id));

    /// <summary>One record at a time while a "Select..." waits for one of this table's records (ContentEditing.PendingPick).</summary>
    protected override bool SelectsOneRecord => Editing.PendingPick is { } pick && pick.TableName == Table.TableName;

    /// <summary>Select and Cancel, first, while a "Select..." waits for one of this table's records (ContentEditing.PendingPick); none otherwise.</summary>
    private IReadOnlyList<RecordCommand> PickCommandsFor(ContentRecordDocument<T> document)
    {
        if (Editing.PendingPick is not { } pick || pick.TableName != Table.TableName || Workspace.TableNamed(pick.OriginTableName) is not { } origin)
        {
            return [];
        }

        var forName = origin.Contains(pick.OriginId) ? origin.NameOf(pick.OriginId) : "what asked for it";
        var refusal = ContentWorkspace.SelectRefusal(Table, document.Id, pick.RefusalOf);
        return
        [
            new RecordCommand(SelectLabel, refusal is { } refused ? $"Can't select: {refused}" : $"Choose {Table.NameOf(document.Id)} for {forName} and go back to it.", refusal is null, () => SelectForPick(pick, origin, document)),
            new RecordCommand(CancelPickLabel, $"Go back to {forName}, choosing nothing.", true, () => CancelPick(pick, origin)) { EndsRow = true, NoteAfter = $"Selecting {ContentWorkspace.Singular(Table.TableName)} for {ContentWorkspace.KindColumnText(ContentWorkspace.Singular(origin.TableName))} {forName}" },
        ];
    }

    private const string SelectLabel = "Select";
    private const string CancelPickLabel = "Cancel";

    private void SelectForPick(ContentReferencePick pick, IContentEditingTable origin, ContentRecordDocument<T> document)
    {
        if (Workspace.SelectReferenced(origin, pick.OriginId, Table, document.Id, pick.PointAt(document.Id), pick.FieldPath, pick.RefusalOf) is { } refusal)
        {
            Context.Status.Show(refusal);
            return;
        }

        Editing.EndPick();
        Context.Status.Show($"Selected {Table.NameOf(document.Id)} for {origin.NameOf(pick.OriginId)}.");
        Context.Navigator.RequestOpenRecord(origin.TabTitle, pick.OriginId, pick.FieldPath);
    }

    /// <summary>The "New..." waiting on this table for a record its own New makes (ContentReferencePick.MakesNew); null when none is.</summary>
    protected ContentReferencePick? PendingNewPick =>
        Editing.PendingPick is { MakesNew: true } pick && pick.TableName == Table.TableName ? pick : null;

    /// <summary>Chooses id, just made, for the "New..." waiting on this table, as Select would, and goes back to what asked; nothing when none waits.</summary>
    protected void ChooseMadeForPick(Guid id)
    {
        if (PendingNewPick is { } pick && Workspace.TableNamed(pick.OriginTableName) is { } origin && Table.Find(id) is { } document)
        {
            SelectForPick(pick, origin, document);
        }
    }

    private void CancelPick(ContentReferencePick pick, IContentEditingTable origin)
    {
        Editing.EndPick();
        RefreshCommands();
        if (origin.Contains(pick.OriginId))
        {
            Context.Navigator.RequestOpenRecord(origin.TabTitle, pick.OriginId, pick.FieldPath);
        }
    }

    private IReadOnlyList<RecordCommand> RecordCommandsFor(ContentRecordDocument<T> document)
    {
        if (document.IsReadOnly)
        {
            return [];
        }

        if (Table.IsDeleted(document.Id))
        {
            return DeletedCommandsFor(document);
        }

        var isPublishedAsIs = document.IsInMaster && !document.IsDraft && !document.IsChanged;
        var isSavedAsIs = !document.IsChanged;
        var disableRefusal = Workspace.DisableRefusal(Table, document.Id);
        var enableRefusal = document.IsDisabled ? Workspace.EnableRefusal(Table, document.Id) : null;
        var deleteRefusal = Workspace.DeleteRefusal(Table, document.Id);
        return
        [
            .. ReloadMasterCommands(document, "Master changed on disk since this was opened: compare with master as it is now, keeping your edits. Publishing then writes over it."),
            new RecordCommand("Publish", isPublishedAsIs ? "Already published." : "Attempt to update the master file. Failures will save as drafts.", !isPublishedAsIs, () => RunSave(Editing.PublishChecked(Table, document.Id))),
            new RecordCommand("Save as Draft", isSavedAsIs ? (document.IsDraft ? "Already saved in drafts." : "Nothing to save: it is as published.") : "Save to a draft file. Master will not be updated.", !isSavedAsIs, () => RunSave(Editing.SaveAsDraftChecked(Table, document.Id))),
            RevertAllCommand(document),
            document.IsDisabled
                ? new RecordCommand("Enable", enableRefusal is { } enableBlocked ? $"Can't enable: {enableBlocked}" : "Load it again: the game sees it on the next publish.", enableRefusal is null, () => Context.Status.Show(Editing.Enable(Table, document.Id)))
                : new RecordCommand("Disable", disableRefusal ?? DisableTooltip, disableRefusal is null, () => Disable(document)),
            .. DuplicateCommands(document),
            .. ClipboardCommands([document]),
            CompareCommand,
            new RecordCommand("Delete", deleteRefusal is { } refusal ? $"Can't delete: {refusal}" : document.IsInMaster ? "Take it out of master on the next publish." : "Take the draft away.", deleteRefusal is null, () => Delete(document)) { Key = Keys.Delete },
        ];
    }

    /// <summary>Shows a save's status, or first asks its question (WorkshopQuestionDialog), whose OK saves and shows that status.</summary>
    private void RunSave(WorkshopSaveOutcome outcome)
    {
        if (outcome.Question is not { } question)
        {
            Context.Status.Show(outcome.Status ?? "");
            return;
        }

        var screen = Context.UiEngine.RenderService.ScreenSize;
        WorkshopQuestionDialog.Ask(Context.UiEngine.ElementPoolService, Context.Layers, new Rectangle(0, 0, (int)screen.X, (int)screen.Y), question, Context.Status.Show, () => Context.Status.Show(question.CancelledStatus));
    }

    /// <summary>What Disable says it does, on a record it may disable.</summary>
    protected virtual string DisableTooltip => "Keep it whole in master but never load it -- asking first what to do about whatever names it.";

    private RecordCommand CompareCommand => new(CompareLabel, CompareTooltip, true, OpenComparePreviews);

    private const string CompareLabel = "Compare";
    private const string CompareTooltip = "Master, the saved draft and the record as it is now, previewed side by side";
    private const string CompareOneTooltip = "Compare shows one record: select just one to compare it.";
    private const string ComparePreviewsTitle = "Compare Previews";
    private const float CompareWindowScreenMargin = 40f;

    /// <summary>The Compare Previews window while it is open; null otherwise.</summary>
    private ComparisonWindow? _compareWindow;

    /// <summary>Whether Compare Previews is open for the tab -- kept while the tab's windows are rebuilt (a session swapped, the tab reopened), which closes and reopens it.</summary>
    private bool _comparesPreviews;

    /// <summary>Whether the tab is closing its windows, which closes Compare Previews without the player having closed it.</summary>
    private bool _isClosingWindows;

    /// <summary>
    /// Opens Compare Previews over the tab, or leaves it as it is when it is open: a window of its own -- moved, resized
    /// and closed (its X, Escape) like any, never modal -- showing the selected record's preview three times across,
    /// Master, Draft and Unsaved, following the selection and every edit.
    /// </summary>
    private void OpenComparePreviews()
    {
        _comparesPreviews = true;
        if (_compareWindow is not null)
        {
            return;
        }

        var screen = Context.UiEngine.RenderService.ScreenSize;
        var window = Context.UiEngine.ElementPoolService.CreateElement<ComparisonWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, MaximumSize = screen - new Vector2(CompareWindowScreenMargin * 2), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = ComparePreviewsTitle, ShowBorder = true, CanUserClose = true, CanUserMove = true, CanUserScrollVertical = true, CanUserScrollHorizontal = true, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        window.ShowsTopRow = false;
        window.Closed += _ =>
        {
            Context.Layers.Remove(UiLayer.DynamicHud, window);
            _compareWindow = null;
            _comparesPreviews &= _isClosingWindows;
        };
        window.Initialize();
        Context.Layers.Add(UiLayer.DynamicHud, window);
        _compareWindow = window;
        if (SelectedRecord is { } document)
        {
            ShowComparePreviews(document);
        }

        window.SetRelativePosition((screen - window.CurrentSize) / 2f);
    }

    /// <summary>
    /// Fills Compare Previews with document: its preview as master has it, as the draft holds it and as it is now, left
    /// to right, each column always there and headed with its name, every section starting at the same height in all
    /// three (ComparisonWindow). A version that doesn't exist, doesn't decode, or is the same as one shown to its left
    /// says so in its place -- so every preview drawn differs from the others -- and the draft's and unsaved preview's
    /// lines are numbered and marked better or worse against master's, as the game's Comparison window does; master, the
    /// baseline, is never marked.
    /// </summary>
    private void ShowComparePreviews(ContentRecordDocument<T> document)
    {
        if (_compareWindow is not { } window)
        {
            return;
        }

        window.TitleText = $"{ComparePreviewsTitle}: {Table.NameOf(document.Id)}";

        var master = document.MasterJson is { } masterLine ? VersionColumn(MasterBaselineName, masterLine) : (MasterBaselineName, null, "Not in master.");
        var draft = document.DraftJson is not { } draftJson ? ("Draft", null, "No saved draft.")
            : document.MasterLine is { } draftMaster && IsSameRecord(draftMaster, draftJson) ? ("Draft", null, "Same as Master.")
            : VersionColumn("Draft", draftJson);
        var nowTitle = document.DecodeFailure is null ? UnsavedColumnTitle : UnsavedColumnTitle + LastGoodSuffix;
        var now = document.DraftJson is { } nowDraft && IsSameRecord(nowDraft, document.Record.Json) ? (nowTitle, null, "Same as Draft.")
            : document.MasterLine is { } nowMaster && IsSameRecord(nowMaster, document.Record.Json) ? (nowTitle, null, "Same as Master.")
            : (nowTitle, document.LastGood, (string?)null);

        window.Configure(ComparisonColumnOf(master), [ComparisonColumnOf(draft), ComparisonColumnOf(now)], PreviewWidth);
    }

    private const string UnsavedColumnTitle = "Unsaved";

    private bool IsSameRecord(string baselineJson, string currentJson) =>
        ContentRecordDiff.Compare(baselineJson, currentJson, typeof(T), Workspace.Types).Count == 0;

    /// <summary>A version's column: its definition decoded from json, or why it doesn't decode.</summary>
    private (string Title, T? Definition, string? Message) VersionColumn(string name, string json) =>
        Table.Decode(json, out var failure) is { } definition ? (name, definition, null) : (name, null, $"Doesn't decode: {failure}");

    /// <summary>A version's column of Compare Previews: its definition's content under its title, or the line it shows instead.</summary>
    private ComparisonColumn ComparisonColumnOf((string Title, T? Definition, string? Message) column) =>
        new(column.Definition is { } definition ? DetailsContentOf(definition) : null, column.Title, column.Message);

    /// <summary>Builds the inspector's rows again on the next Update -- after something the tab's own inspector source reads changed (the cell a sprite's inspector edits).</summary>
    protected void RebuildInspector()
    {
        if (SelectedRecord is { } document && ReferenceEquals(_inspector.Record, document.Record))
        {
            _inspector.RequestRebuild(document.FieldProblems);
        }
    }

    /// <summary>What the inspector compares document with: master's line, when master holds it.</summary>
    private ContentComparison? MasterComparisonOf(ContentRecordDocument<T> document) =>
        document.DifferencesFromMaster(Workspace.Types) is { } differences ? new ContentComparison(MasterBaselineName, differences) : null;

    private const string MasterBaselineName = "Master";

    /// <summary>Puts every field back as master has it, as one step -- refused for a record master doesn't hold or one already as master has it.</summary>
    private RecordCommand RevertAllCommand(ContentRecordDocument<T> document)
    {
        if (document.MasterJson is not { } masterLine)
        {
            return new RecordCommand("Revert All", $"Not in master: there is nothing to revert this {SingularName} to.", false, static () => { });
        }

        var differenceCount = document.DifferencesFromMaster(Workspace.Types)?.Count ?? 0;
        return differenceCount == 0
            ? new RecordCommand("Revert All", "Nothing to revert: it is as master has it.", false, static () => { })
            : new RecordCommand("Revert All", $"Put all {differenceCount} changed values back as master has them.", true, () => RevertAllToMaster(document, masterLine));
    }

    private IReadOnlyList<RecordCommand> ReloadMasterCommands(ContentRecordDocument<T> document, string tooltip) =>
        document.MasterMovedTo is null ? [] : [new RecordCommand("Reload Master", tooltip, true, () => ReloadMaster(document))];

    private void ReloadMaster(ContentRecordDocument<T> document)
    {
        if (Table.ReloadMaster(document.Id))
        {
            Context.Status.Show($"{Table.NameOf(document.Id)} is compared with master as it is on disk now; Changes shows what publishing would write over.");
        }
    }

    private void RevertAllToMaster(ContentRecordDocument<T> document, string masterLine)
    {
        var name = Table.NameOf(document.Id);
        Table.Apply(document, new ContentInspectorEdit($"Revert {name} to master", record => record.Restore(masterLine), null, ChangesShape: true));
        Context.Status.Show($"Reverted {name} to master: save to keep it.");
    }

    /// <summary>A deleted record's commands, in the places of the others': Publish and Save as Draft write the deletion, Disable is off, Duplicate copies it, and Restore stands where Delete does.</summary>
    private IReadOnlyList<RecordCommand> DeletedCommandsFor(ContentRecordDocument<T> document)
    {
        var where = document.IsInMaster ? "master" : "Drafts";
        var isDeletionUnsaved = Table.IsDeletionUnsaved(document);
        return
        [
            .. ReloadMasterCommands(document, "Master changed on disk since this was opened: take master as it is now. Publishing then takes that out; Restore brings the record back to compare."),
            new RecordCommand("Publish", $"Take it out of {where} for good: it can't be restored after.", true, () => RunSave(Editing.PublishChecked(Table, document.Id))),
            new RecordCommand("Save as Draft", !isDeletionUnsaved ? "The deletion is already saved in drafts." : document.IsInMaster ? "Save the deletion to a draft file. Master keeps it until a publish." : $"Take it out of Drafts for good: it can't be restored after.", isDeletionUnsaved, () => RunSave(Editing.SaveAsDraftChecked(Table, document.Id))),
            new RecordCommand("Disable", $"A deleted {SingularName} can't be disabled; restore it first.", false, () => { }),
            .. DuplicateCommands(document),
            .. ClipboardCommands([document]),
            Workspace.RestoreRefusal(Table, document.IsDisabled) is { } restoreRefusal
                ? new RecordCommand("Restore", $"Can't restore: {restoreRefusal}", false, () => RestoreDeleted(document))
                : new RecordCommand("Restore", "Bring it back as it was.", true, () => RestoreDeleted(document)),
        ];
    }

    /// <summary>Disables document at once when nothing names it; otherwise asks, listing what does: Confirm With Replacement (one picked from the published, enabled records), Confirm With Cascade (refused while code names any of it) -- or, for a table that offers none, Confirm With No Replacement --, Cancel.</summary>
    private void Disable(ContentRecordDocument<T> document)
    {
        var plan = Workspace.PlanDisable(Table, document.Id);
        if (plan.Direct.Count == 0)
        {
            Context.Status.Show(Editing.Disable(Table, document.Id, replacement: null));
            return;
        }

        var choices = Table.ReplacementChoices(document.Id).OrderBy(static choice => choice.Label, ContentFieldValues.ChoiceOrder).ToList();
        Guid? replacement = null;
        ModalDialog? dialog = null;
        var confirm = ConfirmDisable(plan, () => Editing.DisableWithCascade(Table, document.Id), () => Editing.Disable(Table, document.Id, replacement: null),
            $"Disable it and the {plan.Cascaded.Count} published record(s) that name it, in turn, as one step.",
            "Disable it with nothing in its place: whatever names it shows its glyph.");
        dialog = ShowDisableDialog(Table.NameOf(document.Id),
        [
            new DialogButton("Confirm With Replacement", () =>
            {
                if (replacement is { } replacementId)
                {
                    Context.Status.Show(Editing.Disable(Table, document.Id, replacementId));
                }
            }),
            confirm.Button,
        ], plan, choices, chosen =>
        {
            replacement = chosen;
            if (dialog is { } shown)
            {
                shown.Buttons[0].Enabled = chosen is not null;
            }
        });
        dialog.Buttons[0].Enabled = false;
        dialog.Buttons[0].TooltipText = $"Pick the {SingularName} that takes its place first.";
        dialog.Buttons[1].Enabled = confirm.IsEnabled;
        dialog.Buttons[1].TooltipText = confirm.Tooltip;
    }

    /// <summary>What names the record -- and what Cascade would disable, what it can't, and the drafts it leaves -- over the replacement picker, when choices offers one.</summary>
    private void FillDisableBody(Window body, ContentDisablePlan plan, IReadOnlyList<ContentReferenceChoice>? choices, Vector2 size, Action<Guid?> chosen)
    {
        var elementPool = Context.UiEngine.ElementPoolService;
        var lines = new List<string>();
        if (Table.OffersCascade)
        {
            AddDependentSection(lines, "Cascade also disables:", plan.Cascaded);
            AddDependentSection(lines, "Can't be disabled here, so Cascade can't run:", plan.NotEditable);
            AddDependentSection(lines, "Drafts, left as they are:", plan.Drafts);
        }
        else
        {
            AddDependentSection(lines, "Named by:", plan.Direct);
        }

        var description = choices is null ? null : new FieldEditorDescription("Replacement", FieldValueKind.SearchableChoice) { Choices = [.. choices.Select(choice => choice.Label)], IsSet = false };
        var rowHeight = description is null ? 0f : FieldRow.HeightOf(description);
        var listSize = description is null ? size : new Vector2(size.X, size.Y - rowHeight - 6f);
        var list = elementPool.CreateElement<TextWindow>(body, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = listSize, MaximumSize = listSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserFocus = false, CanUserScrollVertical = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
            Text = new TextOptions { Text = string.Join("\n", lines), TextColor = WindowPalette.TitleTextColor, Multiline = true },
        });
        body.AddChild(list);
        if (description is null || choices is null)
        {
            return;
        }

        var rowSize = new Vector2(size.X, rowHeight);
        var row = elementPool.CreateElement<FieldRow>(body, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, size.Y - rowHeight), Size = rowSize, MinimumSize = rowSize, MaximumSize = rowSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        row.Configure(description, FieldValue.OfChoice(-1));
        row.Committed += value => chosen(value.ChoiceIndex >= 0 && value.ChoiceIndex < choices.Count ? choices[value.ChoiceIndex].Id : null);
        body.AddChild(row);
    }

    /// <summary>heading, then dependents grouped by kind and how they name the record -- "Blueprint (builds with it, in code)" -- each by name alone under its group; nothing for none.</summary>
    private static void AddDependentSection(List<string> lines, string heading, IReadOnlyList<ContentDependent> dependents)
    {
        if (dependents.Count == 0)
        {
            return;
        }

        if (lines.Count > 0)
        {
            lines.Add(string.Empty);
        }

        lines.Add(heading);
        foreach (var group in dependents.GroupBy(dependent => (dependent.Kind, dependent.Relationship)))
        {
            lines.Add($"  {group.Key.Kind} ({group.Key.Relationship})");
            lines.AddRange(group.Select(dependent => $"      {dependent.Name}").Distinct());
        }
    }

    /// <summary>Copy (Ctrl+C: documents as a table excerpt) and Paste (Ctrl+V: the clipboard's records as new ones); none when the table offers no copies (OffersDuplicate).</summary>
    private IReadOnlyList<RecordCommand> ClipboardCommands(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        if (!OffersDuplicate)
        {
            return [];
        }

        var count = documents.Count == 1 ? Table.NameOf(documents[0].Id) : CountOf(documents.Count);
        return
        [
            new RecordCommand(CopyLabel, $"Copy {count}{HiddenNote} as {Table.TableName} lines, a header first: Paste makes copies of them, and a text editor shows them as the table file does.", true, () => Copy(documents)) { Key = Keys.C, KeyModifiers = KeyModifiers.Control },
            new RecordCommand(PasteLabel, $"Make new {Table.TableName.ToLowerInvariant()} from the {Table.TableName} lines on the clipboard, each a copy under a new Guid.", true, Paste) { Key = Keys.V, KeyModifiers = KeyModifiers.Control },
        ];
    }

    public const string CopyLabel = "Copy";
    public const string PasteLabel = "Paste";

    private void Copy(IReadOnlyList<ContentRecordDocument<T>> documents)
    {
        Clipboard.SetText(Table.CopyText([.. documents.Select(static document => document.Id)]));
        Context.Status.Show($"Copied {(documents.Count == 1 ? Table.NameOf(documents[0].Id) : CountOf(documents.Count))}.");
    }

    private void Paste()
    {
        if (!Clipboard.HasText())
        {
            Context.Status.Show("Can't paste: the clipboard is empty.");
            return;
        }

        if (Workspace.Paste(Table, Clipboard.GetText() ?? string.Empty, NameKey, CopySuffix, out var made, KeysCopiesDrop) is { } refusal)
        {
            Context.Status.Show($"Can't paste: {refusal}");
            return;
        }

        RefreshRows();
        SelectRecords(made, made[0]);
        Context.Status.Show($"Pasted {CountOf(made.Count)}.");
    }

    private void Duplicate(ContentRecordDocument<T> document)
    {
        var original = Table.NameOf(document.Id);
        if (CopyJsonOf(document) is not { } copy || Table.CreateNew(copy, $"Duplicate {original}", document.Id) is not { } duplicate)
        {
            Context.Status.Show($"Can't duplicate {original}: it doesn't decode.");
            return;
        }

        RefreshRows();
        TrySelectRecord(duplicate.Id);
        Context.Status.Show($"Made {Table.NameOf(duplicate.Id)}.");
    }

    /// <summary>document's line as a copy: a new Guid, an unused " copy" name, and neither "off", "rep" nor KeysCopiesDrop; null when it isn't an object.</summary>
    private string? CopyJsonOf(ContentRecordDocument<T> document) => CopyJsonOf(document, [], []);

    /// <summary>CopyJsonOf, its name unused by namesGiven too -- which it then holds, as originalIds holds document's Guid by the copy's.</summary>
    private string? CopyJsonOf(ContentRecordDocument<T> document, HashSet<string> namesGiven, Dictionary<Guid, Guid> originalIds)
    {
        if (JsonNode.Parse(document.Record.Json) is not JsonObject copy)
        {
            return null;
        }

        originalIds[ContentWorkspace.MakeCopy(copy, Table, Table.NameOf(document.Id), NameKey, CopySuffix, namesGiven, KeysCopiesDrop)] = document.Id;
        return copy.ToJsonString();
    }

    private void Delete(ContentRecordDocument<T> document) =>
        Context.Status.Show(Editing.Delete(Table, document.Id));

    /// <summary>Whether a record can be copied: false for a table whose records name something that must be one record each (a sheet its file).</summary>
    protected virtual bool OffersDuplicate => true;

    /// <summary>Duplicate, refused while the table is at its limit (ContentWorkspace.NewRefusal); none when the table offers no copies (OffersDuplicate).</summary>
    private IReadOnlyList<RecordCommand> DuplicateCommands(ContentRecordDocument<T> document) =>
        !OffersDuplicate ? []
        : Workspace.NewRefusal(Table) is { } newRefusal
            ? [new RecordCommand("Duplicate", $"Can't duplicate: {newRefusal}", false, () => Duplicate(document))]
            : [new RecordCommand("Duplicate", "Make a copy under a new Guid.", true, () => Duplicate(document))];

    private void RestoreDeleted(ContentRecordDocument<T> document)
    {
        var name = Table.NameOf(document.Id);
        if (Workspace.RestoreRefusal(Table, document.IsDisabled) is { } refusal)
        {
            Context.Status.Show($"Can't restore {name}: {refusal}");
            return;
        }

        if (!Table.RestoreDeleted(document, $"Restore {name}"))
        {
            return;
        }

        RefreshRows();
        TrySelectRecord(document.Id);
        Context.Status.Show($"Restored {name}.");
    }

    protected override void OnOpened(WorkshopTabContext context)
    {
        Editing.AttachFieldText(_inspector);
        if (_comparesPreviews)
        {
            OpenComparePreviews();
        }
    }

    /// <summary>Text typed in the inspector is part of the record a command acts on.</summary>
    protected override void OnBeforeCommand() => _inspector.CommitUncommitted();

    protected override void OnClosing()
    {
        _inspector.CommitUncommitted();
        _isClosingWindows = true;
        _compareWindow?.Close();
        _isClosingWindows = false;
        Editing.DetachFieldText(_inspector);
        _inspector.RememberScroll();
        _inspectorHost = null;
        _isRefreshRequested = false;
    }

    protected override void OnUpdate(GameTime gameTime)
    {
        _inspector.Update();
        if (_marksShownVersion != Workspace.Marks.Version)
        {
            _marksShownVersion = Workspace.Marks.Version;
            _isRefreshRequested = true;
        }

        if (_isRefreshRequested)
        {
            _isRefreshRequested = false;
            RefreshRows();
            RefreshCommands();
        }
    }

    protected override void ShowInInspector(Window inspector, ContentRecordDocument<T> document)
    {
        if (!ReferenceEquals(_inspectorHost, inspector))
        {
            _inspectorHost = inspector;
            _inspector.Attach(inspector);
        }

        Context.ShowChanges(ChangesOf(document));
        ShowComparePreviews(document);
        inspector.TitleText = document.ReplacedInGameBy is { } mod
            ? $"Inspector: {Table.NameOf(document.Id)} (replaced in the game by {mod})"
            : $"Inspector: {Table.NameOf(document.Id)}";
        ShowRecordProblems(RecordProblemsText(document));
        if (document.ModName is { } modName)
        {
            _inspector.Clear($"Supplied by the mod {modName}: shown here, edited in the mod.");
            return;
        }

        if (Table.IsDeleted(document.Id))
        {
            _inspector.Clear(document.IsInMaster
                ? $"Deleted: publishing takes it out of master for good. Restore it to edit it."
                : $"Deleted: saving takes it out of Drafts for good. Restore it to edit it.");
            return;
        }

        if (ReferenceEquals(_inspector.Record, document.Record))
        {
            _inspector.Refresh(document.FieldProblems);
            return;
        }

        _inspector.Show(document.Record, document.FieldProblems);
    }

    /// <summary>"Changes only": the inspector shows only the fields that differ from master -- a view of the inspector, kept while the tab is open, never a record command.</summary>
    protected override IReadOnlyList<RecordViewOption> ViewOptions =>
    [
        new RecordViewOption("Changes only", "Show only the fields that differ from master", () => _inspector.ShowsChangedOnly, isOn => _inspector.ShowsChangedOnly = isOn),
    ];

    /// <summary>
    /// What Changes lists for document: each field that differs from its master line, master's value and the value now,
    /// read as the inspector reads them; a click goes to the field, Revert does what the field's own revert button does.
    /// A record with nothing to compare says why.
    /// </summary>
    private WorkshopChanges ChangesOf(ContentRecordDocument<T> document)
    {
        if (document.ModName is { } modName)
        {
            return new WorkshopChanges(MasterBaselineName, [], $"Supplied by the mod {modName}: nothing here to compare with master.");
        }

        if (Table.IsDeleted(document.Id))
        {
            return new WorkshopChanges(MasterBaselineName, [], document.IsInMaster ? "Deleted: publishing takes master's line away." : "Deleted: it was never in master.");
        }

        if (document.DifferencesFromMaster(Workspace.Types) is not { } differences)
        {
            return new WorkshopChanges(MasterBaselineName, [], $"New: master doesn't have this {SingularName}, so there is nothing to compare it with.");
        }

        if (differences.Count == 0)
        {
            return new WorkshopChanges(MasterBaselineName, [], "As published: nothing differs from master.");
        }

        var types = Workspace.Types;
        var masterRoot = JsonNode.Parse(document.MasterJson!);
        var changes = new List<WorkshopFieldChange>(differences.Count);
        foreach (var difference in differences)
        {
            var currentField = difference.CurrentPlace is { } place ? ContentSchemas.FieldAt(types, typeof(T), document.Record.Root, place) : null;
            var baselineField = difference.BaselinePath is { } baselinePath ? ContentSchemas.FieldAt(types, typeof(T), masterRoot, baselinePath) : null;
            changes.Add(new WorkshopFieldChange(
                difference.DisplayPath,
                difference.Kind.ToString(),
                ContentDifferenceText.Baseline(difference, baselineField ?? currentField, _inspector.RecordName),
                ContentDifferenceText.Current(difference, currentField ?? baselineField, _inspector.RecordName))
            {
                TabTitle = Table.TabTitle,
                RecordId = document.Id,
                FieldPath = (difference.CurrentPlace ?? difference.RemovedFrom)?.Text,
                Revert = () => _inspector.RequestRevert(difference),
            });
        }

        return new WorkshopChanges(MasterBaselineName, changes, string.Empty);
    }

    /// <summary>Why the record doesn't decode -- when no field's error already says why (a required value not yet chosen) --, what its checks refuse, and why the last save kept it in Drafts: what no single field can show.</summary>
    private string? RecordProblemsText(ContentRecordDocument<T> document)
    {
        var lines = new List<string>();
        if (document.DecodeFailure is { } failure && !document.ExplainsDecodeFailure)
        {
            lines.Add($"Doesn't decode, so {PreviewTitle} shows it as it last did: {failure}");
        }

        lines.AddRange(document.CheckProblems);
        lines.AddRange(document.SaveProblems.Select(reason => $"Kept in Drafts: {reason}"));
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    /// <summary>Applies edit to the record the inspector's rows are of, which is no longer the selected one when choosing another commits what was typed.</summary>
    private void OnEditRequested(ContentInspectorEdit edit)
    {
        if (_inspector.Record is not { } record || Table.Find(record.Id) is not { IsReadOnly: false } document || !ReferenceEquals(document.Record, record))
        {
            return;
        }

        if (edit.Confirmation is { } question)
        {
            Confirm(edit.Description, question, "Change", () => Table.Apply(document, edit), document);
            return;
        }

        Table.Apply(document, edit);
    }

    /// <summary>Makes the record a "New..." asked for and points the selected record's reference at it, as one step; a refusal goes to the status line.</summary>
    private void OnNewReferenceRequested(ContentInspectorNewReference request)
    {
        if (SelectedRecord is not { IsReadOnly: false } document || Table.IsDeleted(document.Id))
        {
            return;
        }

        if (Workspace.TableNamed(request.TableName) is { NewRecords.MadeOnItsTab: true } madeOnItsTab)
        {
            if (Workspace.NewReferencedRefusal(request.TableName) is { } madeOnItsTabRefusal)
            {
                Context.Status.Show(madeOnItsTabRefusal);
                return;
            }

            Editing.BeginPick(new ContentReferencePick(Table.TableName, document.Id, request.TableName, request.PointAt, request.FieldPath, MakesNew: true));
            Context.Status.Show($"Make a {madeOnItsTab.NewRecords!.SingularName} for {Table.NameOf(document.Id)} on the {madeOnItsTab.TabTitle} tab; the first made is chosen (or Select another, or Cancel).");
            Context.Navigator.RequestOpenTab(madeOnItsTab.TabTitle);
            return;
        }

        if (Workspace.CreateReferenced(Table, document.Id, request.TableName, request.PointAt, request.FieldPath, out var createdId, request.FieldsOf) is { } refusal)
        {
            Context.Status.Show(refusal);
            return;
        }

        var madeIn = Workspace.TableNamed(request.TableName)!;
        var nameField = ContentPath.Root.Key(madeIn.NewRecords!.NameKey).Text;
        Context.Status.Show($"Made {madeIn.NameOf(createdId)} for {Table.NameOf(document.Id)}.");
        if (madeIn == Table)
        {
            ShowRecord(createdId, rebuildInspector: true);
            FocusField(nameField);
            return;
        }

        Context.Navigator.RequestOpenRecord(madeIn.TabTitle, createdId, nameField);
    }

    /// <summary>Opens the referenced table's tab on the record the reference names (as it was left, for none) to choose one there; Select there points the reference at it as one step and comes back.</summary>
    private void OnSelectReferenceRequested(ContentInspectorSelectReference request)
    {
        if (SelectedRecord is not { IsReadOnly: false } document || Table.IsDeleted(document.Id) || Workspace.TableNamed(request.TableName) is not { } table)
        {
            return;
        }

        Editing.BeginPick(new ContentReferencePick(Table.TableName, document.Id, request.TableName, request.PointAt, request.FieldPath, RefusalOf: request.RefusalOf));
        Context.Status.Show($"Choose one for {Table.NameOf(document.Id)} on the {table.TabTitle} tab, then Select (or Cancel).");
        if (request.Current is { } current && table.Contains(current))
        {
            Context.Navigator.RequestOpenRecord(table.TabTitle, current);
            return;
        }

        Context.Navigator.RequestOpenTab(table.TabTitle);
    }

    /// <summary>Asks question in a dialog: confirm runs apply, Cancel (or closing it) shows document's rows again as they were.</summary>
    private void Confirm(string title, string question, string confirmLabel, Action apply, ContentRecordDocument<T> document)
    {
        var screen = Context.UiEngine.RenderService.ScreenSize;
        ModalDialog.Show(Context.UiEngine.ElementPoolService, Context.Layers, new Rectangle(0, 0, (int)screen.X, (int)screen.Y), new ModalDialogRequest(title,
        [
            new DialogButton(confirmLabel, apply),
            new DialogButton("Cancel", () => _inspector.RequestRebuild(document.FieldProblems)),
        ], CancelButtonIndex: 1)
        {
            Message = question,
            BodySize = new Vector2(420, 90),
        });
    }

    /// <summary>The selected record shown again at once; any other's row, and the buttons, on the next Update -- once, however many records a save or an undo changed.</summary>
    private void OnDocumentChanged(ContentRecordDocument<T> document, bool changesShape)
    {
        if (!IsOpen)
        {
            return;
        }

        if (!ReferenceEquals(document, SelectedRecord))
        {
            _isRefreshRequested = true;
            return;
        }

        if (changesShape)
        {
            _inspector.RequestRebuild(document.FieldProblems);
        }

        RefreshRows();
        RefreshSelected();
    }

    /// <summary>A record taken away (a New undone, a Delete) or its deletion saved: its row reads Deleted, and stays selected while it is listed; once it is gone (a New undone, a deletion made final), the first record is selected instead -- in a tab with folders, the next one shown.</summary>
    private void OnDocumentRemoved(ContentRecordDocument<T> document)
    {
        if (!IsOpen)
        {
            return;
        }

        var shownBeside = HasFolders ? ShownBeside(document) : null;
        RefreshRows();
        if (!ReferenceEquals(document, SelectedRecord))
        {
            return;
        }

        if (Table.IsDeleted(document.Id))
        {
            RefreshSelected();
            return;
        }

        if (Table.Documents.Count > 0)
        {
            TrySelectRecord(shownBeside is { } beside && Table.Contains(beside.Id) ? beside.Id : Table.Documents[0].Id);
        }
    }

    public void ShowRecord(Guid id, bool rebuildInspector)
    {
        if (!TrySelectRecord(id) || !rebuildInspector || Table.Find(id) is not { } document)
        {
            return;
        }

        _inspector.RequestRebuild(document.FieldProblems);
    }

    public void ShowRecords(IReadOnlyList<Guid> ids, Guid focused, bool rebuildInspector)
    {
        if (!IsOpen || Table.Find(focused) is not { } focusedDocument)
        {
            return;
        }

        SelectRecords([.. ids.Select(Table.Find).OfType<ContentRecordDocument<T>>()], focusedDocument);
        if (rebuildInspector)
        {
            _inspector.RequestRebuild(focusedDocument.FieldProblems);
        }
    }

    public void FocusField(string fieldPath)
    {
        if (ContentPath.TryParse(fieldPath, out var path))
        {
            _inspector.FocusField(path);
        }
    }
}
