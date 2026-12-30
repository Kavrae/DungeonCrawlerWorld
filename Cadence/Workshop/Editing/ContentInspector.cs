using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Content;
using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Fields;
using UIEngine.UI.Selection;

namespace Workshop.Editing;

/// <summary>What a game adds to its inspectors: the choices a text field offers, a note under a field, a preview drawn among an object's rows, and the records a reference may name.</summary>
/// <remarks>Every answer is optional; an engine-only table needs none of them.</remarks>
public interface IContentInspectorSource
{
    /// <summary>The records of tableName a reference field may name, as a picker lists them.</summary>
    IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName);

    /// <summary>Whether place's field can hold choice -- an enum member, a flag, a tag or a family member, by name -- where it is; the check that refuses it answers. What the record already holds is listed whatever the answer.</summary>
    bool Offers(ContentInspectorPlace place, string choice) => true;

    /// <summary>Why place's reference can't name its table's id, as a sentence; null when it can. A picker leaves it out unless the record already names it, and Select refuses it with this.</summary>
    string? ReferenceRefusal(ContentInspectorPlace place, Guid id) => null;

    /// <summary>What a picker offers for a text field of schema (sprite names); null for plain text.</summary>
    IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field);

    /// <summary>A read-only line shown under field's row (the tags an activator implies); null for none.</summary>
    string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record);

    /// <summary>A preview drawn among the rows of an object of schema (a targeting shape, an icon); null for none.</summary>
    ContentInspectorDecoration? DecorationFor(ContentSchema schema);

    /// <summary>A row of schema's shown as a property though no field holds it -- a choice read from the object and made by changing other fields (a sprite's Kind); null for none.</summary>
    ContentInspectorChoice? ChoiceFor(ContentSchema schema) => null;

    /// <summary>The order schema's fields are shown in -- the schema's own unless a field reads better beside another (an activator after the tags that limit it). Every field, each once.</summary>
    IReadOnlyList<ContentField> FieldsInDisplayOrder(ContentSchema schema) => schema.Fields;

    /// <summary>Whether field of schema, a list or an object, starts closed when a record is shown -- opened by the player, or by going to a field inside it (a sprite's cells, edited on its sheet).</summary>
    bool StartsClosed(ContentSchema schema, ContentField field) => false;

    /// <summary>Whether field of schema is shown for the object json is -- not one that means nothing for it as it stands (a light's reach, on an aura that emits none).</summary>
    bool IsFieldShown(ContentSchema schema, ContentField field, JsonElement json) => true;

    /// <summary>The keys of schema's fields that nothing reads in the object at objectPath, given what else the record holds. Each is hidden, or, holding a value, shown with a button that takes it out.</summary>
    /// <remarks>Beside what the schema itself says (ContentField.ReadWhen), for what depends on more than one choice of the same object.</remarks>
    IReadOnlySet<string> UnreadKeys(EditableContentRecord record, ContentPath objectPath, ContentSchema schema, JsonElement json) => System.Collections.Frozen.FrozenSet<string>.Empty;

    /// <summary>The heading field of schema is shown under, after the object's other fields and closed until opened -- for authoring aids few edits need ("Advanced"); null to show it among them.</summary>
    string? GroupOf(ContentSchema schema, ContentField field) => null;

    /// <summary>The heading of element index of field's list, with the family member it is (typeName) when the list holds a polymorphic family -- "[0]" or "[0] DirectHeal" unless a list's elements have a name of their own ("Group 0").</summary>
    string ElementTitle(ContentField field, int index, string? typeName) => typeName is null ? $"[{index}]" : $"[{index}] {typeName}";

    /// <summary>What to ask before field of schema changes which family member it holds (an item's activator); null to change it at once.</summary>
    string? TypeChangeConfirmation(ContentSchema schema, ContentField field) => null;

    /// <summary>The fields a member newly chosen for field of schema starts with, ahead of any kept from the member it replaces (a potion's thrown targeting); null for none.</summary>
    JsonObject? MemberStart(ContentSchema schema, ContentField field, string memberName) => null;

    /// <summary>The records of tableName a disabled record recordId may be replaced by -- every record of it but itself, unless the source narrows it (published and enabled only).</summary>
    IReadOnlyList<ContentReferenceChoice> ReplacementChoices(string tableName, Guid recordId) =>
        [.. ReferenceChoices(tableName).Where(choice => choice.Id != recordId)];

    /// <summary>Whether field of schema, a reference, offers "New..." -- a new record of its table, named by the reference -- and why it is refused now; null for no button.</summary>
    ContentInspectorNewOffer? NewRecordOffer(ContentSchema schema, ContentField field) => null;

    /// <summary>Whether field of schema, a reference, offers "Select..." -- choosing its record by looking, on the referenced table's own tab -- with its tooltip; null for no button.</summary>
    FormattedText? SelectRecordOffer(ContentSchema schema, ContentField field) => null;

    /// <summary>Changes whenever a NewRecordOffer answer may have (a record made, deleted, disabled), so the inspector asks again; 0, the default, for answers that never change.</summary>
    int NewRecordOffersVersion => 0;

    /// <summary>The pickers drawn among the rows of json, an object of schema, each standing for lists at or below it (IsShownByPicker); those before one field in this order. None by default.</summary>
    IReadOnlyList<ContentInspectorPicker> PickersFor(ContentSchema schema, JsonElement json) => [];

    /// <summary>Whether field of schema, a list, is shown only through a picker: its own heading and elements left out, the element the picker has picked built under the picker.</summary>
    bool IsShownByPicker(ContentSchema schema, ContentField field) => false;

    /// <summary>The tooltip a field's label carries, as formatted text, in place of the hint its display name ends with; null keeps that hint.</summary>
    FormattedText? HintFor(ContentSchema schema, ContentField field) => null;

    /// <summary>Told of the field the player is being taken to (FocusField) before the rows are built again, so a picker can pick the element holding it.</summary>
    void FocusingField(ContentPath path)
    {
    }
}

/// <summary>A reference row's "New..." button: its tooltip, and why it can't be pressed now (null when it can).</summary>
/// <param name="FieldsOf">The new record's fields besides its id, given its name, when the reference needs other than its table's own (a scroll's spell is a spell); null for the table's.</param>
public sealed record ContentInspectorNewOffer(string Tooltip, string? Refusal, Func<string, JsonObject>? FieldsOf = null);

/// <summary>A "New..." the inspector asks for: a new record of TableName, and the edit pointing the reference at it, given the new record's id.</summary>
/// <param name="FieldPath">The reference's field, which undo and redo focus again.</param>
/// <param name="FieldsOf">The new record's fields given its name (ContentInspectorNewOffer.FieldsOf); null for its table's own.</param>
public sealed record ContentInspectorNewReference(string TableName, Func<Guid, Action<EditableContentRecord>> PointAt, string FieldPath, Func<string, JsonObject>? FieldsOf = null);

/// <summary>Where a choice is made: the record, the path and schema of the object holding the field, and the field.</summary>
public readonly record struct ContentInspectorPlace(EditableContentRecord Record, ContentPath ObjectPath, ContentSchema Schema, ContentField Field);

/// <summary>A property row no field holds, placed before BeforeKey's row (first, when null): Label and a list of Choices, the one shown read from the object by Current, Chosen called with the one picked and the object as it stands.</summary>
public sealed record ContentInspectorChoice(string Label, string? BeforeKey, IReadOnlyList<string> Choices, Func<JsonElement, int> Current, Action<int> Chosen, FormattedText? Hint = null);

/// <summary>A "Select..." the inspector asks for: a record of TableName chosen on its own tab, starting at Current, and the edit pointing the reference at it, given the chosen record's id.</summary>
/// <param name="FieldPath">The reference's field, focused again on returning, and which undo and redo focus.</param>
/// <param name="RefusalOf">Why the reference can't name a record, given its id (IContentInspectorSource.ReferenceRefusal).</param>
public sealed record ContentInspectorSelectReference(string TableName, Guid? Current, Func<Guid, Action<EditableContentRecord>> PointAt, string FieldPath, Func<Guid, string?> RefusalOf);

/// <summary>A preview among an object's rows: a heading, then a host of Height filled from the object's JSON, placed before BeforeKey's row (first, when null) and filled again after every edit.</summary>
public sealed record ContentInspectorDecoration(string Title, string? BeforeKey, float Height, Action<Window, JsonElement, float> Fill)
{
    /// <summary>Whether it is placed after every field and group of the object, BeforeKey ignored (a sheet under its cell size).</summary>
    public bool AfterFields { get; init; }
}

/// <summary>
/// A picker among an object's rows standing for lists at or below it (IsShownByPicker): a heading, a host of HeightOf(object,
/// width) that Fill draws what to pick from into, and under it the rows of the list element PickedElement names -- built
/// there, wherever its list sits -- placed before BeforeKey's row (first, when null) and filled again after every edit.
/// </summary>
/// <param name="PickedElement">The element picked, given the object's JSON and path: a path ending in a list index; null for none.</param>
/// <param name="ElementTitle">The picked element's heading, given its path.</param>
public sealed record ContentInspectorPicker(string Title, string? BeforeKey, Func<JsonElement, float, float> HeightOf, Action<ContentInspectorPickerFill> Fill, Func<JsonElement, ContentPath, ContentPath?> PickedElement, Func<ContentPath, string> ElementTitle);

/// <summary>What a picker's Fill draws into: Host at Width, the object's JSON (its own copy, so a callback may read it later), path and schema, the record's problems, AddTo -- a new element at the end of the list at a path: the one given, or what the list's Add makes when null -- and Change, any change to the record as one step, described.</summary>
public sealed record ContentInspectorPickerFill(Window Host, JsonElement Json, ContentPath ObjectPath, ContentSchema Schema, float Width, IReadOnlyList<ContentFieldProblem> Problems, Action<ContentPath, JsonNode?> AddTo, Action<string, Action<EditableContentRecord>> Change);

/// <summary>An edit the inspector asks for: what it is called, what it does to the record, and whether it changes which rows there are.</summary>
/// <param name="MergeKey">The field it edits, so a run of edits to one field undoes in one step; null for a structural edit, or a tick in a tree of tags.</param>
public sealed record ContentInspectorEdit(string Description, Action<EditableContentRecord> Apply, string? MergeKey, bool ChangesShape)
{
    /// <summary>A question the owner asks before applying the edit (changing an item's activator); null to apply it at once. Declined, nothing changes and the rows are shown again as they were.</summary>
    public string? Confirmation { get; init; }

    /// <summary>The field the edit changed, whose control undo and redo focus again; MergeKey's field when not given.</summary>
    public string? FieldPath
    {
        get => _fieldPath ?? MergeKey;
        init => _fieldPath = value;
    }

    private readonly string? _fieldPath;
}

/// <summary>
/// The rows of one record, generated from its schemas: a row per field in schema order -- a control by the field's kind,
/// a heading for each object, list and list element, a type picker for each polymorphic value -- indented by depth.
/// </summary>
/// <remarks>
/// <para>
/// It never changes the record itself: a committed value, a reset, an add, remove or move, a type picked is handed to its
/// owner as a ContentInspectorEdit (EditRequested), which records it in the undo log and applies it. A value edit keeps
/// every row where it is; one that changes which rows there are rebuilds them on the next Update, never inside the click
/// that asked.
/// </para>
/// <para>
/// A field set in the record shows its value; one left out shows its default, dimmed. A value of the wrong kind, and a
/// key no schema declares, is shown as written, read-only. A value that differs from the comparison's baseline has a
/// revert button. Problems colour the row of their path, or the nearest row above it that is shown. The
/// record's own Id is read-only; a type change the source asks to confirm (TypeChangeConfirmation) carries the question
/// on its edit.
/// </para>
/// <para>
/// Which headings are closed and how far the rows are scrolled belong to the record shown: a rebuild (an add, a remove,
/// a heading opened or closed, undo) keeps both, and so does showing the same record again in a new host after its tab
/// reopens (RememberScroll as it closes). Another record starts open and at the top.
/// </para>
/// <para>
/// The elements of a list of objects are selected by the handle at each heading's start, in one list at a time, and
/// moved and removed together as one edit: by a selected element's own buttons, or by the keys while a handle has focus
/// (EditableRowSelection). The selection follows an edit made here; a list changed any other way (undo, a revert)
/// selects nothing, since other elements may stand at the same places.
/// </para>
/// </remarks>
public sealed class ContentInspector(ElementPoolService elementPool, ContentTypeRegistry types, IContentInspectorSource source, Action<Element> focus) : IUncommittedFieldText
{
    private const string NoneChoice = "(none)";
    private const string AddLabel = "Add";
    private const string RemoveLabel = "Remove";
    private const string MoveUpLabel = "^";
    private const string MoveDownLabel = "v";
    private const string DeleteLabel = "X";
    private const string EmptyPickedElementNote = "Empty: nothing to edit until it is filled.";
    private const float NoteHeight = 20f;
    private const float DecorationGap = 4f;
    private const string IdHint = "Unique immutable identifier.\nOther content binds to this id.";
    private const string DisabledHint = "Kept whole, but not loaded: the game and its saves never see it. Enable puts it back";
    private const string ReplacementHint = "What everything naming this record gets instead; none, and whatever names it is an error";
    private static readonly HashSet<string> EnvelopeKeys = new(StringComparer.Ordinal) { ContentTable.DisabledKey, ContentTable.ReplacementKey };

    private readonly Dictionary<string, Element> _rowsByPath = new(StringComparer.Ordinal);
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);

    /// <summary>The headings that start closed (StartsClosed, a group) the player has opened, by path; a group's is its object's path, "#", and its heading.</summary>
    private readonly HashSet<string> _opened = new(StringComparer.Ordinal);
    private readonly List<(Window Host, ContentInspectorDecoration Decoration, ContentPath ObjectPath)> _decorations = [];
    private readonly Dictionary<Element, ContentFieldDifference> _ownDifferences = [];
    private readonly HashSet<Element> _removedRows = [];

    /// <summary>A list whose elements have headings of their own: the object and field holding it, its path, and each element's heading, in order.</summary>
    private sealed record ListRows(ContentPath ObjectPath, ContentField Field, ContentPath Path, List<FieldSectionHeader> Headers);

    /// <summary>Every open list whose elements can be selected, by path.</summary>
    private readonly Dictionary<string, ListRows> _listRows = new(StringComparer.Ordinal);

    private readonly EditableRowSelection _rowSelection = new();

    /// <summary>The list _rowSelection's rows are of; null while nothing has been selected.</summary>
    private ContentPath? _selectedList;

    /// <summary>The selected list as it stood when the selection last followed it; a list that reads otherwise was changed by something else.</summary>
    private string? _selectedListJson;

    /// <summary>An edit moved or removed the focused element, so the one now focused is scrolled to once the rows are rebuilt.</summary>
    private bool _revealsFocusedElement;

    /// <summary>Each row showing "New...", with the field it offers it for: asked again whenever the source's NewRecordOffersVersion moves.</summary>
    private readonly List<(FieldRow Row, ContentSchema Schema, ContentField Field)> _newOfferRows = [];
    private int _newOffersVersion;

    /// <summary>Each row's list of choices the source may narrow (Offers): the value's path, the list it was built with, and the list for the value the record holds now.</summary>
    private readonly List<(ContentPath ValuePath, IReadOnlyList<string> Shown, Func<JsonElement?, IReadOnlyList<string>> ChoicesNow)> _narrowedRows = [];

    /// <summary>The fields each object's rows were built for (ShownFieldsOf).</summary>
    private readonly List<(ContentPath Path, List<(ContentField Field, bool IsRead)> Shown)> _shownFields = [];

    /// <summary>An edit changed what a row should offer, or which fields have one: the rows are built again once no list is open.</summary>
    private bool _choicesAreStale;
    private bool _showsChangedOnly;

    private Window? _host;
    private EditableContentRecord? _record;
    private IReadOnlyList<ContentFieldProblem> _problems = [];
    private ContentComparison? _comparison;
    private string _removedRowsBuiltFor = string.Empty;
    private bool _rebuildRequested;

    private float _builtRowWidth;
    private ContentPath? _pendingFocus;

    /// <summary>The section an Add just asked for, scrolled to the top of the rows once they are rebuilt with it.</summary>
    private ContentPath? _pendingTopRow;

    /// <summary>The record whose closed headings (_collapsed) and scroll position (_rememberedScroll) are kept.</summary>
    private EditableContentRecord? _stateRecord;
    private Vector2 _rememberedScroll;

    /// <summary>Raised with every edit the player makes; the owner applies it.</summary>
    public event Action<ContentInspectorEdit>? EditRequested;

    /// <summary>Raised when the player presses "New..." on a reference row; the owner makes the record and points the reference at it.</summary>
    public event Action<ContentInspectorNewReference>? NewReferenceRequested;

    /// <summary>Raised when the player presses "Select..." on a reference row; the owner opens the referenced table's tab to choose a record there.</summary>
    public event Action<ContentInspectorSelectReference>? SelectReferenceRequested;

    /// <summary>A reference row's button that makes a new record for it to name.</summary>
    public const string NewReferenceLabel = "New...";

    /// <summary>A reference row's button that chooses its record on the referenced table's tab.</summary>
    public const string SelectReferenceLabel = "Select...";
    public EditableContentRecord? Record => _record;

    /// <summary>What a record shown is compared with, asked each time its rows are built or refreshed; null (or no answer) marks nothing.</summary>
    public Func<EditableContentRecord, ContentComparison?>? ComparisonOf { get; set; }

    /// <summary>
    /// Shows only what differs from the comparison's baseline -- each changed or removed value, what it holds and every
    /// heading above it -- from the next rebuild on. Which rows show is decided when they are built, so a value typed back
    /// to the baseline stays where it is until the rows are built again.
    /// </summary>
    public bool ShowsChangedOnly
    {
        get => _showsChangedOnly;
        set
        {
            if (_showsChangedOnly == value)
            {
                return;
            }

            _showsChangedOnly = value;
            _rebuildRequested = _record is not null;
        }
    }

    /// <summary>Puts the rows in host from now on -- a scrolling window whose children tile down. Nothing is shown in it until Show.</summary>
    public void Attach(Window host)
    {
        _host = host;
        _record = null;
        _rebuildRequested = false;
        _rowSelection.Changed -= ShowSelection;
        _rowSelection.RemoveRequested -= RemoveSelected;
        _rowSelection.MoveRequested -= MoveSelected;
        _rowSelection.Changed += ShowSelection;
        _rowSelection.RemoveRequested += RemoveSelected;
        _rowSelection.MoveRequested += MoveSelected;
        _listRows.Clear();
        _rowsByPath.Clear();
        _newOfferRows.Clear();
        ForgetNarrowedRows();
        _decorations.Clear();
    }

    /// <summary>Shows record, rebuilding every row, with problems on them -- where it was scrolled to, when it is the record shown last. Text typed for the record shown until now is committed to it first.</summary>
    public void Show(EditableContentRecord record, IReadOnlyList<ContentFieldProblem> problems)
    {
        CommitUncommitted();
        if (!ReferenceEquals(record, _stateRecord))
        {
            _collapsed.Clear();
            _opened.Clear();
            ForgetSelection();
            _stateRecord = record;
            _rememberedScroll = Vector2.Zero;
        }
        else if (ReferenceEquals(record, _record))
        {
            RememberScroll();
        }

        _record = record;
        _problems = problems;
        Rebuild();
    }

    /// <summary>Keeps how far the rows are scrolled, so showing the same record again -- in a new host, once its tab reopens -- puts it back.</summary>
    public void RememberScroll()
    {
        if (_host is { } host && _record is not null)
        {
            _rememberedScroll = host.ScrollOffset;
        }
    }

    /// <summary>After a value edit: colours the rows for problems, marks what differs and fills each preview again, keeping every row -- unless what was removed changed, which rebuilds them on the next Update.</summary>
    public void Refresh(IReadOnlyList<ContentFieldProblem> problems)
    {
        _problems = problems;
        _comparison = _record is { } record ? ComparisonOf?.Invoke(record) : null;
        if (RemovedRowsKey(_comparison) != _removedRowsBuiltFor)
        {
            _rebuildRequested = true;
            return;
        }

        ApplyProblems();
        ApplyDifferences();
        RefillDecorations();
        _choicesAreStale = HaveChoicesOrFieldsChanged();
    }

    private bool HaveChoicesOrFieldsChanged()
    {
        if (_record is not { } record)
        {
            return false;
        }

        using var document = JsonDocument.Parse(record.Json);
        foreach (var (path, shown) in _shownFields)
        {
            if (ElementAt(document.RootElement, path) is not { ValueKind: JsonValueKind.Object } json
                || ContentSchemas.ObjectSchemaAt(types, record.ValueType, record.Root, path) is not { } schema
                || !ShownFieldsOf(json, schema, path).SequenceEqual(shown))
            {
                return true;
            }
        }

        foreach (var (valuePath, shown, choicesNow) in _narrowedRows)
        {
            if (!choicesNow(ElementAt(document.RootElement, valuePath)).SequenceEqual(shown))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsAListOpen => _rowsByPath.Values.Any(static row => row is FieldRow { Editor: DropdownField { IsListOpen: true } or SearchableChoiceField { IsListOpen: true } or ChosenLabelsField { IsListOpen: true } });

    /// <summary>Rebuilds every row on the next Update, with problems on them -- after an edit that changed which rows there are, or undo.</summary>
    public void RequestRebuild(IReadOnlyList<ContentFieldProblem> problems)
    {
        _problems = problems;
        _rebuildRequested = true;
    }

    /// <summary>Shows no record: every row goes, its typed text committed first, and message is shown instead when there is one.</summary>
    public void Clear(string? message)
    {
        CommitUncommitted();
        _record = null;
        _rebuildRequested = false;
        _listRows.Clear();
        ForgetSelection();
        _rowsByPath.Clear();
        _newOfferRows.Clear();
        ForgetNarrowedRows();
        _decorations.Clear();
        _ownDifferences.Clear();
        _removedRows.Clear();
        _comparison = null;
        if (_host is not { } host)
        {
            return;
        }

        elementPool.CloseAllChildren(host);
        if (message is not null)
        {
            AddNote(message, depth: 0);
        }
    }

    /// <summary>Takes the player to the field at path: opens every heading above it and focuses its control.</summary>
    public void FocusField(ContentPath path)
    {
        source.FocusingField(path);
        for (var ancestor = path; !ancestor.IsRoot; ancestor = ancestor.Parent)
        {
            _collapsed.Remove(ancestor.Text);
            _opened.Add(ancestor.Text);
        }

        _pendingFocus = path;
        _rebuildRequested = true;
    }

    /// <summary>The path of the field whose control holds focus, or of the heading that does; null when none does.</summary>
    public ContentPath? FocusedPath
    {
        get
        {
            foreach (var (pathText, row) in _rowsByPath)
            {
                if ((row.IsFocused || row is FieldRow { Editor.IsFocused: true }) && ContentPath.TryParse(pathText, out var path))
                {
                    return path;
                }
            }

            return null;
        }
    }

    /// <summary>Puts back a field's typed, uncommitted text; false when no row had any.</summary>
    public bool RevertUncommitted()
    {
        foreach (var row in _rowsByPath.Values)
        {
            if (row is FieldRow fieldRow && fieldRow.RevertUncommitted())
            {
                return true;
            }
        }

        return PickerElements().Any(static element => element switch
        {
            NumericField numeric => numeric.RevertTypedText(),
            ColorField color => color.RevertTypedText(),
            _ => false,
        });
    }

    /// <summary>Commits a field's typed, uncommitted text, as Enter would -- before a save, or anything that takes the rows away; false when no row or picker had any.</summary>
    public bool CommitUncommitted()
    {
        if (_isCommittingTypedText)
        {
            return false;
        }

        _isCommittingTypedText = true;
        try
        {
            foreach (var row in _rowsByPath.Values)
            {
                if (row is FieldRow fieldRow && fieldRow.CommitUncommitted())
                {
                    return true;
                }
            }

            foreach (var element in PickerElements())
            {
                switch (element)
                {
                    case NumericField { HasTypedText: true } numeric:
                        numeric.CommitTypedText();
                        return true;
                    case ColorField { HasTypedText: true } color:
                        color.CommitTypedText();
                        return true;
                }
            }

            return false;
        }
        finally
        {
            _isCommittingTypedText = false;
        }
    }

    private bool _isCommittingTypedText;

    /// <summary>Everything the previews and pickers were filled with, whose fields are no rows of the inspector's own.</summary>
    private IEnumerable<Element> PickerElements() => _decorations.SelectMany(static decoration => DescendantsOf(decoration.Host));

    private static IEnumerable<Element> DescendantsOf(Element element) =>
        element.ChildElements.SelectMany(static child => DescendantsOf(child).Prepend(child));

    public void Update()
    {
        RefreshNewOffers();
        if (_choicesAreStale && !IsAListOpen)
        {
            _pendingFocus ??= FocusedPath;
            _rebuildRequested = true;
        }

        if (_record is not null && System.Math.Abs(RowWidth - _builtRowWidth) > 0.5f)
        {
            _rebuildRequested = true;
        }

        if (!_rebuildRequested)
        {
            return;
        }

        CommitUncommitted();
        _rebuildRequested = false;
        RememberScroll();
        Rebuild();
        if (_pendingFocus is { } path)
        {
            _pendingFocus = null;
            switch (RowAtOrAbove(path))
            {
                case FieldRow row:
                    focus(row.Editor);
                    row.BringIntoView();
                    break;
                case { } heading:
                    heading.BringIntoView();
                    break;
            }
        }
    }

    /// <summary>Each "New..." button enabled, with its tooltip, as the source answers now -- only once its NewRecordOffersVersion has moved.</summary>
    private void RefreshNewOffers()
    {
        var version = source.NewRecordOffersVersion;
        if (version == _newOffersVersion)
        {
            return;
        }

        _newOffersVersion = version;
        foreach (var (row, schema, field) in _newOfferRows)
        {
            if (row.ActionButtons is [var button, ..] && source.NewRecordOffer(schema, field) is { } offer)
            {
                button.Enabled = offer.Refusal is null;
                button.TooltipText = offer.Refusal ?? offer.Tooltip;
            }
        }
    }

    /// <summary>The row of path, or of the nearest path above it that has one.</summary>
    private Element? RowAtOrAbove(ContentPath path)
    {
        for (var current = path; ; current = current.Parent)
        {
            if (_rowsByPath.TryGetValue(current.Text, out var row))
            {
                return row;
            }

            if (current.IsRoot)
            {
                return null;
            }
        }
    }

    /// <summary>The tooltip for field's label: the source's own, else the hint its display name ends with.</summary>
    private FormattedText? HintOf(ContentSchema schema, ContentField field, string? hint)
    {
        if (source.HintFor(schema, field) is { } own)
        {
            return own;
        }

        return ContentFieldLabels.HintText(hint);
    }

    /// <summary>The rows' width: the host's content width as if its scrollbar were shown, whether it is or not, so the bar coming and going never changes it.</summary>
    private float RowWidth => System.Math.Max(200f, (_host is { } host ? host.ContentSize.X + host.ScrollbarGutterSize.X : 400f) - WindowChrome.ScrollbarThickness - 4f);

    private void Rebuild()
    {
        if (_host is not { } host || _record is not { } record)
        {
            return;
        }

        var hadHandleFocused = _listRows.Values.Any(static list => list.Headers.Any(static header => header.SelectionHandle is { IsFocused: true }));
        elementPool.CloseAllChildren(host);
        _listRows.Clear();
        _rowsByPath.Clear();
        _newOfferRows.Clear();
        ForgetNarrowedRows();
        _decorations.Clear();
        _removedRows.Clear();
        _builtRowWidth = RowWidth;
        _comparison = ComparisonOf?.Invoke(record);
        _removedRowsBuiltFor = RemovedRowsKey(_comparison);

        using var document = JsonDocument.Parse(record.Json);
        var schema = types.GetValueCodec(record.ValueType).Schema;
        BuildDisabledSection(document.RootElement, record, schema);
        BuildObject(document.RootElement, schema, ContentPath.Root, depth: 0, isRoot: true);
        ApplyProblems();
        ApplyDifferences();
        if (_showsChangedOnly)
        {
            HideUnchangedRows(host);
        }

        RefillDecorations();
        host.ScrollTo(_rememberedScroll);
        if (_pendingTopRow is { } topRow)
        {
            _pendingTopRow = null;
            if (_rowsByPath.TryGetValue(topRow.Text, out var row))
            {
                row.BringToTopOfView();
            }
        }

        RestoreSelection(host, hadHandleFocused);
    }

    /// <summary>
    /// Shows the selection on rows just rebuilt, letting go of it when its list is no longer shown or was changed by
    /// something else, and of each element hidden. A handle that had focus gives it to the focused element's new one, or to
    /// the rows' own window, so a key pressed again is never taken by what is around the inspector.
    /// </summary>
    private void RestoreSelection(Window host, bool hadHandleFocused)
    {
        if (_selectedList is { } path)
        {
            if (_listRows.TryGetValue(path.Text, out var list) && JsonOf(path) == _selectedListJson)
            {
                _rowSelection.ShowOnly(ShownElementsOf(list));
            }
            else
            {
                ForgetSelection();
            }
        }

        ShowSelection();
        var reveals = _revealsFocusedElement;
        _revealsFocusedElement = false;
        if (FocusedElementHandle is { } handle)
        {
            if (hadHandleFocused)
            {
                focus(handle);
            }

            if (reveals)
            {
                handle.BringIntoView();
            }
        }
        else if (hadHandleFocused)
        {
            focus(host);
        }
    }

    private static List<int> ShownElementsOf(ListRows list) => [.. Enumerable.Range(0, list.Headers.Count).Where(index => list.Headers[index].IsVisible)];

    private ListRows? SelectedListRows => _selectedList is { } path ? _listRows.GetValueOrDefault(path.Text) : null;

    /// <summary>The handle of the element the keys move from; null for none.</summary>
    private RowSelectionHandle? FocusedElementHandle =>
        SelectedListRows is { } list && _rowSelection.FocusedRow is { } focused && focused < list.Headers.Count ? list.Headers[focused].SelectionHandle : null;

    private string? JsonOf(ContentPath path) => _record?.Find(path)?.ToJsonString();

    private void ForgetSelection()
    {
        _selectedList = null;
        _selectedListJson = null;
        _rowSelection.SetRows(0);
    }

    private IReadOnlyList<int> ElementsActedOnFrom(ListRows list, int index) => list.Path.Equals(_selectedList) ? _rowSelection.RowsActedOnFrom(index) : [index];

    /// <summary>Shows which elements are selected, and has each one's buttons allow and say what they would do now.</summary>
    private void ShowSelection()
    {
        foreach (var list in _listRows.Values)
        {
            var isSelectedList = list.Path.Equals(_selectedList);
            for (var index = 0; index < list.Headers.Count; index++)
            {
                var header = list.Headers[index];
                header.SelectionHandle?.Show(isSelectedList && _rowSelection.IsSelected(index), isSelectedList && _rowSelection.ShowsFocusOn(index));
                EditableRowButtons.Show(ElementsActedOnFrom(list, index), list.Headers.Count, header.Buttons[0], header.Buttons[1], header.Buttons[2]);
            }
        }
    }

    private void ClickHandle(ListRows list, int index, RowSelectionHandle handle)
    {
        if (!list.Path.Equals(_selectedList))
        {
            _selectedList = list.Path;
            _selectedListJson = JsonOf(list.Path);
            _rowSelection.SetRows(list.Headers.Count);
            _rowSelection.ShowOnly(ShownElementsOf(list));
        }

        _rowSelection.Click(index, handle.InputModifiers);
    }

    private bool OnHandleKeyPressed(RowSelectionHandle handle, Keys key)
    {
        if (_host is not { } host || !_rowSelection.HandleKey(key, handle.InputModifiers, (int)(host.ContentSize.Y / FieldRow.RowHeight)))
        {
            return false;
        }

        if (FocusedElementHandle is { } focused)
        {
            focus(focused);
            focused.BringIntoView();
        }

        return true;
    }

    private void RemoveSelected(IReadOnlyList<int> indexes)
    {
        if (SelectedListRows is { } list)
        {
            RequestRemove(list, indexes);
        }
    }

    private void MoveSelected(IReadOnlyList<int> indexes, int step)
    {
        if (SelectedListRows is { } list)
        {
            RequestMove(list, indexes, step);
        }
    }

    private void RequestRemove(ListRows list, IReadOnlyList<int> indexes) =>
        RequestElementsChange(
            list,
            indexes,
            new ContentInspectorEdit($"Remove {NameOf(list, indexes)}", record => record.RemoveElements(list.ObjectPath, list.Field.Key, indexes), null, ChangesShape: true) { FieldPath = indexes.Count == 1 ? list.Path.Element(indexes[0]).Text : list.Path.Text },
            () => _rowSelection.Removed(indexes));

    private void RequestMove(ListRows list, IReadOnlyList<int> indexes, int step) =>
        RequestElementsChange(
            list,
            indexes,
            new ContentInspectorEdit($"Move {NameOf(list, indexes)} {(step < 0 ? "up" : "down")}", record => record.MoveElements(list.ObjectPath, list.Field.Key, indexes, step), null, ChangesShape: true) { FieldPath = list.Path.Text },
            () => _rowSelection.Moved(indexes, step));

    /// <summary>"Entries[2]", or "3 of Entries" for several.</summary>
    private static string NameOf(ListRows list, IReadOnlyList<int> indexes)
    {
        var label = ContentFieldLabels.LabelOf(list.Field);
        return indexes.Count == 1 ? $"{label}[{indexes[0]}]" : $"{indexes.Count} of {label}";
    }

    /// <summary>Asks for edit, which acts on the elements of list at indexes; once the owner has applied it, a selection in that list follows them.</summary>
    private void RequestElementsChange(ListRows list, IReadOnlyList<int> indexes, ContentInspectorEdit edit, Action follow)
    {
        var before = JsonOf(list.Path);
        Request(edit);
        var after = JsonOf(list.Path);
        if (after == before || !list.Path.Equals(_selectedList))
        {
            return;
        }

        _selectedListJson = after;
        _revealsFocusedElement = _rowSelection.FocusedRow is { } focused && indexes.Contains(focused);
        follow();
    }

    /// <summary>What the removed rows were built for: every Removed difference's place in the baseline, so a refresh that removes or brings back something rebuilds.</summary>
    private static string RemovedRowsKey(ContentComparison? comparison) =>
        comparison is null ? string.Empty : string.Join("|", comparison.Differences.Where(difference => difference.Kind == ContentDifferenceKind.Removed).Select(difference => difference.BaselinePath!.Text));

    /// <summary>The Removed differences that need a row of their own in what path holds: list elements, and keys no schema row shows.</summary>
    private IEnumerable<ContentFieldDifference> RemovedRowsIn(ContentPath path) =>
        _comparison?.Differences.Where(difference => difference.Kind == ContentDifferenceKind.Removed && path.Equals(difference.RemovedFrom)) ?? [];

    /// <summary>For a disabled record ("off"), a section above its fields: the heading, and what replaces it ("rep") -- picked from what the source allows, or none.</summary>
    private void BuildDisabledSection(JsonElement root, EditableContentRecord record, ContentSchema schema)
    {
        if (!root.TryGetProperty(ContentTable.DisabledKey, out var disabled) || disabled.ValueKind != JsonValueKind.True)
        {
            return;
        }

        AddHeader(ContentPath.Root.Key(ContentTable.DisabledKey), "Disabled", 0, isCollapsible: false, isExpanded: true, [], hint: DisabledHint);
        var choices = source.ReplacementChoices(record.TableName, record.Id).OrderBy(static choice => choice.Label, ContentFieldValues.ChoiceOrder).ToList();
        List<string> labels = [NoneChoice, .. choices.Select(choice => choice.Label)];
        var selected = 0;
        var hasReplacement = root.TryGetProperty(ContentTable.ReplacementKey, out var replacement);
        Guid replacementId = default;
        if (hasReplacement && replacement.ValueKind == JsonValueKind.String && ContentGuid.TryParse(replacement.GetString()!, out replacementId))
        {
            var index = choices.ToList().FindIndex(choice => choice.Id == replacementId);
            if (index < 0)
            {
                labels.Add(ContentGuid.Format(replacementId));
                index = labels.Count - 2;
            }

            selected = index + 1;
        }

        Guid? unlistedId = labels.Count > choices.Count + 1 ? replacementId : null;
        var path = ContentPath.Root.Key(ContentTable.ReplacementKey);
        var row = AddFieldRow(path, new FieldEditorDescription("Replacement", FieldValueKind.SearchableChoice) { Depth = 1, Choices = [.. labels], IsSet = hasReplacement, Hint = ReplacementHint }, FieldValue.OfChoice(selected));
        row.Committed += chosen =>
        {
            Guid? chosenReplacement = chosen.ChoiceIndex <= 0 ? null : chosen.ChoiceIndex <= choices.Count ? choices[chosen.ChoiceIndex - 1].Id : unlistedId;
            var held = record.Root[ContentTable.ReplacementKey]?.ToJsonString();
            if (chosenReplacement is not { } chosenReplacementId)
            {
                if (held is null)
                {
                    return;
                }

                Request(new ContentInspectorEdit("Remove Replacement", target => target.RemoveField(ContentPath.Root, ContentTable.ReplacementKey), path.Text, ChangesShape: false));
                return;
            }

            var chosenId = ContentGuid.Format(chosenReplacementId);
            if (held == JsonValue.Create(chosenId).ToJsonString())
            {
                return;
            }

            Request(new ContentInspectorEdit("Change Replacement", target => target.SetField(ContentPath.Root, schema, ContentTable.ReplacementKey, JsonValue.Create(chosenId)), path.Text, ChangesShape: false));
        };
    }

    /// <summary>The fields of the object json at path that get a row, in display order, and whether anything reads each: one nothing reads is there only while it holds a value to take out.</summary>
    private List<(ContentField Field, bool IsRead)> ShownFieldsOf(JsonElement json, ContentSchema schema, ContentPath path)
    {
        var unreadKeys = source.UnreadKeys(_record!, path, schema, json);
        var shown = new List<(ContentField Field, bool IsRead)>();
        foreach (var field in source.FieldsInDisplayOrder(schema))
        {
            var isRead = schema.IsRead(field, json) && !unreadKeys.Contains(field.Key);
            if (source.IsFieldShown(schema, field, json) && (isRead || ContentSchema.HoldsMoreThanDefault(field, json)))
            {
                shown.Add((field, isRead));
            }
        }

        return shown;
    }

    private void BuildObject(JsonElement json, ContentSchema schema, ContentPath path, int depth, bool isRoot)
    {
        var decoration = source.DecorationFor(schema);
        if (decoration is { BeforeKey: null, AfterFields: false })
        {
            AddDecoration(decoration, path, depth);
        }

        var choice = source.ChoiceFor(schema);
        if (choice is { BeforeKey: null })
        {
            AddChoice(choice, json, path, depth);
        }

        var pickers = source.PickersFor(schema, json);
        AddPickersBefore(null);

        var grouped = new List<(string Group, (ContentField Field, bool IsRead) Shown)>();
        var shownFields = ShownFieldsOf(json, schema, path);
        _shownFields.Add((path, shownFields));
        foreach (var (field, isRead) in shownFields)
        {
            if (source.GroupOf(schema, field) is { } group)
            {
                grouped.Add((group, (field, isRead)));
                continue;
            }

            if (decoration is { BeforeKey: { } beforeKey, AfterFields: false } && beforeKey == field.Key)
            {
                AddDecoration(decoration, path, depth);
            }

            if (choice is { BeforeKey: { } choiceBeforeKey } && choiceBeforeKey == field.Key)
            {
                AddChoice(choice, json, path, depth);
            }

            AddPickersBefore(field.Key);

            var has = json.TryGetProperty(field.Key, out var value);
            BuildField(has ? value : null, field, schema, path, depth, isRead);
            if (_record is { } record && source.NoteFor(schema, field, record) is { } note)
            {
                AddNote(note, depth + 1);
            }
        }

        foreach (var group in grouped.Select(static grouped => grouped.Group).Distinct())
        {
            BuildGroup(json, schema, path, depth, group, [.. grouped.Where(grouped => grouped.Group == group).Select(static grouped => grouped.Shown)]);
        }

        if (decoration is { AfterFields: true })
        {
            AddDecoration(decoration, path, depth);
        }

        foreach (var property in json.EnumerateObject())
        {
            if (schema.HasKey(property.Name) || property.Name == ContentWriter.DiscriminatorKey || (isRoot && EnvelopeKeys.Contains(property.Name)))
            {
                continue;
            }

            AddRawRow($"{property.Name} (unknown field)", property.Value, path, property.Name, depth);
        }

        foreach (var removed in RemovedRowsIn(path))
        {
            var key = removed.BaselinePath!.Last.Key;
            if (removed.IsRemovedElement || key is null || schema.HasKey(key))
            {
                continue;
            }

            var label = isRoot && key == ContentTable.DisabledKey ? "Disabled" : isRoot && key == ContentTable.ReplacementKey ? "Replacement" : $"{key} (unknown field)";
            AddRemovedRow(removed, label, depth);
        }

        void AddPickersBefore(string? key)
        {
            foreach (var picker in pickers)
            {
                if (picker.BeforeKey == key)
                {
                    AddPicker(picker, json, path, depth);
                }
            }
        }
    }

    /// <summary>The fields of schema the source groups under group (GroupOf): a heading closed until opened -- or until a field under it is gone to --, then the fields one level in.</summary>
    private void BuildGroup(JsonElement json, ContentSchema schema, ContentPath objectPath, int depth, string group, IReadOnlyList<(ContentField Field, bool IsRead)> fields)
    {
        var key = $"{objectPath.Text}#{group}";
        if (_pendingFocus is { } focus && fields.Any(shown => focus.IsWithin(objectPath.Key(shown.Field.Key))))
        {
            _opened.Add(key);
        }

        var isExpanded = _opened.Contains(key);
        var host = _host!;
        var header = elementPool.CreateElement<FieldSectionHeader>(host, RowOptions(FieldRow.RowHeight, WindowPalette.HeaderBackground));
        header.Configure(group, depth, isCollapsible: true, isExpanded, []);
        header.ExpandToggled += expanded =>
        {
            if (expanded)
            {
                _opened.Add(key);
            }
            else
            {
                _opened.Remove(key);
            }

            _rebuildRequested = true;
        };
        host.AddChild(header);
        if (!isExpanded)
        {
            return;
        }

        foreach (var (field, isRead) in fields)
        {
            var has = json.TryGetProperty(field.Key, out var value);
            BuildField(has ? value : null, field, schema, objectPath, depth + 1, isRead);
            if (_record is { } record && source.NoteFor(schema, field, record) is { } note)
            {
                AddNote(note, depth + 2);
            }
        }
    }

    /// <summary>A value only the baseline holds, where the record no longer has a row for it: a dimmed label reading Removed, and a button that puts it back.</summary>
    private void AddRemovedRow(ContentFieldDifference removed, string label, int depth)
    {
        var host = _host!;
        var description = new FieldEditorDescription($"{label} (removed)", FieldValueKind.ReadOnlyText) { Depth = depth, IsSet = false, IsLabelOnly = true };
        var row = elementPool.CreateElement<FieldRow>(host, RowOptions(FieldRow.HeightOf(description), WindowPalette.PanelBackgroundColor));
        row.Configure(description, FieldValue.OfText(string.Empty));
        host.AddChild(row);
        var baselineName = _comparison?.BaselineName ?? string.Empty;
        row.SetChangeMarker(true, $"Removed: {baselineName} has it", $"Put it back as {baselineName} has it");
        row.RevertRequested += () => RequestRevert(removed);
        _removedRows.Add(row);
    }

    private void BuildField(JsonElement? value, ContentField field, ContentSchema schema, ContentPath objectPath, int depth, bool isRead)
    {
        var path = objectPath.Key(field.Key);
        switch (field.Kind)
        {
            case ContentFieldKind.Object:
                BuildObjectField(value, field, schema, objectPath, path, depth);
                return;
            case ContentFieldKind.Polymorphic:
                BuildPolymorphicField(value, field, schema, objectPath, path, depth);
                return;
            case ContentFieldKind.List:
                BuildListField(value, field, schema, objectPath, path, depth, isRead);
                return;
            default:
                BuildScalarField(value, field, field.Kind, schema, objectPath, path, depth, isRead);
                return;
        }
    }

    /// <summary>Whether the heading at path is open: one that starts closed (StartsClosed) once opened, any other until closed.</summary>
    private bool IsExpanded(ContentPath path, bool startsClosed) => startsClosed ? _opened.Contains(path.Text) : !_collapsed.Contains(path.Text);

    private void BuildObjectField(JsonElement? value, ContentField field, ContentSchema schema, ContentPath objectPath, ContentPath path, int depth)
    {
        if (value is { } present && present.ValueKind != JsonValueKind.Object)
        {
            AddRawRow(ContentFieldLabels.LabelOf(field), present, objectPath, field.Key, depth);
            return;
        }

        var isSet = value is not null;
        var isExpanded = isSet && IsExpanded(path, source.StartsClosed(schema, field));
        FormattedText[] buttons = isSet ? field.IsRequired ? [] : [RemoveLabel] : [AddLabel];
        var (label, hint) = ContentFieldLabels.Split(field.DisplayName);
        var header = AddHeader(path, label + (isSet ? string.Empty : " (none)"), depth, isCollapsible: isSet, isExpanded, buttons, hint: HintOf(schema, field, hint));
        header.ButtonClicked += _ =>
        {
            if (!isSet)
            {
                _pendingTopRow = path;
            }

            Request(isSet
                ? new ContentInspectorEdit($"Remove {ContentFieldLabels.LabelOf(field)}", record => record.RemoveField(objectPath, field.Key), null, ChangesShape: true) { FieldPath = path.Text }
                : new ContentInspectorEdit($"Add {ContentFieldLabels.LabelOf(field)}", record => record.SetField(objectPath, schema, field.Key, new JsonObject()), null, ChangesShape: true) { FieldPath = path.Text });
        };

        if (isExpanded && value is { } objectJson && ContentSchemas.OfValue(types, field, objectJson) is { } childSchema)
        {
            BuildObject(objectJson, childSchema, path, depth + 1, isRoot: false);
        }
    }

    private void BuildPolymorphicField(JsonElement? value, ContentField field, ContentSchema schema, ContentPath objectPath, ContentPath path, int depth)
    {
        if (value is { } present && present.ValueKind != JsonValueKind.Object)
        {
            AddRawRow(ContentFieldLabels.LabelOf(field), present, objectPath, field.Key, depth);
            return;
        }

        var memberNames = MemberChoices(field, objectPath, value);
        Narrows(path, memberNames, now => MemberChoices(field, objectPath, now));
        var choices = field.IsRequired ? memberNames.ToList() : [NoneChoice, .. memberNames];
        var name = value is { } json ? ContentSchemas.DiscriminatorOf(json) : null;
        var selected = name is null ? (field.IsRequired ? -1 : 0) : choices.IndexOf(name);
        var oldSchema = value is { } oldJson ? ContentSchemas.MemberSchema(types, field.ValueType!, oldJson) : null;

        var (label, hint) = ContentFieldLabels.Split(field.DisplayName);
        var row = AddFieldRow(path, new FieldEditorDescription(label, FieldValueKind.Choice) { Depth = depth, Choices = [.. choices], IsSet = value is not null, Hint = HintOf(schema, field, hint) }, FieldValue.OfChoice(selected));
        var confirmation = value is null ? null : source.TypeChangeConfirmation(schema, field);
        row.Committed += chosen =>
        {
            var chosenName = choices[chosen.ChoiceIndex];
            if (chosenName == NoneChoice)
            {
                Request(new ContentInspectorEdit($"Remove {ContentFieldLabels.LabelOf(field)}", record => record.RemoveField(objectPath, field.Key), null, ChangesShape: true) { Confirmation = confirmation, FieldPath = path.Text });
                return;
            }

            if (!types.TryGetMember(field.ValueType!, chosenName, out var codec))
            {
                return;
            }

            Request(new ContentInspectorEdit($"Make {ContentFieldLabels.LabelOf(field)} {chosenName}", record => record.ChangeType(objectPath, schema, field.Key, chosenName, oldSchema, codec.Schema, source.MemberStart(schema, field, chosenName)), null, ChangesShape: true) { Confirmation = confirmation, FieldPath = path.Text });
        };

        if (value is { } memberJson && oldSchema is not null && !_collapsed.Contains(path.Text))
        {
            BuildObject(memberJson, oldSchema, path, depth + 1, isRoot: false);
        }
    }

    /// <param name="isRead">Whether anything reads the list: one held where nothing does has Remove for all of it in place of Add.</param>
    private void BuildListField(JsonElement? value, ContentField field, ContentSchema schema, ContentPath objectPath, ContentPath path, int depth, bool isRead)
    {
        if (source.IsShownByPicker(schema, field))
        {
            return;
        }

        if (value is { } present && present.ValueKind != JsonValueKind.Array)
        {
            AddRawRow(ContentFieldLabels.LabelOf(field), present, objectPath, field.Key, depth);
            return;
        }

        var count = value?.GetArrayLength() ?? 0;
        var removedElements = new Queue<ContentFieldDifference>(RemovedRowsIn(path).Where(removed => removed.IsRemovedElement).OrderBy(removed => removed.BaselinePath!.Last.Index));
        var isExpanded = IsExpanded(path, source.StartsClosed(schema, field));
        var (label, hint) = ContentFieldLabels.Split(field.DisplayName);
        var header = AddHeader(path, $"{label} ({count})", depth, isCollapsible: count > 0 || removedElements.Count > 0, isExpanded, [isRead ? AddLabel : RemoveLabel], hint: HintOf(schema, field, hint));
        header.ButtonClicked += _ =>
        {
            if (!isRead)
            {
                Request(new ContentInspectorEdit($"Remove {ContentFieldLabels.LabelOf(field)}", record => record.RemoveField(objectPath, field.Key), null, ChangesShape: true) { FieldPath = path.Text });
            }
            else if (NewElement(field, objectPath) is { } element)
            {
                _collapsed.Remove(path.Text);
                _opened.Add(path.Text);
                _pendingTopRow = path.Element(count);
                Request(new ContentInspectorEdit($"Add to {ContentFieldLabels.LabelOf(field)}", record => record.InsertElement(objectPath, schema, field.Key, -1, element), null, ChangesShape: true) { FieldPath = path.Text });
            }
        };

        if (!isExpanded)
        {
            return;
        }

        if (field.ElementKind is null or ContentFieldKind.Object or ContentFieldKind.Polymorphic)
        {
            _listRows[path.Text] = new ListRows(objectPath, field, path, []);
        }

        var index = 0;
        foreach (var element in value is { } array ? array.EnumerateArray().ToArray() : [])
        {
            while (removedElements.TryPeek(out var removed) && removed.BaselinePath!.Last.Index <= index)
            {
                AddRemovedElementRow(removedElements.Dequeue(), field, depth + 1);
            }

            BuildElement(element, field, objectPath, path.Element(index), index, depth + 1);
            index++;
        }

        while (removedElements.TryDequeue(out var removed))
        {
            AddRemovedElementRow(removed, field, depth + 1);
        }
    }

    private void AddRemovedElementRow(ContentFieldDifference removed, ContentField field, int depth)
    {
        string? typeName = null;
        if (field.ElementKind == ContentFieldKind.Polymorphic && removed.BaselineJson is { } json)
        {
            using var document = JsonDocument.Parse(json);
            typeName = ContentSchemas.DiscriminatorOf(document.RootElement);
        }

        AddRemovedRow(removed, source.ElementTitle(field, removed.BaselinePath!.Last.Index, typeName), depth);
    }

    /// <param name="offersSelection">Whether it can be selected, moved and removed, as an element of a list shown whole (_listRows).</param>
    private void BuildElement(JsonElement element, ContentField field, ContentPath objectPath, ContentPath path, int index, int depth, string? title = null, bool offersSelection = true)
    {
        var elementKind = field.ElementKind ?? ContentFieldKind.Object;
        if (elementKind is not (ContentFieldKind.Object or ContentFieldKind.Polymorphic))
        {
            BuildScalarElement(element, field, elementKind, objectPath, path, index, depth);
            return;
        }

        var isExpanded = !_collapsed.Contains(path.Text);
        var name = elementKind == ContentFieldKind.Polymorphic ? ContentSchemas.DiscriminatorOf(element) : null;
        var heading = title ?? source.ElementTitle(field, index, name);
        if (offersSelection)
        {
            var list = _listRows[path.Parent.Text];
            var header = AddHeader(path, heading, depth, isCollapsible: true, isExpanded, [MoveUpLabel, MoveDownLabel, DeleteLabel], buttonsFollowTitle: true, hasSelectionHandle: true);
            list.Headers.Add(header);
            header.ButtonClicked += button =>
            {
                var indexes = ElementsActedOnFrom(list, index);
                switch (button)
                {
                    case 0:
                        RequestMove(list, indexes, -1);
                        break;
                    case 1:
                        RequestMove(list, indexes, 1);
                        break;
                    default:
                        RequestRemove(list, indexes);
                        break;
                }
            };
            var handle = header.SelectionHandle!;
            handle.Clicked += _ => ClickHandle(list, index, handle);
            handle.OnKeyPressed = key => OnHandleKeyPressed(handle, key);
        }
        else
        {
            AddHeader(path, heading, depth, isCollapsible: true, isExpanded, []);
        }

        if (!isExpanded)
        {
            return;
        }

        if (elementKind == ContentFieldKind.Polymorphic)
        {
            BuildElementTypePicker(element, field, objectPath, path, index, depth + 1);
        }

        if (ContentSchemas.OfValue(types, field, element) is { } elementSchema)
        {
            BuildObject(element, elementSchema, path, depth + 1, isRoot: false);
        }
    }

    private void BuildElementTypePicker(JsonElement element, ContentField field, ContentPath objectPath, ContentPath path, int index, int depth)
    {
        var choices = MemberChoices(field, objectPath, element).ToList();
        Narrows(path, choices, now => MemberChoices(field, objectPath, now));
        var oldSchema = ContentSchemas.MemberSchema(types, field.ValueType!, element);
        var name = ContentSchemas.DiscriminatorOf(element);
        var typePath = path.Key(ContentWriter.DiscriminatorKey);
        var row = AddFieldRow(typePath, new FieldEditorDescription("Type", FieldValueKind.Choice) { Depth = depth, Choices = [.. choices] }, FieldValue.OfChoice(name is null ? -1 : choices.IndexOf(name)));
        row.Committed += chosen =>
        {
            var chosenName = choices[chosen.ChoiceIndex];
            if (types.TryGetMember(field.ValueType!, chosenName, out var codec))
            {
                Request(new ContentInspectorEdit($"Make {ContentFieldLabels.LabelOf(field)}[{index}] {chosenName}", record => record.ChangeElementType(objectPath, field.Key, index, chosenName, oldSchema, codec.Schema), null, ChangesShape: true) { FieldPath = path.Text });
            }
        };
    }

    private void BuildScalarElement(JsonElement element, ContentField field, ContentFieldKind elementKind, ContentPath objectPath, ContentPath path, int index, int depth)
    {
        var values = ValuesFor(field, elementKind, null, objectPath, element);
        Narrows(field, elementKind, null, objectPath, path, values);
        if (!values.CanShow(element))
        {
            AddRawRow($"[{index}]", element, objectPath, field.Key, depth, index);
            return;
        }

        var row = AddFieldRow(path, WithTagTree(values.Describe($"[{index}]", depth, isSet: true, values.ChoicesFor(element)), elementKind, values), values.ValueOf(element));
        row.Committed += committed =>
        {
            if (values.JsonOf(committed) is { } node)
            {
                Request(new ContentInspectorEdit($"Change {ContentFieldLabels.LabelOf(field)}[{index}]", record => record.ReplaceElement(objectPath, field.Key, index, node.DeepClone()), MergeKeyOf(elementKind, path), ChangesShape: false) { FieldPath = path.Text });
            }
        };
    }

    /// <param name="isRead">Whether the object's other choices have it read (ContentSchema.IsRead): a value held where they don't gets a Remove button.</param>
    private void BuildScalarField(JsonElement? value, ContentField field, ContentFieldKind kind, ContentSchema schema, ContentPath objectPath, ContentPath path, int depth, bool isRead)
    {
        var values = ValuesFor(field, kind, schema, objectPath, value);
        Narrows(field, kind, schema, objectPath, path, values);
        if (value is { } present && !values.CanShow(present))
        {
            AddRawRow(ContentFieldLabels.LabelOf(field), present, objectPath, field.Key, depth);
            return;
        }

        var isSet = value is not null;
        var isIdentity = objectPath.IsRoot && field.Key == ContentTable.IdKey && field.Kind == ContentFieldKind.Guid;
        var description = WithTagTree(values.Describe(field.DisplayName, depth, isSet, values.ChoicesFor(value)), kind, values);
        if (source.HintFor(schema, field) is { } ownHint)
        {
            description = description with { Hint = ownHint };
        }

        if (isIdentity)
        {
            description = description with { Kind = FieldValueKind.ReadOnlyText, Hint = IdHint };
        }

        var newOffer = kind == ContentFieldKind.Reference && field.ReferencedTable is not null ? source.NewRecordOffer(schema, field) : null;
        var selectOffer = kind == ContentFieldKind.Reference && field.ReferencedTable is not null ? source.SelectRecordOffer(schema, field) : null;
        var actions = new List<FieldRowAction>(2);
        if (newOffer is not null)
        {
            actions.Add(new FieldRowAction(NewReferenceLabel, newOffer.Refusal ?? newOffer.Tooltip, newOffer.Refusal is null));
        }

        if (selectOffer is not null)
        {
            actions.Add(new FieldRowAction(SelectReferenceLabel, selectOffer));
        }

        var removeIndex = isRead || !isSet ? -1 : actions.Count;
        if (removeIndex >= 0)
        {
            actions.Add(new FieldRowAction(RemoveLabel, "Takes the value out: nothing reads it."));
        }

        if (actions.Count > 0)
        {
            description = description with { Actions = actions };
        }

        var row = AddFieldRow(path, description, values.ValueOf(value));
        if (newOffer is not null)
        {
            _newOffersVersion = source.NewRecordOffersVersion;
            _newOfferRows.Add((row, schema, field));
        }

        if (actions.Count > 0)
        {
            Guid? current = value is { ValueKind: JsonValueKind.String } text && ContentGuid.TryParse(text.GetString()!, out var currentId) ? currentId : null;
            Action<EditableContentRecord> PointAt(Guid id) => record => record.SetField(objectPath, schema, field.Key, JsonValue.Create(ContentGuid.Format(id)));
            row.ActionRequested += index =>
            {
                if (index == removeIndex)
                {
                    Request(new ContentInspectorEdit($"Remove {ContentFieldLabels.LabelOf(field)}", record => record.RemoveField(objectPath, field.Key), path.Text, ChangesShape: true));
                }
                else if (newOffer is not null && index == 0)
                {
                    NewReferenceRequested?.Invoke(new ContentInspectorNewReference(field.ReferencedTable!, PointAt, path.Text, newOffer.FieldsOf));
                }
                else
                {
                    SelectReferenceRequested?.Invoke(new ContentInspectorSelectReference(field.ReferencedTable!, current, PointAt, path.Text, ReferenceRefusals(field, objectPath)));
                }
            };
        }

        row.Committed += committed =>
        {
            if (values.ClearsOptionalText(committed))
            {
                if (_record?.Find(objectPath) is JsonObject holder && holder.ContainsKey(field.Key))
                {
                    Request(new ContentInspectorEdit($"Remove {ContentFieldLabels.LabelOf(field)}", record => record.RemoveField(objectPath, field.Key), path.Text, ChangesShape: false));
                }

                return;
            }

            if (values.JsonOf(committed) is not { } node)
            {
                return;
            }

            row.MarkSet();
            Request(new ContentInspectorEdit($"Change {ContentFieldLabels.LabelOf(field)}", record => record.SetField(objectPath, schema, field.Key, node.DeepClone()), MergeKeyOf(kind, path), ChangesShape: false) { FieldPath = path.Text });
        };
    }

    /// <summary>What merges a run of edits to a value of kind at path into one undo step; null for tags, where each tick is its own.</summary>
    private static string? MergeKeyOf(ContentFieldKind kind, ContentPath path) => IsTags(kind) ? null : path.Text;

    private static bool IsTags(ContentFieldKind kind) => kind is ContentFieldKind.Tag or ContentFieldKind.TagSet;

    /// <summary>description choosing in the tags' tree, where kind is one tag or several; unchanged for any other.</summary>
    private FieldEditorDescription WithTagTree(FieldEditorDescription description, ContentFieldKind kind, ContentFieldValues values) =>
        IsTags(kind) ? description with { ChoiceTree = TagChoiceTree.Build(values.ChoiceLabels, types.Tags) } : description;

    private void ForgetNarrowedRows()
    {
        _narrowedRows.Clear();
        _shownFields.Clear();
        _choicesAreStale = false;
    }

    private void Narrows(ContentPath valuePath, IReadOnlyList<string> shown, Func<JsonElement?, IReadOnlyList<string>> choicesNow) => _narrowedRows.Add((valuePath, shown, choicesNow));

    private void Narrows(ContentField field, ContentFieldKind kind, ContentSchema? schema, ContentPath objectPath, ContentPath valuePath, ContentFieldValues values)
    {
        if (kind is ContentFieldKind.Enum or ContentFieldKind.Tag or ContentFieldKind.TagSet)
        {
            Narrows(valuePath, values.ChoiceLabels, now => ValuesFor(field, kind, schema, objectPath, now).ChoiceLabels);
        }
        else if (kind == ContentFieldKind.Reference && field.ReferencedTable is { } table && NameableReferences(field, objectPath, table, null).Count < source.ReferenceChoices(table).Count)
        {
            Narrows(valuePath, values.ChoiceLabels, now => ValuesFor(field, kind, schema, objectPath, now).ChoiceLabels);
        }
    }

    private bool IsOffered(ContentField field, ContentPath objectPath, string choice) =>
        _record is not { } record
        || ContentSchemas.ObjectSchemaAt(types, record.ValueType, record.Root, objectPath) is not { } schema
        || source.Offers(new ContentInspectorPlace(record, objectPath, schema, field), choice);

    /// <summary>The records of table field can name, and heldId whatever it is.</summary>
    private IReadOnlyList<ContentReferenceChoice> NameableReferences(ContentField field, ContentPath objectPath, string table, Guid? heldId)
    {
        var refusalOf = ReferenceRefusals(field, objectPath);
        return [.. source.ReferenceChoices(table).Where(choice => choice.Id == heldId || refusalOf(choice.Id) is null)];
    }

    /// <summary>Why field of the object at objectPath can't name a record, given its id (IContentInspectorSource.ReferenceRefusal): the place is found once, for asking about many.</summary>
    private Func<Guid, string?> ReferenceRefusals(ContentField field, ContentPath objectPath)
    {
        if (_record is not { } record || ContentSchemas.ObjectSchemaAt(types, record.ValueType, record.Root, objectPath) is not { } schema)
        {
            return static _ => null;
        }

        var place = new ContentInspectorPlace(record, objectPath, schema, field);
        return id => source.ReferenceRefusal(place, id);
    }

    /// <summary>The members of field's family it can hold, and the one json is, alphabetically.</summary>
    private IReadOnlyList<string> MemberChoices(ContentField field, ContentPath objectPath, JsonElement? json)
    {
        var held = json is { } value ? ContentSchemas.DiscriminatorOf(value) : null;
        return ContentFieldValues.Alphabetical(types.MembersOf(field.ValueType!).Select(static member => member.Name).Where(name => name == held || IsOffered(field, objectPath, name)));
    }

    private ContentFieldValues ValuesFor(ContentField field, ContentFieldKind kind, ContentSchema? schema, ContentPath objectPath, JsonElement? value)
    {
        var textChoices = kind == ContentFieldKind.Text && schema is not null ? source.TextChoices(schema, field) : null;
        var heldId = kind == ContentFieldKind.Reference && value is { ValueKind: JsonValueKind.String } text && ContentGuid.TryParse(text.GetString()!, out var parsedId) ? parsedId : (Guid?)null;
        IReadOnlyList<ContentReferenceChoice> references = kind == ContentFieldKind.Reference && field.ReferencedTable is { } table
            ? NameableReferences(field, objectPath, table, heldId)
            : [];
        var held = ContentFieldValues.NamesHeld(field, value);
        IReadOnlyList<string> tagNames = IsTags(kind) ? [.. ContentSchemas.TagNames(types, field.TagDomain).Union(held)] : [];
        return ContentFieldValues.For(field, kind, textChoices, references, tagNames, choice => held.Contains(choice) || IsOffered(field, objectPath, choice));
    }

    /// <summary>A new element for the list of field in the object at objectPath: an empty object, the first member of the family it can hold, or an empty scalar; null when the list's kind can't hold one.</summary>
    private JsonNode? NewElement(ContentField field, ContentPath objectPath) => field.ElementKind switch
    {
        ContentFieldKind.Object => new JsonObject(),
        ContentFieldKind.Polymorphic when types.MembersOf(field.ValueType!).Select(static member => member.Name).FirstOrDefault(name => IsOffered(field, objectPath, name)) is { } memberName => new JsonObject { [ContentWriter.DiscriminatorKey] = memberName },
        ContentFieldKind.Text => JsonValue.Create(string.Empty),
        ContentFieldKind.Reference when field.ReferencedTable is { } table && NameableReferences(field, objectPath, table, null) is [var first, ..] => JsonValue.Create(ContentGuid.Format(first.Id)),
        ContentFieldKind.Guid => JsonValue.Create(ContentGuid.Format(Guid.Empty)),
        _ => null,
    };

    /// <summary>A value shown as written -- the wrong kind for its field, or under a key no schema declares -- read-only.</summary>
    private void AddRawRow(string label, JsonElement value, ContentPath objectPath, string key, int depth, int elementIndex = -1)
    {
        var path = elementIndex >= 0 ? objectPath.Key(key).Element(elementIndex) : objectPath.Key(key);
        AddFieldRow(path, new FieldEditorDescription(label, FieldValueKind.ReadOnlyText) { Depth = depth }, FieldValue.OfText(value.GetRawText()));
    }

    private void AddChoice(ContentInspectorChoice choice, JsonElement json, ContentPath objectPath, int depth)
    {
        var current = choice.Current(json);
        var row = AddFieldRow(objectPath.Key("#" + choice.Label), new FieldEditorDescription(choice.Label, FieldValueKind.Choice) { Depth = depth, Choices = [.. choice.Choices.Select(static text => (FormattedText)text)], Hint = choice.Hint }, FieldValue.OfChoice(current));
        row.Committed += chosen =>
        {
            if (chosen.ChoiceIndex >= 0 && chosen.ChoiceIndex != current)
            {
                choice.Chosen(chosen.ChoiceIndex);
            }
        };
    }

    private FieldRow AddFieldRow(ContentPath path, FieldEditorDescription description, FieldValue value)
    {
        var host = _host!;
        var row = elementPool.CreateElement<FieldRow>(host, RowOptions(FieldRow.HeightOf(description), WindowPalette.PanelBackgroundColor));
        row.Configure(description, value);
        host.AddChild(row);
        LeaveUndoToTheEditing(row);
        _rowsByPath[path.Text] = row;
        row.RevertRequested += () => RequestRevertOf(row);
        return row;
    }

    private FieldSectionHeader AddHeader(ContentPath path, FormattedText title, int depth, bool isCollapsible, bool isExpanded, IReadOnlyList<FormattedText> buttons, FormattedText? hint = null, bool buttonsFollowTitle = false, bool hasSelectionHandle = false)
    {
        var host = _host!;
        var header = elementPool.CreateElement<FieldSectionHeader>(host, RowOptions(FieldRow.RowHeight, WindowPalette.HeaderBackground));
        header.Configure(title, depth, isCollapsible, isExpanded, buttons, hint: hint, buttonsFollowTitle: buttonsFollowTitle, hasSelectionHandle: hasSelectionHandle);
        header.ExpandToggled += expanded =>
        {
            if (expanded)
            {
                _collapsed.Remove(path.Text);
                _opened.Add(path.Text);
            }
            else
            {
                _collapsed.Add(path.Text);
                _opened.Remove(path.Text);
            }

            _rebuildRequested = true;
        };
        host.AddChild(header);
        _rowsByPath[path.Text] = header;
        header.RevertRequested += () => RequestRevertOf(header);
        return header;
    }

    private void AddNote(string note, int depth)
    {
        var host = _host!;
        var line = elementPool.CreateElement<TextWindow>(host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(RowWidth, NoteHeight), MinimumSize = new Vector2(RowWidth, NoteHeight), MaximumSize = new Vector2(RowWidth, NoteHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Text = new TextOptions { Text = new string(' ', depth * 3) + note, TextColor = WindowPalette.GhostText },
        });
        host.AddChild(line);
    }

    private void AddDecoration(ContentInspectorDecoration decoration, ContentPath objectPath, int depth)
    {
        var host = _host!;
        AddHeader(objectPath.Key("#" + decoration.Title), decoration.Title, depth, isCollapsible: false, isExpanded: true, []);
        var size = new Vector2(RowWidth, decoration.Height + DecorationGap);
        var decorationHost = elementPool.CreateElement<Window>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        decorationHost.ContentPadding = new Vector2(FieldSectionHeader.TextInset + (depth + 1) * FieldSectionHeader.IndentWidth, 0);
        host.AddChild(decorationHost);
        _decorations.Add((decorationHost, decoration, objectPath));
    }

    /// <summary>A picker's heading and host, filled with every preview (RefillDecorations), then the rows of the element it has picked.</summary>
    private void AddPicker(ContentInspectorPicker picker, JsonElement json, ContentPath objectPath, int depth)
    {
        var inset = FieldSectionHeader.TextInset + (depth + 1) * FieldSectionHeader.IndentWidth;
        var height = picker.HeightOf(json, RowWidth - inset);
        var decoration = new ContentInspectorDecoration(picker.Title, picker.BeforeKey, height, (host, objectJson, width) =>
        {
            if (_record is { } shown && ContentSchemas.ObjectSchemaAt(types, shown.ValueType, shown.Root, objectPath) is { } schema)
            {
                picker.Fill(new ContentInspectorPickerFill(host, objectJson.Clone(), objectPath, schema, width, _problems, AddElementTo, (description, change) => Request(new ContentInspectorEdit(description, change, null, ChangesShape: true))));
            }
        });
        AddDecoration(decoration, objectPath, depth);
        if (picker.PickedElement(json, objectPath) is { Segments.Count: >= 2 } picked && picked.Last.IsIndex)
        {
            BuildPickedElement(picked, picker.ElementTitle(picked), depth);
        }
    }

    /// <summary>The rows of the list element at elementPath, under title, as its list would build them -- wherever that list sits in the record, with no Move or Delete: the picker removes it.</summary>
    private void BuildPickedElement(ContentPath elementPath, string title, int depth)
    {
        var record = _record!;
        var listPath = elementPath.Parent;
        var objectPath = listPath.Parent;
        if (listPath.Last.Key is not { } key || ContentSchemas.ObjectSchemaAt(types, record.ValueType, record.Root, objectPath) is not { } schema || schema.FieldOf(key) is not { Kind: ContentFieldKind.List } field)
        {
            return;
        }

        using var document = JsonDocument.Parse(record.Json);
        if (ElementAt(document.RootElement, listPath) is not { ValueKind: JsonValueKind.Array } list || elementPath.Last.Index >= list.GetArrayLength())
        {
            return;
        }

        if (list[elementPath.Last.Index].ValueKind == JsonValueKind.Null)
        {
            AddHeader(elementPath, title, depth, isCollapsible: false, isExpanded: true, []);
            AddNote(EmptyPickedElementNote, depth + 1);
            return;
        }

        BuildElement(list[elementPath.Last.Index], field, objectPath, elementPath, elementPath.Last.Index, depth, title, offersSelection: false);
    }

    /// <summary>Asks for element at the end of the list at listPath -- or, when null, what the list's own Add makes.</summary>
    private void AddElementTo(ContentPath listPath, JsonNode? given)
    {
        if (_record is not { } record || listPath.IsRoot || listPath.Last.Key is not { } key)
        {
            return;
        }

        var objectPath = listPath.Parent;
        if (ContentSchemas.ObjectSchemaAt(types, record.ValueType, record.Root, objectPath) is not { } schema || schema.FieldOf(key) is not { Kind: ContentFieldKind.List } field || (given ?? NewElement(field, objectPath)) is not { } element)
        {
            return;
        }

        Request(new ContentInspectorEdit($"Add to {ContentFieldLabels.LabelOf(field)}", target => target.InsertElement(objectPath, schema, key, -1, element), null, ChangesShape: true) { FieldPath = listPath.Text });
    }

    private ElementOptions RowOptions(float height, Color background)
    {
        var size = new Vector2(RowWidth, height);
        return new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = background },
        };
    }

    /// <summary>Asks for edit, committing text typed elsewhere first when it changes the rows: the path of what was typed may mean another element after it.</summary>
    private void Request(ContentInspectorEdit edit)
    {
        if (edit.ChangesShape)
        {
            CommitUncommitted();
        }

        EditRequested?.Invoke(edit);
        if (!edit.ChangesShape && _selectedList is { } path)
        {
            _selectedListJson = JsonOf(path);
        }
    }

    private void ApplyProblems()
    {
        var problemsByRow = new Dictionary<Element, List<ContentFieldProblem>>();
        foreach (var problem in _problems)
        {
            if (RowAtOrAbove(problem.Path) is { } row)
            {
                if (!problemsByRow.TryGetValue(row, out var list))
                {
                    list = [];
                    problemsByRow[row] = list;
                }

                list.Add(problem);
            }
        }

        foreach (var row in _rowsByPath.Values.Distinct())
        {
            var problems = problemsByRow.GetValueOrDefault(row);
            var message = problems is null ? null : string.Join("\n", problems.Select(problem => problem.Message));
            var isWarning = problems is not null && problems.All(problem => problem.IsWarning);
            switch (row)
            {
                case FieldRow fieldRow:
                    fieldRow.SetProblem(message, isWarning);
                    break;
                case FieldSectionHeader header:
                    header.SetProblem(message, isWarning);
                    break;
            }
        }
    }

    /// <summary>
    /// Marks each row whose value differs from the comparison's baseline, with the baseline's value in its tooltip and a
    /// revert button, and every heading above one, counting while closed what it hides; clears every other row's mark.
    /// </summary>
    private void ApplyDifferences()
    {
        _ownDifferences.Clear();
        var changesInside = new Dictionary<Element, int>();
        foreach (var difference in _comparison?.Differences ?? [])
        {
            var place = difference.CurrentPlace;
            var above = place ?? difference.RemovedFrom;
            if (place is not null && _rowsByPath.TryGetValue(place.Text, out var row))
            {
                _ownDifferences.TryAdd(row, difference);
                above = place.IsRoot ? null : place.Parent;
            }

            for (var ancestor = above; ancestor is not null; ancestor = ancestor.IsRoot ? null : ancestor.Parent)
            {
                if (_rowsByPath.TryGetValue(ancestor.Text, out var holder))
                {
                    changesInside[holder] = changesInside.GetValueOrDefault(holder) + 1;
                }
            }
        }

        var revertTooltip = _comparison is { } comparison ? $"Revert to {comparison.BaselineName}" : null;
        foreach (var row in _rowsByPath.Values.Distinct())
        {
            var hasOwn = _ownDifferences.TryGetValue(row, out var own);
            var inside = changesInside.GetValueOrDefault(row);
            var isMarked = hasOwn || inside > 0;
            var note = hasOwn ? NoteFor(own!) : inside > 0 ? $"{inside} changed inside" : null;
            switch (row)
            {
                case FieldRow fieldRow:
                    fieldRow.SetChangeMarker(isMarked, note, hasOwn ? revertTooltip : null);
                    break;
                case FieldSectionHeader header:
                    header.SetChangeMarker(isMarked, note, inside, hasOwn ? revertTooltip : null);
                    break;
            }
        }
    }

    /// <summary>
    /// Hides every row but the changed ones: a row stays when a difference is at it, inside it (a heading above a change)
    /// or above it (a changed value's own rows), and a removed row always does; notes and previews go. With nothing
    /// changed, a line says so.
    /// </summary>
    private void HideUnchangedRows(Window host)
    {
        var differences = _comparison?.Differences ?? [];
        var changedPlaces = differences.Select(difference => difference.CurrentPlace).OfType<ContentPath>().Where(place => !place.IsRoot).ToList();
        var removedFrom = differences.Where(difference => difference.CurrentPlace is null).Select(difference => difference.RemovedFrom).OfType<ContentPath>().ToList();
        var pathsByRow = _rowsByPath.ToDictionary(entry => entry.Value, entry => entry.Key);
        foreach (var child in host.ChildElements.ToList())
        {
            var keeps = _removedRows.Contains(child)
                || pathsByRow.TryGetValue(child, out var pathText) && ContentPath.TryParse(pathText, out var path)
                    && (changedPlaces.Any(place => place.IsWithin(path) || path.IsWithin(place)) || removedFrom.Any(container => container.IsWithin(path)));
            if (!keeps)
            {
                child.IsVisible = false;
            }
        }

        if (differences.Count == 0)
        {
            AddNote(_comparison is { } comparison ? $"Nothing differs from {comparison.BaselineName}." : "Nothing to compare with.", depth: 0);
        }
    }

    /// <summary>What a row's tooltip says of its difference: what the baseline holds there, or that it was added or moved.</summary>
    private string NoteFor(ContentFieldDifference difference)
    {
        var baselineName = _comparison!.BaselineName;
        return difference.Kind switch
        {
            ContentDifferenceKind.Added => $"Added: {baselineName} doesn't have it",
            ContentDifferenceKind.Moved => $"Moved: {baselineName} has it at [{difference.BaselinePath!.Last.Index}]",
            _ => $"{baselineName}: {DescribeBaseline(difference)}",
        };
    }

    /// <summary>The baseline's value as a reader reads it (ContentDifferenceText).</summary>
    private string DescribeBaseline(ContentFieldDifference difference)
    {
        var field = difference.CurrentPlace is { } place && _record is { } record ? ContentSchemas.FieldAt(types, record.ValueType, record.Root, place) : null;
        return ContentDifferenceText.Value(difference.BaselineJson, field, RecordName);
    }

    /// <summary>The name a reference picker shows for id of tableName; null when it lists none.</summary>
    public string? RecordName(string tableName, Guid id)
    {
        foreach (var choice in source.ReferenceChoices(tableName))
        {
            if (choice.Id == id)
            {
                return choice.Label;
            }
        }

        return null;
    }

    /// <summary>Asks for row's own difference to be put back as the baseline has it, as one edit.</summary>
    private void RequestRevertOf(Element row)
    {
        if (_ownDifferences.TryGetValue(row, out var difference))
        {
            RequestRevert(difference);
        }
    }

    /// <summary>Asks for difference to be put back as the baseline has it, as one edit -- what a row's revert button does, for anything else that offers it (the Changes list).</summary>
    public void RequestRevert(ContentFieldDifference difference)
    {
        var baselineName = _comparison?.BaselineName ?? "the baseline";
        var fieldPath = (difference.CurrentPlace ?? difference.RemovedFrom)?.Text;
        Request(new ContentInspectorEdit($"Revert {difference.DisplayPath} to {baselineName}", record => ContentRecordRevert.Revert(record, types, difference), null, ChangesShape: true) { FieldPath = fieldPath });
    }

    private void RefillDecorations()
    {
        if (_decorations.Count == 0 || _record is not { } record)
        {
            return;
        }

        using var document = JsonDocument.Parse(record.Json);
        foreach (var (host, decoration, objectPath) in _decorations)
        {
            elementPool.CloseAllChildren(host);
            if (ElementAt(document.RootElement, objectPath) is { ValueKind: JsonValueKind.Object } objectJson)
            {
                decoration.Fill(host, objectJson, host.ContentSize.X);
                LeaveUndoToTheEditing(host);
            }
        }
    }

    /// <summary>Undo in the text boxes under element is the record's: it puts back what is typed (RevertUncommitted), else takes back the last edit.</summary>
    private static void LeaveUndoToTheEditing(Element element)
    {
        foreach (var textBox in DescendantsOf(element).OfType<TextBox>())
        {
            textBox.LeavesUndoToOwner = true;
        }
    }

    private static JsonElement? ElementAt(JsonElement root, ContentPath path)
    {
        var current = root;
        foreach (var segment in path.Segments)
        {
            if (segment.IsIndex)
            {
                if (current.ValueKind != JsonValueKind.Array || segment.Index >= current.GetArrayLength())
                {
                    return null;
                }

                current = current[segment.Index];
                continue;
            }

            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment.Key!, out current))
            {
                return null;
            }
        }

        return current;
    }
}
