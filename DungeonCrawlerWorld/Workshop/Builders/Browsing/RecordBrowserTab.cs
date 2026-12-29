using Engine.Text;
using Builders.Palettes;
using Engine.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Fields;
using UIEngine.Input;
using UIEngine.UI.Filtering;
using UIEngine.UI.Folders;
using UIEngine.UI.Selection;
using Workshop;

namespace Builders.Browsing;

/// <summary>How a record's row reads in the browser: its icon, its name and the marker symbols after it, greyed when the record is out of play (disabled).</summary>
public readonly record struct RecordRowAppearance(string Name, Guid? SpriteId, string Glyph, Color GlyphColor)
{
    public bool IsDimmed { get; init; }

    /// <summary>A few dimmed words after the name, before the symbols ("5 sizes"); null for none.</summary>
    public string? Detail { get; init; }

    /// <summary>The symbols after the name, in reading order, each with its own tooltip; none by default.</summary>
    public IReadOnlyList<RecordRowMarker> Markers { get; init; } = [];
}

/// <summary>Something a tab does to one record (Publish, Delete): a button over the inspector and an option on the record's right-click menu, both running Run; Tooltip says what it does, or why it can't.</summary>
public sealed record RecordCommand(string Label, FormattedText Tooltip, bool IsEnabled, Action Run)
{
    /// <summary>The key that runs it while the browser has focus, shown beside its menu option; null for none. Pressed while it is disabled, the status line says why (Tooltip).</summary>
    public Keys? Key { get; init; }

    /// <summary>The modifiers held with Key (Ctrl for Ctrl+C); none by default.</summary>
    public KeyModifiers KeyModifiers { get; init; }

    /// <summary>Whether the command bar starts a new row after it, whatever the width (Select and Cancel, a row of their own while a pick waits); false by default.</summary>
    public bool EndsRow { get; init; }

    /// <summary>Text shown right after its button, on its row (what a pick is for); null for none.</summary>
    public string? NoteAfter { get; init; }
}

/// <summary>A switch in how a tab shows its records ("Changes only"): a checkbox at the right end of the command bar, never a command on a record; IsOn reads its state, Changed sets it.</summary>
public sealed record RecordViewOption(string Label, string Tooltip, Func<bool> IsOn, Action<bool> Changed);

/// <summary>A read-only tab over one table: every record in a searchable browser, the selected one shown in a details window, and what it is linked to.</summary>
/// <remarks>
/// Top-level windows in the Base layer, laid out in the area under the tab strip: the browser (a search box over a
/// scrolling list of headed rows) on the left, the preview (TPreview, WrapContent) beside it, an optional details pane
/// (CreateDetailsWindow) beside that. What the selected record uses and what uses it go to the bottom panel's Uses and
/// Used By (UsesOf, UsedByOf). Selection is by reference, never record equality. The first record is selected the
/// first time the tab opens; reopening keeps the selection, the search and the selected row in view; TrySelectRecord
/// selects one by id, even one the search hides. A tab that makes records (NewRecordLabel) has a button for it right of
/// the search box, which selects what it made.
/// <para>
/// A tab offering filters (FilterGroups) has a filter button at the search box's right end. The list is what the search
/// left (BuildSections) less what the filters remove, a heading left empty dropped; while either narrows it the title
/// reads "Items (4 of 13)", and a list narrowed to nothing says why, with Clear filters. The checked choices outlive the
/// tab's windows: reopened (a session swapped) it keeps every one its groups still offer, and they are kept for the user
/// between runs under the tab's title (WorkshopTabContext.BrowserFilters), a choice no longer offered (a mod removed)
/// dropped as the tab first opens. They show as chips between the
/// search box and the list, which takes whatever height the chips leave.
/// </para>
/// <para>
/// A selected record the list doesn't hold -- a filter checked or the search typed while it is selected, an edit that
/// stopped it matching, New or navigation to one the list hides -- stays selected and is pinned above the list, its last
/// symbol a pin; once the list holds it again, or another record is selected, the pinned row goes.
/// </para>
/// <para>
/// Several records are selected by the list gestures (ListSelection: Ctrl and Shift with a click or a key, Ctrl+A,
/// Ctrl+Space, Escape back to one), unless the tab selects one at a time (SelectsOneRecord). The focused record -- the
/// bar at its row's left -- is the one shown in the preview, details and inspector; only it is pinned when the list hides
/// it, and the title counts the selection and how much of it the list hides ("4 selected, 1 hidden"). While several are
/// selected the command bar and a row's menu offer what the tab does to them all (CommandsFor a list), or, for a tab that
/// does nothing to several, the focused record's commands.
/// </para>
/// <para>
/// A tab with folders (Folders) lists its records under them, by FolderedList, in place of the sections' headings. The
/// records of a closed folder match but aren't shown: the title and filters count them, while the keys, ranges, Ctrl+A,
/// the hidden count and pinning go by what is shown. Going to a record (TrySelectRecord, SelectRecords) opens its folder.
/// Which folders are open is kept while the Workshop runs.
/// </para>
/// </remarks>
public abstract class RecordBrowserTab<TRecord, TPreview> : IIdeTab
    where TRecord : class
    where TPreview : Window
{
    private const float Margin = 8f;
    private const float BrowserWidth = 340f;
    private const float SearchBoxHeight = 26f;
    private const float SearchGap = 4f;
    private const float RowHeight = RecordRow.Height;

    /// <summary>The width every preview row is built to by default -- Item Details' own width beside the player's Inventory window.</summary>
    protected const float DefaultPreviewWidth = 460f;

    /// <summary>The width the preview is built to; a tab whose preview needs more room (a map) widens it.</summary>
    protected virtual float PreviewWidth => DefaultPreviewWidth;

    private const float DefaultDetailsWidth = 360f;

    private static readonly int SearchDebounceFrames = GameTiming.FramesForSeconds(0.3f);
    private static Color HeadingColor => WindowPalette.ControlBackground;

    private readonly DebouncedTextFilter _searchFilter = new(SearchDebounceFrames);
    private readonly List<(TRecord Record, Window Row)> _rows = [];

    private const float MinimumInspectorWidth = 300f;
    private const float RecordProblemsHeight = 52f;
    private const string InspectorTitle = "Inspector";

    private const float NewRecordButtonWidth = 56f;

    private const string FilterButtonTooltip = "Show only the records that match: checked choices under one heading combine as the heading says, and every heading must hold";
    private const float EmptyListMessageHeight = 44f;
    private const float ClearFiltersButtonWidth = 96f;

    private readonly List<TRecord> _searchedRecords = [];
    private ListFilter<TRecord>? _filter;
    private ListFilterButton? _filterButton;
    private ListFilterChips? _filterChips;
    private float _filterButtonWidth;

    /// <summary>The records the list shows now, those of closed folders and the pinned one not counted.</summary>
    private readonly HashSet<TRecord> _listedRecords = new(ReferenceEqualityComparer.Instance);

    /// <summary>The selected record shown above the list because the list doesn't hold it; null while it does.</summary>
    private TRecord? _pinnedRecord;

    /// <summary>The rows to be built again on the next Update -- a selection that pins or unpins a row, asked from inside a row's own click.</summary>
    private bool _rowsRebuildRequested;

    /// <summary>The last symbol on a pinned row: the selected record, which the list doesn't hold.</summary>
    private static readonly RecordRowMarker PinnedMarker = new("📌", null, BuildersPalette.PinnedMarker, "Selected; not in the filtered list");

    /// <summary>The last symbol on a pinned row whose record matches, in a closed folder.</summary>
    private static readonly RecordRowMarker PinnedFromClosedFolderMarker = PinnedMarker with { Tooltip = "Selected; its folder is closed" };

    /// <summary>The list in a tab with folders; null in any other, and while the tab is closed.</summary>
    private FolderedList<TRecord, Guid>? _folderedList;

    private FolderedListDragging<TRecord, Guid>? _folderDragging;

    /// <summary>The folders left open when the tab last closed; null before its first open in this run.</summary>
    private IReadOnlyCollection<Guid>? _openFolderIds;

    /// <summary>Whether the search or a filter narrowed the rows as last made.</summary>
    private bool _wasListNarrowed;

    /// <summary>The tallest the chips may grow, wrapped, before the list under them.</summary>
    private const float MaximumChipsHeight = 400f;
    private bool _clearFiltersRequested;
    private const float CommandBarHeight = 26f;
    private const float CommandButtonPadding = 16f;
    private const float CommandButtonGap = 4f;

    /// <summary>Room between a view switch's checkbox and its label, and after the label.</summary>
    private const float ToggleLabelGap = 10f;

    private readonly List<(Element Control, Vector2 Size, bool EndsRow)> _commandButtons = [];

    private readonly List<(Element Control, Vector2 Size)> _viewOptionToggles = [];

    private WorkshopTabContext _context = null!;
    private Window _browserWindow = null!;
    private TextBox _searchBox = null!;
    private Button? _newRecordButton;
    private bool _newRecordRequested;
    private Window _listWindow = null!;
    private TPreview? _previewWindow;
    private Window? _detailsWindow;
    private Window? _inspectorWindow;
    private TextWindow? _recordProblemsWindow;
    private Window? _commandBarWindow;
    private Action? _pendingCommand;

    private readonly ListSelection<TRecord> _selection = new(ReferenceEqualityComparer.Instance) { Mode = SelectionMode.Multiple };

    /// <summary>The records the list shows now, the pinned one not counted, in the order shown -- what the selection's gestures read.</summary>
    private readonly List<TRecord> _listedOrder = [];

    /// <summary>The record the preview, details and inspector show now: the focus, once Show has run for it.</summary>
    private TRecord? _shownRecord;

    /// <summary>Set while Select shows its record itself, so the selection's change doesn't show it again.</summary>
    private bool _isSelecting;

    /// <summary>The focused record: the one shown, keys moving from it.</summary>
    private TRecord? FocusedRecord => _selection.Focused;

    private Rectangle _area;
    private bool _isOpen;

    public abstract string Title { get; }

    /// <summary>The browser window's title, e.g. "Items (13)".</summary>
    protected abstract string BrowserTitle { get; }

    protected abstract string SearchGhostText { get; }

    protected abstract string PreviewTitle { get; }

    protected abstract IReadOnlyList<RecordBrowserSection<TRecord>> BuildSections(string search);

    protected abstract RecordRowAppearance AppearanceOf(TRecord record);

    /// <summary>Shows record in the preview, every row built to contentWidth.</summary>
    protected abstract void ShowInPreview(TPreview preview, TRecord record, float contentWidth);

    /// <summary>Every record the tab shows, whatever the search -- what TrySelectRecord looks an id up in.</summary>
    protected abstract IEnumerable<TRecord> AllRecords { get; }

    protected abstract Guid IdOf(TRecord record);

    /// <summary>What names record, for the bottom panel's Used By -- nothing by default.</summary>
    protected virtual IReadOnlyList<WorkshopRelatedRecord> UsedByOf(TRecord record) => [];

    /// <summary>What record names, for the bottom panel's Uses -- nothing by default.</summary>
    protected virtual IReadOnlyList<WorkshopRelatedRecord> UsesOf(TRecord record) => [];

    /// <summary>The open tab's preview window.</summary>
    protected TPreview PreviewWindow => _previewWindow!;

    /// <summary>Whether the tab has a preview column right of the inspector; without one the inspector takes its room (a sheet is shown in its inspector).</summary>
    protected virtual bool HasPreview => true;

    /// <summary>The open tab's details pane, if CreateDetailsWindow made one.</summary>
    protected Window? DetailsWindow => _detailsWindow;

    /// <summary>The preview's title while record is selected -- PreviewTitle by default.</summary>
    protected virtual string PreviewTitleFor(TRecord record) => PreviewTitle;

    /// <summary>The details pane's title while record is selected -- DetailsTitle by default.</summary>
    protected virtual string DetailsTitleFor(TRecord record) => DetailsTitle;

    /// <summary>Called when record is selected, once every window shows it.</summary>
    protected virtual void OnSelected(TRecord record)
    {
    }

    /// <summary>Called just before a record's command, or New, runs.</summary>
    protected virtual void OnBeforeCommand()
    {
    }

    /// <summary>Called as the tab closes, before its own windows are removed -- where a tab removes windows of its own.</summary>
    protected virtual void OnClosing()
    {
    }

    /// <summary>The width of the details pane, for a tab that has one (CreateDetailsWindow).</summary>
    protected virtual float DetailsWidth => DefaultDetailsWidth;

    /// <summary>Whether CreateDetailsWindow makes a pane: the inspector leaves room for it before the pane is made.</summary>
    protected virtual bool HasDetails => false;

    protected virtual string DetailsTitle => "Details";

    /// <summary>A details pane beside the preview, made from options with the pool -- or null, the default, for none.</summary>
    protected virtual Window? CreateDetailsWindow(ElementPoolService elementPool, ElementOptions options) => null;

    /// <summary>Shows record in the details pane CreateDetailsWindow made, every row built to contentWidth.</summary>
    protected virtual void ShowInDetails(Window details, TRecord record, float contentWidth)
    {
    }

    /// <summary>Called once the tab's windows are built, before the first record is shown -- where a tab registers its own input handlers through context.</summary>
    protected virtual void OnOpened(WorkshopTabContext context)
    {
    }

    /// <summary>Called when the tab's area changes, after every window has its new position and maximum size.</summary>
    protected virtual void OnResized(Rectangle area)
    {
    }

    /// <summary>Per-frame work of the tab's own, after the search.</summary>
    protected virtual void OnUpdate(GameTime gameTime)
    {
    }

    /// <summary>Whether the tab edits its records: an inspector column between the browser and the preview.</summary>
    protected virtual bool HasInspector => false;

    /// <summary>The label of the button right of the search box that makes a new record; null, the default, for no button.</summary>
    protected virtual string? NewRecordLabel => null;

    protected virtual string? NewRecordTooltip => null;

    /// <summary>Why New can't make a record now -- the New button disabled with it as its tooltip, Insert putting it on the status line -- or null, the default, when it can.</summary>
    protected virtual string? NewRecordRefusal => null;

    /// <summary>What follows the browser's title whether or not the list is narrowed (" 12/256"); null, the default, for nothing.</summary>
    protected virtual string? BrowserTitleSuffix => null;

    /// <summary>Makes a new record for the New button, returning it to be selected; null when none was made.</summary>
    protected virtual TRecord? CreateNewRecord() => null;

    /// <summary>The filters the browser offers beside its search box, in menu order; none, the default, for no filter button.</summary>
    protected virtual IReadOnlyList<ListFilterGroup<TRecord>> FilterGroups => [];

    /// <summary>The folders the records are listed under in place of the sections' headings, by IdOf, and what the user may do to them; null, the default, for headings.</summary>
    protected virtual RecordBrowserFolders? Folders => null;

    /// <summary>The tab's records in the plural, lower case, as a list narrowed to nothing names them ("No items match ...").</summary>
    protected virtual string RecordsNoun => Title.ToLowerInvariant();

    /// <summary>What can be done to record: buttons over the inspector (a tab with HasInspector) and its row's right-click menu -- none by default.</summary>
    protected virtual IReadOnlyList<RecordCommand> CommandsFor(TRecord record) => [];

    /// <summary>The clipboard Copy and Paste read and write: the system's, or a test's.</summary>
    public IClipboard Clipboard { get; set; } = SystemClipboard.Instance;

    /// <summary>Commands for record offered only in its context menu, after the ones its buttons run: what is about the record's file rather than the record (Copy Location).</summary>
    protected virtual IReadOnlyList<RecordCommand> MenuOnlyCommandsFor(TRecord record) => [];

    /// <summary>The commands only the row's menu offers for records, several selected, after CommandsFor(records); none by default.</summary>
    protected virtual IReadOnlyList<RecordCommand> MenuOnlyCommandsFor(IReadOnlyList<TRecord> records) => [];

    /// <summary>What can be done to every one of records (more than one, in the order shown, hidden ones last) at once: the command bar and a row's menu while they are selected; any of the focused record's commands with no command here of the same label is shown disabled -- none by default.</summary>
    protected virtual IReadOnlyList<RecordCommand> CommandsFor(IReadOnlyList<TRecord> records) => [];

    /// <summary>Whether the browser selects one record at a time, whatever is held -- false by default; a tab answers it each update (a pick waiting on one record).</summary>
    protected virtual bool SelectsOneRecord => false;

    /// <summary>The tab's view switches, as checkboxes at the right end of the command bar -- none by default.</summary>
    protected virtual IReadOnlyList<RecordViewOption> ViewOptions => [];

    /// <summary>Called when record is selected or shown again, with the inspector column's window to fill -- for a tab with HasInspector.</summary>
    protected virtual void ShowInInspector(Window inspector, TRecord record)
    {
    }

    /// <summary>The open tab's context, for a tab that focuses or navigates on its own.</summary>
    protected WorkshopTabContext Context => _context;

    protected bool IsOpen => _isOpen;

    /// <summary>The focused record -- the one shown -- or null before the first.</summary>
    protected TRecord? SelectedRecord => FocusedRecord;

    /// <summary>Every selected record: those the list holds in the order shown, then those it hides.</summary>
    protected IReadOnlyList<TRecord> SelectedRecords
    {
        get
        {
            var listed = _selection.SelectedInOrder(_listedOrder).ToList();
            if (listed.Count < _selection.Count)
            {
                var listedSet = new HashSet<TRecord>(listed, ReferenceEqualityComparer.Instance);
                listed.AddRange(_selection.Selected.Where(record => !listedSet.Contains(record)));
            }

            return listed;
        }
    }

    /// <summary>How many selected records the list doesn't show.</summary>
    protected int HiddenSelectedCount => _selection.HiddenCount(_listedOrder);

    /// <summary>Selects exactly records, focusing focused -- after a step that changed several (undo, paste); records not shown stay selected and counted hidden.</summary>
    protected void SelectRecords(IReadOnlyList<TRecord> records, TRecord focused)
    {
        GoToFolderOf(focused);
        _isSelecting = true;
        _selection.Replace(records, focused);
        _isSelecting = false;
        Show(focused);
        BringSelectedRowIntoView();
    }

    /// <summary>The record shown after record -- before it when it is the last, the first when record isn't shown --; null when nothing else is.</summary>
    protected TRecord? ShownBeside(TRecord record)
    {
        var index = _listedOrder.FindIndex(listed => ReferenceEquals(listed, record));
        return index < 0 ? _listedOrder.FirstOrDefault()
            : index + 1 < _listedOrder.Count ? _listedOrder[index + 1]
            : index > 0 ? _listedOrder[index - 1]
            : null;
    }

    /// <summary>OpenFolderOf, the next Update also scrolling to the selected record's row when it makes the rows again.</summary>
    private void GoToFolderOf(TRecord record)
    {
        OpenFolderOf(record);
        if (_folderedList is { IsOutOfDate: true })
        {
            _rowsRebuildRequested = true;
        }
    }

    /// <summary>Opens the folder record is in, so its row shows from the next Update.</summary>
    private void OpenFolderOf(TRecord record)
    {
        if (Folders is { } folders && folders.Folders.FolderOf(IdOf(record)) is { } folder)
        {
            _folderedList?.SetOpen(folder.Id, isOpen: true);
        }
    }

    /// <summary>
    /// The commands the bar and a row's menu offer now, for what is selected, never for a focus that isn't: while several
    /// are selected, the set's (ForSet); while one is, its own; while none is, the focused record's, every one disabled.
    /// </summary>
    private IReadOnlyList<RecordCommand> CurrentCommands(TRecord focused, out bool areForSet)
    {
        areForSet = _selection.Count > 1;
        if (areForSet)
        {
            return ForSet(CommandsFor(SelectedRecords), CommandsFor(focused));
        }

        if (_selection.Count == 1)
        {
            return CommandsFor(_selection.FocusedIfSelected ?? _selection.Selected.First());
        }

        return [.. CommandsFor(focused).Select(static command => command with { IsEnabled = false, Tooltip = NothingSelectedTooltip })];
    }

    private const string NothingSelectedTooltip = "Nothing is selected: select a record to act on it.";

    /// <summary>setCommands, then each of oneCommands -- a record's own -- the set has none of the same label for, disabled: a command acts on the whole selection or not at all.</summary>
    private static IReadOnlyList<RecordCommand> ForSet(IReadOnlyList<RecordCommand> setCommands, IReadOnlyList<RecordCommand> oneCommands)
    {
        var setLabels = setCommands.Select(static command => command.Label).ToHashSet(StringComparer.Ordinal);
        return [.. setCommands, .. oneCommands.Where(command => !setLabels.Contains(command.Label)).Select(static command => command with { IsEnabled = false, Tooltip = OneRecordOnlyTooltip })];
    }

    private const string OneRecordOnlyTooltip = "Acts on one record: select just one to use it.";

    /// <summary>Shows what is wrong with the selected record above the inspector (nothing hides the strip); a tab with HasInspector only.</summary>
    protected void ShowRecordProblems(string? text)
    {
        if (_recordProblemsWindow is not { } strip || _inspectorWindow is not { } inspector)
        {
            return;
        }

        var isShown = !string.IsNullOrEmpty(text);
        strip.UpdateText(text ?? string.Empty);
        if (strip.IsVisible == isShown)
        {
            return;
        }

        strip.IsVisible = isShown;
        LayOutInspector(_area);
    }

    /// <summary>Builds the buttons over the inspector again for the selected record -- after what it can do changed (a save).</summary>
    protected void RefreshCommands()
    {
        if (_isOpen && FocusedRecord is { } record)
        {
            RebuildCommandBar(record);
        }
    }

    /// <summary>One button per command of record, each running it on the next Update, so nothing it rebuilds is the button being clicked.</summary>
    private void RebuildCommandBar(TRecord record)
    {
        if (_commandBarWindow is not { } bar)
        {
            return;
        }

        var elementPool = _context.UiEngine.ElementPoolService;
        elementPool.CloseAllChildren(bar);
        var font = _context.UiEngine.FontService.GetFont(UIEngine.UI.Chrome.FontChrome.DefaultFontSize);
        _commandButtons.Clear();
        foreach (var command in CurrentCommands(record, out _))
        {
            var size = new Vector2(font.MeasureString(command.Label).X + CommandButtonPadding, CommandBarHeight);
            var button = elementPool.CreateElement<Button>(bar, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            });
            button.SetText(command.Label);
            button.TooltipText = command.Tooltip;
            button.Enabled = command.IsEnabled;
            button.Clicked += _ => _pendingCommand = command.Run;
            bar.AddChild(button);
            _commandButtons.Add((button, size, command.EndsRow && command.NoteAfter is null));
            if (command.NoteAfter is { } note)
            {
                var noteSize = new Vector2(font.MeasureString(note).X + CommandButtonPadding, CommandBarHeight);
                var noteLabel = elementPool.CreateElement<Label>(bar, new ElementOptions
                {
                    Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = noteSize, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
                    Text = new TextOptions { Text = note, TextColor = WindowPalette.BodyTextColor },
                });
                bar.AddChild(noteLabel);
                _commandButtons.Add((noteLabel, noteSize, command.EndsRow));
            }
        }

        _viewOptionToggles.Clear();
        foreach (var option in ViewOptions)
        {
            var size = new Vector2(Toggle.CheckboxSize + ToggleLabelGap + font.MeasureString(option.Label).X, CommandBarHeight);
            var toggle = elementPool.CreateElement<Toggle>(bar, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = size, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false },
            });
            toggle.Configure(option.IsOn(), FieldRow.ToggleOnColor, WindowPalette.EditableControlBackground, option.Changed);
            toggle.SetLabel(option.Label, font, WindowPalette.ControlLabelTextColor);
            toggle.TooltipText = option.Tooltip;
            bar.AddChild(toggle);
            _viewOptionToggles.Add((toggle, size));
        }

        bar.IsVisible = bar.ChildElements.Count > 0;
        LayOutInspector(_area);
    }

    /// <summary>The command buttons left to right, wrapping onto another row where width runs out or after one that ends its row (RecordCommand.EndsRow), then the view switches right-aligned on the last row -- or on a row of their own when they don't fit beside the buttons; returns the height the rows take.</summary>
    private float LayOutCommandBar(float width)
    {
        var x = 0f;
        var y = 0f;
        var endedRow = false;
        foreach (var (button, size, endsRow) in _commandButtons)
        {
            if (x > 0f && (endedRow || x + size.X > width))
            {
                x = 0f;
                y += CommandBarHeight + CommandButtonGap;
            }

            button.SetBounds(new Vector2(x, y), size);
            x += size.X + CommandButtonGap;
            endedRow = endsRow;
        }

        var togglesWidth = _viewOptionToggles.Sum(static toggle => toggle.Size.X + CommandButtonGap);
        if (_viewOptionToggles.Count > 0 && x > 0f && x + togglesWidth > width)
        {
            y += CommandBarHeight + CommandButtonGap;
        }

        var right = width;
        for (var index = _viewOptionToggles.Count - 1; index >= 0; index--)
        {
            var (toggle, size) = _viewOptionToggles[index];
            right -= size.X;
            toggle.SetBounds(new Vector2(right, y), size);
            right -= CommandButtonGap;
        }

        return y + CommandBarHeight;
    }

    /// <summary>The commands at the pointer -- the same ones the bar's buttons run -- after a right-click on record: one already selected keeps the selection, any other is selected alone.</summary>
    private void OpenRecordMenu(TRecord record, Point position)
    {
        _selection.ContextClick(record);

        var commands = CurrentCommands(record, out var areForSet);
        commands = areForSet ? [.. commands, .. ForSet(MenuOnlyCommandsFor(SelectedRecords), MenuOnlyCommandsFor(record))] : [.. commands, .. MenuOnlyCommandsFor(record)];

        List<DropdownOption> options = [.. commands.Select(command => new DropdownOption(command.Label, KeyLabelOf(command), command.IsEnabled, () => _pendingCommand = command.Run))];
        if (FolderMenu() is { } folderMenu)
        {
            options.AddRange(folderMenu.OptionsForItems([.. SelectedRecords.Select(IdOf)]));
        }

        OpenMenu(position, options);
    }

    private void OpenMenu(Point position, IReadOnlyList<DropdownOption> options)
    {
        if (options.Count > 0)
        {
            _context.ContextMenuController.Open(new Vector2(position.X, position.Y), options);
        }
    }

    /// <summary>The folder options of the browser's menus; null for a tab without folders.</summary>
    private ListFolderMenu<Guid>? FolderMenu() =>
        Folders is { } folders && _folderedList is { } foldered ? new ListFolderMenu<Guid>(folders.Folders, folders.Edits, foldered, AskForText) : null;

    private void AskForText(TextEntryRequest request, Action<string> saved)
    {
        var screen = _context.UiEngine.RenderService.ScreenSize;
        _context.FocusElement(TextEntryDialog.Show(_context.UiEngine.ElementPoolService, _context.Layers, new Rectangle(0, 0, (int)screen.X, (int)screen.Y), request, saved));
    }

    private static string? KeyLabelOf(RecordCommand command) => command.Key switch
    {
        null => null,
        { } key => ModifiersLabelOf(command.KeyModifiers) + key switch
        {
            Keys.Delete => "Del",
            Keys.Insert => "Ins",
            var other => other.ToString(),
        },
    };

    private static string ModifiersLabelOf(KeyModifiers modifiers) =>
        ((modifiers & KeyModifiers.Control) != 0 ? "Ctrl+" : string.Empty)
        + ((modifiers & KeyModifiers.Shift) != 0 ? "Shift+" : string.Empty)
        + ((modifiers & KeyModifiers.Alt) != 0 ? "Alt+" : string.Empty);

    /// <summary>
    /// A key pressed while the browser (its list, or anything in it but the search box) has focus: the list's moves
    /// (ListKeyNavigation) over the listed records, a page the rows the list shows at once, with Shift and Ctrl as
    /// ListSelection says; Ctrl+A, Ctrl+Space and Escape on the selection; the current commands' keys (RecordCommand.Key),
    /// as their buttons run them, or why they can't on the status line; Insert, New; Left and Right, the focused record's
    /// folder closed and opened.
    /// </summary>
    private bool OnBrowserKeyPressed(Keys key)
    {
        var modifiers = _browserWindow.InputModifiers;
        if (TrySelectionKey(key, modifiers))
        {
            return true;
        }

        if (key == Keys.Insert)
        {
            if (NewRecordLabel is null)
            {
                return false;
            }

            if (NewRecordRefusal is { } refusal)
            {
                _context.Status.Show(refusal);
                return true;
            }

            _newRecordRequested = true;
            return true;
        }

        return TryMoveSelection(key, modifiers) || TryFolderKey(key, modifiers) || TryRunCommandKey(key, modifiers);
    }

    private bool TryFolderKey(Keys key, KeyModifiers modifiers)
    {
        if (key is not (Keys.Left or Keys.Right) || modifiers != KeyModifiers.None || _folderedList is not { } foldered
            || FocusedRecord is not { } focused || Folders?.Folders.FolderOf(IdOf(focused)) is not { } folder)
        {
            return false;
        }

        var opens = key == Keys.Right;
        if (foldered.IsOpen(folder.Id) == opens)
        {
            return true;
        }

        foldered.SetOpen(folder.Id, opens);
        RebuildRows();
        if (opens)
        {
            BringSelectedRowIntoView();
        }
        else
        {
            foldered.HeaderOf(folder.Id)?.BringIntoView();
        }

        return true;
    }

    /// <summary>Ctrl+A selects every listed record, Ctrl+Space toggles the focused one, Escape keeps only it -- in a browser selecting several.</summary>
    private bool TrySelectionKey(Keys key, KeyModifiers modifiers)
    {
        var control = (modifiers & KeyModifiers.Control) != 0;
        return key switch
        {
            Keys.A when control => _selection.SelectAll(_listedOrder),
            Keys.Space when control => _selection.ToggleFocused(),
            Keys.Escape => _selection.CollapseToFocused(),
            _ => false,
        };
    }

    private bool TryRunCommandKey(Keys key, KeyModifiers modifiers)
    {
        if (FocusedRecord is not { } record)
        {
            return false;
        }

        foreach (var command in CurrentCommands(record, out _))
        {
            if (command.Key != key || command.KeyModifiers != modifiers)
            {
                continue;
            }

            if (command.IsEnabled)
            {
                _pendingCommand = command.Run;
            }
            else
            {
                _context.Status.Show(command.Tooltip.Text);
            }

            return true;
        }

        return false;
    }

    /// <summary>Moves the focus over the records the list holds, in the order shown -- never onto a heading, the pinned row or the empty-list message -- selecting as modifiers say (ListSelection) and bringing the focused row into view.</summary>
    private bool TryMoveSelection(Keys key, KeyModifiers modifiers)
    {
        var rowsPerPage = (int)(_listWindow.ContentSize.Y / RowHeight);
        if (!_selection.TryMoveByKey(key, modifiers, _listedOrder, rowsPerPage, out var target))
        {
            return false;
        }

        if (target is not null)
        {
            BringSelectedRowIntoView();
        }

        return true;
    }

    /// <summary>A key pressed while the inspector or a control in it has focus: Home focuses its first tab stop, End its last, in the order Tab walks, brought into view.</summary>
    private bool OnInspectorKeyPressed(Keys key)
    {
        if (key is not (Keys.Home or Keys.End) || _inspectorWindow is not { } inspector)
        {
            return false;
        }

        var tabStops = new List<Element>();
        inspector.CollectTabStops(tabStops);
        if (tabStops.Count == 0)
        {
            return true;
        }

        var target = key == Keys.Home ? tabStops[0] : tabStops[^1];
        _context.FocusElement(target);
        target.BringIntoView();
        return true;
    }

    /// <summary>Rebuilds the browser's rows, keeping the selection -- after a record's name or marker changed.</summary>
    protected void RefreshRows()
    {
        if (_isOpen)
        {
            RebuildRows();
        }
    }

    /// <summary>Shows the selected record again in every window -- after it changed.</summary>
    protected void RefreshSelected()
    {
        if (_isOpen && FocusedRecord is { } record)
        {
            Show(record);
        }
    }

    /// <summary>Shows the selected record again in the preview and details panes alone -- after something only they show changed (the cell a sprite tab looks at).</summary>
    protected void RefreshPreviewAndDetails()
    {
        if (!_isOpen || FocusedRecord is not { } record)
        {
            return;
        }

        if (_previewWindow is { } previewWindow)
        {
            ShowInPreview(previewWindow, record, PreviewWidth);
        }

        if (_detailsWindow is { } detailsWindow)
        {
            ShowInDetails(detailsWindow, record, DetailsWidth);
        }

        ShowTitles(record);
        ArrangeColumns();
    }

    /// <summary>Closes the tab's windows and builds them again over what it shows now, keeping the selection by id -- after the session it reads was rebuilt; nothing while it is closed.</summary>
    protected void Reopen()
    {
        if (!_isOpen)
        {
            return;
        }

        var context = _context;
        var area = _area;
        Close();
        context.RemoveAllInputHandlers();
        Open(context, area);
    }

    public void Open(WorkshopTabContext context, Rectangle area)
    {
        _context = context;
        _area = area;
        RemapSelectionById();
        _isOpen = true;
        _selection.Mode = SelectsOneRecord ? SelectionMode.Single : SelectionMode.Multiple;
        _selection.Changed -= OnSelectionChanged;
        _selection.Changed += OnSelectionChanged;

        BuildFilter();
        BuildBrowser(area);
        BuildInspector(area);
        BuildPreview(area);
        BuildDetails(area);
        RebuildRows();
        OnOpened(context);

        if (FocusedRecord is { } selectedRecord)
        {
            _shownRecord = selectedRecord;
            ShowRelatedRecords(selectedRecord);
            ShowTitles(selectedRecord);
            if (_inspectorWindow is { } inspector)
            {
                ShowInInspector(inspector, selectedRecord);
            }

            RebuildCommandBar(selectedRecord);
            OnSelected(selectedRecord);
        }
        else if (FirstRecordToSelect() is { } first)
        {
            Select(first);
        }

        ArrangeColumns();
        BringSelectedRowIntoView();
    }

    /// <summary>The first record listed, null for none -- in a tab with folders, on its first open in this run, the first of the first folder holding any, which is opened.</summary>
    private TRecord? FirstRecordToSelect()
    {
        if (_folderedList is { } foldered && _openFolderIds is null && !foldered.IsNarrowed && Folders is { } folders)
        {
            var heldIds = AllRecords.Select(IdOf).ToHashSet();
            if (folders.Folders.InNameOrder.FirstOrDefault(folder => folders.Folders.KeysIn(folder.Id).Any(heldIds.Contains)) is { } firstFolder)
            {
                foldered.SetOpen(firstFolder.Id, isOpen: true);
                RebuildRows();
            }
        }

        return _rows.Count > 0 ? _rows[0].Record : null;
    }

    /// <summary>The selection, focus and anchor put on the records now held under the same ids -- the tab's records are new ones after a session swap -- leaving out any no longer held.</summary>
    private void RemapSelectionById()
    {
        if (FocusedRecord is null && _selection.Count == 0)
        {
            return;
        }

        var byId = new Dictionary<Guid, TRecord>();
        foreach (var record in AllRecords)
        {
            byId.TryAdd(IdOf(record), record);
        }

        TRecord? Remapped(TRecord? record) => record is not null && byId.TryGetValue(IdOf(record), out var held) ? held : null;

        var focused = Remapped(FocusedRecord);
        var selected = _selection.Selected.Select(Remapped).OfType<TRecord>().ToList();
        if (focused is null)
        {
            _selection.Clear();
            return;
        }

        _selection.Replace(selected, focused);
    }

    /// <summary>Unselects every record the tab no longer holds (an undone paste, a published deletion); the focus stays on its record, pinned and shown, until another is chosen.</summary>
    private void LetGoOfRecordsNoLongerHeld()
    {
        if (_selection.Count == 0)
        {
            return;
        }

        var held = new HashSet<TRecord>(AllRecords, ReferenceEqualityComparer.Instance);
        var focused = FocusedRecord;
        _selection.Keep(record => held.Contains(record) || ReferenceEquals(record, focused));
        if (focused is not null && !held.Contains(focused))
        {
            _selection.Unselect(focused);
        }
    }

    /// <summary>Scrolls the browser's list so the selected record's row shows, when the search shows it.</summary>
    private void BringSelectedRowIntoView()
    {
        foreach (var (record, row) in _rows)
        {
            if (ReferenceEquals(record, FocusedRecord))
            {
                row.BringIntoView();
                return;
            }
        }
    }

    public bool TrySelectRecord(Guid recordId)
    {
        if (!_isOpen)
        {
            return false;
        }

        foreach (var record in AllRecords)
        {
            if (IdOf(record) == recordId)
            {
                GoToFolderOf(record);
                Select(record);
                BringSelectedRowIntoView();
                return true;
            }
        }

        return false;
    }

    public void Resize(Rectangle area)
    {
        if (!_isOpen)
        {
            return;
        }

        _browserWindow.SetMaximumSize(BrowserSize(area));
        _browserWindow.SetSize(BrowserSize(area));
        _searchBox.SetMaximumSize(SearchBoxSize());
        _searchBox.SetSize(SearchBoxSize());
        _newRecordButton?.SetRelativePosition(NewRecordButtonPosition());
        _filterButton?.SetRelativePosition(FilterButtonPosition());
        _filterChips?.SetWidth(ControlRowsWidth);
        _listWindow.SetMaximumSize(ListSize());
        _listWindow.SetBounds(new Vector2(0, ListTop()), ListSize());
        _area = area;
        LayOutInspector(area);
        _previewWindow?.SetMaximumSize(PreviewMaximumSize(area));
        _previewWindow?.SetSize(PreviewMaximumSize(area));
        _previewWindow?.SetRelativePosition(PreviewPosition(area));
        _detailsWindow?.SetMaximumSize(DetailsMaximumSize(area));
        _detailsWindow?.SetSize(DetailsMaximumSize(area));
        _detailsWindow?.SetRelativePosition(DetailsPosition(area));
        OnResized(area);
        ArrangeColumns();
    }

    public void Close()
    {
        if (!_isOpen)
        {
            return;
        }

        OnClosing();
        _isOpen = false;
        _openFolderIds = _folderedList is { } foldered ? [.. foldered.OpenFolderIds] : null;
        _folderedList = null;
        _folderDragging = null;
        _rows.Clear();
        _searchedRecords.Clear();
        _newRecordButton = null;
        _newRecordRequested = false;
        _filterButton = null;
        _filterChips = null;
        _clearFiltersRequested = false;
        _rowsRebuildRequested = false;
        _listedRecords.Clear();
        _listedOrder.Clear();
        _shownRecord = null;
        _pinnedRecord = null;
        _context.Layers.Remove(UiLayer.Base, _browserWindow);
        if (_previewWindow is { } openPreview)
        {
            _context.Layers.Remove(UiLayer.Base, openPreview);
        }

        if (_detailsWindow is { } detailsWindow)
        {
            _context.Layers.Remove(UiLayer.Base, detailsWindow);
            detailsWindow.Close();
            _detailsWindow = null;
        }

        if (_inspectorWindow is { } inspectorWindow)
        {
            _context.Layers.Remove(UiLayer.Base, inspectorWindow);
            inspectorWindow.Close();
            _inspectorWindow = null;
        }

        if (_recordProblemsWindow is { } recordProblemsWindow)
        {
            _context.Layers.Remove(UiLayer.Base, recordProblemsWindow);
            recordProblemsWindow.Close();
            _recordProblemsWindow = null;
        }

        if (_commandBarWindow is { } commandBarWindow)
        {
            _context.Layers.Remove(UiLayer.Base, commandBarWindow);
            commandBarWindow.Close();
            _commandBarWindow = null;
        }

        _pendingCommand = null;

        _browserWindow.Close();
        _previewWindow?.Close();
        _previewWindow = null;
    }

    public void Update(GameTime gameTime)
    {
        var mode = SelectsOneRecord ? SelectionMode.Single : SelectionMode.Multiple;
        if (_selection.Mode != mode)
        {
            _selection.Mode = mode;
        }

        if (_searchFilter.Update(_searchBox.OriginalText))
        {
            RebuildRows(isNewSearch: true);
        }

        if (_folderedList is { } foldered)
        {
            if (_rowsRebuildRequested)
            {
                RebuildRequestedRows();
            }
            else if (foldered.IsOutOfDate)
            {
                RebuildRows();
            }

            foldered.Update();
        }
        else
        {
            FitRowsToList();
        }

        if (_pendingCommand is { } command)
        {
            _pendingCommand = null;
            OnBeforeCommand();
            command();
        }

        if (_clearFiltersRequested)
        {
            _clearFiltersRequested = false;
            _filter?.Selection.Clear();
        }

        if (_newRecordRequested)
        {
            _newRecordRequested = false;
            OnBeforeCommand();
            if (NewRecordRefusal is null && CreateNewRecord() is { } created)
            {
                RebuildRows();
                Select(created);
                BringSelectedRowIntoView();
            }
        }

        if (_rowsRebuildRequested)
        {
            RebuildRequestedRows();
        }

        ArrangeColumns();
        OnUpdate(gameTime);
    }

    private void RebuildRequestedRows()
    {
        _rowsRebuildRequested = false;
        RebuildRows();
        BringSelectedRowIntoView();
    }

    private void BuildBrowser(Rectangle area)
    {
        var elementPool = _context.UiEngine.ElementPoolService;
        _browserWindow = elementPool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(area.X + Margin, area.Y + Margin), Size = BrowserSize(area), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, TitleText = BrowserTitle, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        _browserWindow.Initialize();
        _browserWindow.OnKeyPressed = OnBrowserKeyPressed;
        _context.Layers.Add(UiLayer.Base, _browserWindow);

        _searchBox = elementPool.CreateElement<TextBox>(_browserWindow, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(ControlRowsInset, 0), Size = SearchBoxSize(), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.BodyTextColor },
        });
        _searchBox.GhostText = SearchGhostText;
        _searchBox.GhostTextColor = WindowPalette.GhostTextOnLightColor;
        _searchBox.SetText(_searchFilter.AppliedText);
        _browserWindow.AddChild(_searchBox);

        if (_filter is { } filter)
        {
            _filterButton = elementPool.CreateElement<ListFilterButton>(_browserWindow, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = FilterButtonPosition(), Size = new Vector2(_filterButtonWidth, SearchBoxHeight), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false },
            });
            _filterButton.Configure(new ListFilterMenuSource<TRecord>(filter, () => _searchedRecords));
            _filterButton.TooltipText = FilterButtonTooltip;
            _browserWindow.AddChild(_filterButton);

            var chipsWidth = ControlRowsWidth;
            _filterChips = elementPool.CreateElement<ListFilterChips>(_browserWindow, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(ControlRowsInset, SearchBoxHeight + SearchGap), Size = new Vector2(chipsWidth, 0), MaximumSize = new Vector2(chipsWidth, MaximumChipsHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            });
            _filterChips.ContentPadding = Vector2.Zero;
            _filterChips.Configure(new ListFilterMenuSource<TRecord>(filter, () => _searchedRecords), chipsWidth);
            _browserWindow.AddChild(_filterChips);
        }

        if (NewRecordLabel is { } newRecordLabel)
        {
            _newRecordButton = elementPool.CreateElement<Button>(_browserWindow, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = NewRecordButtonPosition(), Size = new Vector2(NewRecordButtonWidth, SearchBoxHeight), DisplayMode = ElementDisplayMode.Fixed },
            });
            _newRecordButton.SetText(newRecordLabel);
            ShowNewRecordRefusal();
            _newRecordButton.Clicked += _ => _newRecordRequested = true;
            _browserWindow.AddChild(_newRecordButton);
        }

        _listWindow = elementPool.CreateElement<Window>(_browserWindow, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, ListTop()), Size = ListSize(), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollVertical = true, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        _browserWindow.AddChild(_listWindow);
        BuildFolderedList();
        if (_filterChips is { } chips)
        {
            chips.Resized += _ => LayOutList();
        }
    }

    /// <summary>For a tab with folders: the list grouped by them, the folders open that were, with its menus and dragging.</summary>
    private void BuildFolderedList()
    {
        if (Folders is not { } folders)
        {
            return;
        }

        var foldered = new FolderedList<TRecord, Guid>(_context.UiEngine.ElementPoolService, _listWindow, folders.Folders, IdOf, (_, record, width, indent) => AddedRow(record, CreateRecordRow(width, record, pinnedMarker: null, indent)))
        {
            AddLeadingRows = AddLeadingRows,
        };
        foreach (var folderId in _openFolderIds ?? [])
        {
            foldered.SetOpen(folderId, isOpen: true);
        }

        foldered.HeaderRightClicked += (folderId, position) => OpenMenu(position, FolderMenu()?.OptionsForHeading(folderId) ?? []);
        _listWindow.OnRightClicked = position => OpenMenu(position, FolderMenu()?.OptionsForEmptySpace() ?? []);
        _folderDragging = new FolderedListDragging<TRecord, Guid>(foldered, folders.Folders, folders.Edits, IdOf,
            record => _selection.IsSelected(record) ? SelectedRecords : [record],
            dragged => dragged.Count == 1 ? AppearanceOf(dragged[0]).Name : $"{dragged.Count} {RecordsNoun}",
            record =>
            {
                _context.FocusElement(_listWindow);
                _selection.ContextClick(record);
            });
        _context.AddContentDropHandler(_folderDragging);
        _folderedList = foldered;
    }

    private Window AddedRow(TRecord record, Window row)
    {
        _rows.Add((record, row));
        return row;
    }

    /// <summary>The list under the search box, and under the chips while any show, taking the rest of the browser's height.</summary>
    /// <remarks>Followed only once the list exists: chips checked before the tab opened (saved, or kept through a session swap) lay themselves out as they are added, and the list is first placed under them.</remarks>
    private void LayOutList()
    {
        if (!_isOpen)
        {
            return;
        }

        var position = new Vector2(0, ListTop());
        if (_listWindow.RelativePosition == position && _listWindow.CurrentSize == ListSize())
        {
            return;
        }

        _listWindow.SetMaximumSize(ListSize());
        _listWindow.SetBounds(position, ListSize());
    }

    /// <summary>Where the list starts: under the search box, and under the chips and a gap while any show.</summary>
    private float ListTop() =>
        SearchBoxHeight + SearchGap + (_filterChips is { IsVisible: true } chips ? chips.CurrentSize.Y + SearchGap : 0f);

    /// <summary>
    /// The filter over FilterGroups as the tab offers them now, keeping every choice still offered that was checked --
    /// on the first open, the ones this user last had checked here (WorkshopTabContext.BrowserFilters); none for a tab
    /// offering no group.
    /// </summary>
    private void BuildFilter()
    {
        var checkedIds = _filter?.Selection.CheckedIds() ?? _context.BrowserFilters?.CheckedIdsFor(Title) ?? [];
        if (_filter is { } previous)
        {
            previous.Selection.Changed -= OnFilterChanged;
        }

        var groups = FilterGroups;
        _filter = groups.Count == 0 ? null : new ListFilter<TRecord>(groups);
        if (_filter is not { } filter)
        {
            return;
        }

        filter.Selection.SetCheckedIds(checkedIds);
        if (filter.Selection.CheckedCount != checkedIds.Count)
        {
            _context.BrowserFilters?.Save(Title, filter.Selection.CheckedIds());
        }

        filter.Selection.Changed += OnFilterChanged;
        var font = _context.UiEngine.FontService.GetFont(UIEngine.UI.Chrome.FontChrome.DefaultFontSize);
        _filterButtonWidth = ListFilterButton.WidthFor(font, filter.Choices.Count);
    }

    private void OnFilterChanged(ListFilterSelection selection)
    {
        _context.BrowserFilters?.Save(Title, selection.CheckedIds());
        if (_isOpen)
        {
            RebuildRows(isNewSearch: true);
            BringSelectedRowIntoView();
        }
    }

    private void BuildInspector(Rectangle area)
    {
        if (!HasInspector)
        {
            return;
        }

        var elementPool = _context.UiEngine.ElementPoolService;
        _recordProblemsWindow = elementPool.CreateElement<TextWindow>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(MinimumInspectorWidth, RecordProblemsHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserFocus = false, CanUserScrollVertical = true },
            Content = new ElementContentOptions { ContentColor = BuildersPalette.RecordProblemsBackground },
            Text = new TextOptions { Text = string.Empty, TextColor = BuildersPalette.RecordProblemsText, Multiline = true },
        });
        _recordProblemsWindow.Initialize();
        _recordProblemsWindow.IsVisible = false;
        _context.Layers.Add(UiLayer.Base, _recordProblemsWindow);

        _commandBarWindow = elementPool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(MinimumInspectorWidth, CommandBarHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        _commandBarWindow.ContentPadding = Vector2.Zero;
        _commandBarWindow.Initialize();
        _commandBarWindow.IsVisible = false;
        _context.Layers.Add(UiLayer.Base, _commandBarWindow);

        _inspectorWindow = elementPool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(MinimumInspectorWidth, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, TitleText = InspectorTitle, CanUserScrollVertical = true, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        _inspectorWindow.Initialize();
        _inspectorWindow.OnKeyPressed = OnInspectorKeyPressed;
        _context.Layers.Add(UiLayer.Base, _inspectorWindow);
        LayOutInspector(area);
    }

    /// <summary>The inspector column between the browser and the preview, under the record's problems while they show.</summary>
    private void LayOutInspector(Rectangle area)
    {
        if (_inspectorWindow is not { } inspector || _recordProblemsWindow is not { } strip)
        {
            return;
        }

        var x = area.X + Margin * 2 + BrowserWidth;
        var width = InspectorWidth(area);
        var top = area.Y + Margin;
        if (strip.IsVisible)
        {
            var stripSize = new Vector2(width, RecordProblemsHeight);
            strip.SetMaximumSize(stripSize);
            strip.SetBounds(new Vector2(x, top), stripSize);
            top += RecordProblemsHeight + Margin;
        }

        if (_commandBarWindow is { IsVisible: true } bar)
        {
            var barSize = new Vector2(width, LayOutCommandBar(width));
            bar.SetMaximumSize(barSize);
            bar.SetBounds(new Vector2(x, top), barSize);
            top += barSize.Y + Margin;
        }

        var inspectorSize = new Vector2(width, System.Math.Max(60f, area.Bottom - Margin - top));
        var scroll = inspector.ScrollOffset;
        inspector.SetMaximumSize(inspectorSize);
        inspector.SetBounds(new Vector2(x, top), inspectorSize);
        inspector.ScrollTo(scroll);
    }

    private float InspectorWidth(Rectangle area) => System.Math.Max(MinimumInspectorWidth, area.Width - BrowserWidth - PreviewSpace - Margin * 3 - (HasDetails ? DetailsWidth + Margin : 0));

    private void BuildPreview(Rectangle area)
    {
        if (!HasPreview)
        {
            return;
        }

        var previewWindow = _context.UiEngine.ElementPoolService.CreateElement<TPreview>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = PreviewPosition(area), MaximumSize = PreviewMaximumSize(area), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = PreviewTitle, ShowBorder = true, CanUserScrollVertical = true, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        if (FocusedRecord is { } selectedRecord)
        {
            ShowInPreview(previewWindow, selectedRecord, PreviewWidth);
        }

        previewWindow.Initialize();
        _context.Layers.Add(UiLayer.Base, previewWindow);
        _previewWindow = previewWindow;
    }

    private void BuildDetails(Rectangle area)
    {
        _detailsWindow = CreateDetailsWindow(_context.UiEngine.ElementPoolService, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = DetailsPosition(area), MaximumSize = DetailsMaximumSize(area), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = DetailsTitle, ShowBorder = true, CanUserScrollVertical = true, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        if (_detailsWindow is not { } detailsWindow)
        {
            return;
        }

        if (FocusedRecord is { } selectedRecord)
        {
            ShowInDetails(detailsWindow, selectedRecord, DetailsWidth);
        }

        detailsWindow.Initialize();
        _context.Layers.Add(UiLayer.Base, detailsWindow);
    }

    /// <param name="isNewSearch">Whether the search or a filter changed, which shows every folder with a match open again.</param>
    private void RebuildRows(bool isNewSearch = false)
    {
        LetGoOfRecordsNoLongerHeld();
        if (_folderedList is { } foldered)
        {
            RebuildFolderedRows(foldered, isNewSearch);
            _filterButton?.RefreshMenu();
            return;
        }

        var elementPool = _context.UiEngine.ElementPoolService;
        elementPool.CloseAllChildren(_listWindow);
        _rows.Clear();

        using (_listWindow.BeginLayoutBatch())
        {
            AddRows(elementPool);
        }

        _filterButton?.RefreshMenu();
    }

    /// <summary>The rows of a tab with folders. Every record is handed to the list, in the sections' order, with those the search and filters leave as its matches; what it then shows is what the list holds (_listedRecords, _listedOrder).</summary>
    private void RebuildFolderedRows(FolderedList<TRecord, Guid> foldered, bool isNewSearch)
    {
        var searchedSections = BuildSections(_searchFilter.AppliedText);
        ListedSections(searchedSections);
        var isNarrowed = IsListNarrowed;
        var matching = isNarrowed ? new HashSet<TRecord>(_listedRecords, ReferenceEqualityComparer.Instance) : null;
        var allSections = _searchFilter.AppliedText.Length == 0 ? searchedSections : BuildSections(string.Empty);
        foldered.SetItems([.. allSections.SelectMany(static section => section.Records)], matching is null ? null : matching.Contains, isNewSearch);
        if (_wasListNarrowed && !isNarrowed && FocusedRecord is { } focused)
        {
            OpenFolderOf(focused);
        }

        _wasListNarrowed = isNarrowed;
        _isPinnedRecordMatching = FocusedRecord is { } record && _listedRecords.Contains(record);
        _listedRecords.Clear();
        _listedOrder.Clear();
        _listedOrder.AddRange(foldered.ShownItems);
        _listedRecords.UnionWith(_listedOrder);
        ShowBrowserTitle();
        foldered.Update();
    }

    /// <summary>Whether the focused record matched as the rows were last made, so a pinned row is for a closed folder.</summary>
    private bool _isPinnedRecordMatching;

    /// <summary>The rows above the sections or folders: the pinned record's, then the empty list's message.</summary>
    private void AddLeadingRows(float rowWidth)
    {
        _rows.Clear();
        _pinnedRecord = FocusedRecord is { } selected && !_listedRecords.Contains(selected) ? selected : null;
        if (_pinnedRecord is { } pinned)
        {
            var pinnedRow = CreateRecordRow(rowWidth, pinned, _folderedList is not null && _isPinnedRecordMatching ? PinnedFromClosedFolderMarker : PinnedMarker);
            pinnedRow.DragSource = _folderDragging?.SourceFor(pinned);
            _listWindow.AddChild(AddedRow(pinned, pinnedRow));
        }

        if (_rowsListed == 0 && IsListNarrowed)
        {
            AddEmptyListRows(rowWidth);
        }
    }

    /// <summary>The list's rows: the leading ones, then each section's heading and records.</summary>
    private void AddRows(ElementPoolService elementPool)
    {
        var rowWidth = _listWindow.ContentSize.X;
        var listedSections = ListedSections(BuildSections(_searchFilter.AppliedText));
        ShowBrowserTitle();
        AddLeadingRows(rowWidth);

        var headingFont = _context.UiEngine.FontService.GetFont(UIEngine.UI.Chrome.FontChrome.DefaultFontSize);
        foreach (var section in listedSections)
        {
            var headingSize = new Vector2(rowWidth, RowHeight);
            var headingRow = elementPool.CreateElement<TextWindow>(_listWindow, new ElementOptions
            {
                Layout = new ElementLayoutOptions { Size = headingSize, MinimumSize = headingSize, MaximumSize = headingSize, DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
                Content = new ElementContentOptions { ContentColor = HeadingColor },
                Text = new TextOptions { Text = section.Heading, TextColor = WindowPalette.ControlLabelTextColor, SingleLine = true },
            });
            if (headingFont.MeasureString(section.Heading).X > rowWidth - UIEngine.UI.Chrome.WindowChrome.ControlTextInset * 2)
            {
                headingRow.TooltipText = section.Heading;
            }

            _listWindow.AddChild(headingRow);

            foreach (var record in section.Records)
            {
                _listWindow.AddChild(AddedRow(record, CreateRecordRow(rowWidth, record, pinnedMarker: null)));
            }
        }
    }

    /// <summary>Gives every row and heading the list's content width once it differs from theirs -- narrower once the scrollbar shows, so the row markers stay clear of it.</summary>
    private void FitRowsToList()
    {
        var width = _listWindow.ContentSize.X;
        if (width <= 0f || _listWindow.ChildElements.Count == 0 || System.Math.Abs(_listWindow.ChildElements[0].CurrentSize.X - width) < 0.5f)
        {
            return;
        }

        using (_listWindow.BeginLayoutBatch())
        {
            foreach (var row in _listWindow.ChildElements.ToArray())
            {
                var size = new Vector2(width, row.CurrentSize.Y);
                row.SetMinimumSize(size);
                row.SetMaximumSize(size);
                row.SetFixedSize(size);
            }
        }
    }

    /// <summary>How many records the search and filters leave, those of closed folders counted.</summary>
    private int _rowsListed;

    /// <summary>Whether the search or a filter narrows the list.</summary>
    private bool IsListNarrowed => _searchFilter.AppliedText.Length > 0 || _filter is { Selection.IsEmpty: false };

    /// <summary>
    /// The search's sections less what the filters remove, a heading left empty dropped; keeps every record the search
    /// left (what the filter menu counts over) and how many are listed.
    /// </summary>
    private IReadOnlyList<RecordBrowserSection<TRecord>> ListedSections(IReadOnlyList<RecordBrowserSection<TRecord>> searchedSections)
    {
        _searchedRecords.Clear();
        _listedRecords.Clear();
        _listedOrder.Clear();
        var searched = new HashSet<TRecord>(ReferenceEqualityComparer.Instance);
        var listed = _listedRecords;
        var listedSections = new List<RecordBrowserSection<TRecord>>(searchedSections.Count);
        foreach (var section in searchedSections)
        {
            var records = new List<TRecord>(section.Records.Count);
            foreach (var record in section.Records)
            {
                if (searched.Add(record))
                {
                    _searchedRecords.Add(record);
                }

                if (_filter is null || _filter.Matches(record))
                {
                    records.Add(record);
                    if (listed.Add(record))
                    {
                        _listedOrder.Add(record);
                    }
                }
            }

            if (records.Count > 0)
            {
                listedSections.Add(records.Count == section.Records.Count ? section : section with { Records = records });
            }
        }

        _rowsListed = listed.Count;
        return listedSections;
    }

    /// <summary>The browser's own title while nothing narrows the list; "Items (4 of 13)" while anything does, then BrowserTitleSuffix; then, while several are selected, "-- 4 selected" and how many of them the list hides -- and the New button as NewRecordRefusal says.</summary>
    private void ShowBrowserTitle()
    {
        var title = IsListNarrowed ? $"{Title} ({_rowsListed} of {AllRecords.Count()}){BrowserTitleSuffix}" : BrowserTitle;
        _browserWindow.TitleText = title + SelectionTitleSuffix();
        ShowNewRecordRefusal();
    }

    /// <summary>" -- 4 selected" while several are, with ", 1 hidden" while the list doesn't show some; nothing for one.</summary>
    private string SelectionTitleSuffix()
    {
        if (_selection.Count < 2)
        {
            return string.Empty;
        }

        var hidden = _selection.HiddenCount(_listedOrder);
        return hidden == 0 ? $" -- {_selection.Count} selected" : $" -- {_selection.Count} selected, {hidden} hidden";
    }

    /// <summary>The New button enabled, with its tooltip, or disabled with NewRecordRefusal as its tooltip.</summary>
    private void ShowNewRecordRefusal()
    {
        if (_newRecordButton is not { } button)
        {
            return;
        }

        var refusal = NewRecordRefusal;
        button.Enabled = refusal is null;
        button.TooltipText = refusal ?? NewRecordTooltip;
    }

    /// <summary>A list narrowed to nothing: what narrowed it -- the search text, quoted, then each checked filter -- and Clear filters while any is checked.</summary>
    private void AddEmptyListRows(float rowWidth)
    {
        var elementPool = _context.UiEngine.ElementPoolService;
        var reasons = new List<string>();
        if (_searchFilter.AppliedText.Length > 0)
        {
            reasons.Add($"\"{_searchFilter.AppliedText}\"");
        }

        if (_filter is { } filter)
        {
            for (var choiceIndex = 0; choiceIndex < filter.Choices.Count; choiceIndex++)
            {
                if (filter.Selection.IsChecked(choiceIndex))
                {
                    reasons.Add(filter.Choices[choiceIndex].Label.Text);
                }
            }
        }

        var messageSize = new Vector2(rowWidth, EmptyListMessageHeight);
        var message = elementPool.CreateElement<TextWindow>(_listWindow, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = messageSize, MinimumSize = messageSize, MaximumSize = messageSize, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Text = new TextOptions { Text = $"No {RecordsNoun} match {string.Join(", ", reasons)}", TextColor = WindowPalette.TitleTextColor, Multiline = true },
        });
        _listWindow.AddChild(message);

        if (_filter is not { Selection.IsEmpty: false })
        {
            return;
        }

        var buttonSize = new Vector2(ClearFiltersButtonWidth, RowHeight);
        var clear = elementPool.CreateElement<Button>(_listWindow, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = buttonSize, MinimumSize = buttonSize, MaximumSize = buttonSize, DisplayMode = ElementDisplayMode.Fixed },
        });
        clear.SetText(ListFilterButton.ClearFiltersLabel);
        clear.Clicked += _ => _clearFiltersRequested = true;
        _listWindow.AddChild(clear);
    }

    /// <summary>The record's row (RecordRow); a click on any of it selects the record. A pinned row (the selected record, which the list doesn't hold) says so with a last symbol, pinnedMarker.</summary>
    private Window CreateRecordRow(float width, TRecord record, RecordRowMarker? pinnedMarker, float indent = 0f)
    {
        var appearance = AppearanceOf(record);
        if (pinnedMarker is { } marker)
        {
            appearance = appearance with { Markers = [.. appearance.Markers, marker] };
        }

        var row = RecordRow.Create(_context.UiEngine.ElementPoolService, _listWindow, width, appearance, isSelected: _selection.IsSelected(record), indent);
        RecordRow.SetSelected(row, _selection.IsSelected(record), ReferenceEquals(record, _selection.Focused));

        row.Clicked += clicked =>
        {
            _context.FocusElement(_listWindow);
            _selection.Click(record, clicked.InputModifiers, _listedOrder);
        };
        row.OnRightClicked = position =>
        {
            _context.FocusElement(_listWindow);
            OpenRecordMenu(record, position);
        };
        return row;
    }

    /// <summary>Selects record alone and shows it -- shown again even when it already was.</summary>
    private void Select(TRecord record)
    {
        _isSelecting = true;
        _selection.SelectOnly(record);
        _isSelecting = false;
        Show(record);
    }

    /// <summary>
    /// After a gesture or call changed the selection: every row's fill and bar, the title's count, and -- when the focus
    /// moved to another record -- that record shown; otherwise the command bar again, since what the set can do changed.
    /// </summary>
    private void OnSelectionChanged()
    {
        if (!_isOpen)
        {
            return;
        }

        RefreshRowStates();
        ShowBrowserTitle();
        if (_isSelecting)
        {
            return;
        }

        if (FocusedRecord is { } focused && !ReferenceEquals(focused, _shownRecord))
        {
            Show(focused);
        }
        else if (FocusedRecord is { } same)
        {
            RebuildCommandBar(same);
        }
    }

    private void RefreshRowStates()
    {
        foreach (var (rowRecord, row) in _rows)
        {
            RecordRow.SetSelected(row, _selection.IsSelected(rowRecord), ReferenceEquals(rowRecord, _selection.Focused));
        }
    }

    /// <summary>Shows record -- the focus -- in the preview, details, inspector, Used By and Uses and the command bar; pins or unpins its row as the list holds it.</summary>
    private void Show(TRecord record)
    {
        _shownRecord = record;
        if (_isOpen && !ReferenceEquals(record, _pinnedRecord) && (_pinnedRecord is not null || !_listedRecords.Contains(record)))
        {
            _rowsRebuildRequested = true;
        }

        RefreshRowStates();

        if (_previewWindow is { } previewWindow)
        {
            ShowInPreview(previewWindow, record, PreviewWidth);
        }

        if (_detailsWindow is { } detailsWindow)
        {
            ShowInDetails(detailsWindow, record, DetailsWidth);
        }

        ShowRelatedRecords(record);
        ShowTitles(record);
        if (_inspectorWindow is { } inspector)
        {
            ShowInInspector(inspector, record);
        }

        RebuildCommandBar(record);
        ArrangeColumns();
        OnSelected(record);
    }

    /// <summary>What names record and what it names, in the bottom panel's Used By and Uses -- after it changed, too.</summary>
    protected void ShowRelatedRecords(TRecord record) => _context.ShowRelatedRecords(UsedByOf(record), UsesOf(record));

    private void ShowTitles(TRecord record)
    {
        if (_previewWindow is { } previewWindow)
        {
            previewWindow.TitleText = PreviewTitleFor(record);
        }

        if (_detailsWindow is { } detailsWindow)
        {
            detailsWindow.TitleText = DetailsTitleFor(record);
        }
    }

    /// <summary>Places the details pane a margin right of the preview's actual right edge: a window that wraps its content can be wider than the width it was built to.</summary>
    private void ArrangeColumns()
    {
        if (_detailsWindow is { } detailsWindow)
        {
            MoveColumnTo(detailsWindow, _previewWindow is { } previewWindow ? previewWindow.RelativePosition.X + previewWindow.CurrentSize.X + Margin : DetailsPosition(_area).X);
        }
    }

    private static void MoveColumnTo(Window column, float x)
    {
        if (column.RelativePosition.X != x)
        {
            column.SetRelativePosition(new Vector2(x, column.RelativePosition.Y));
        }
    }

    private static Vector2 BrowserSize(Rectangle area) => new(BrowserWidth, area.Height - Margin * 2);

    private Vector2 ListSize() => new(_browserWindow.ContentSize.X, System.Math.Max(RowHeight, _browserWindow.ContentSize.Y - ListTop()));

    /// <summary>How far the rows over the list (search, filter and New; the chips) sit in from the browser's sides -- the list's own padding, so they line up with its rows.</summary>
    private static float ControlRowsInset => UIEngine.UI.Chrome.WindowChrome.Padding;

    /// <summary>The width the rows over the list share: the browser's, less ControlRowsInset on each side.</summary>
    private float ControlRowsWidth => _browserWindow.ContentSize.X - ControlRowsInset * 2;

    /// <summary>The New button's place: the right end of the control rows.</summary>
    private Vector2 NewRecordButtonPosition() => new(ControlRowsInset + ControlRowsWidth - NewRecordButtonWidth, 0);

    /// <summary>The search box's size: the control rows' width, less the filter button (against it) and the New button (a gap before it), when the tab has them.</summary>
    private Vector2 SearchBoxSize() => new(ControlRowsWidth - NewRecordButtonSpace - FilterButtonSpace, SearchBoxHeight);

    /// <summary>The filter button's place: at the search box's right end, left of the New button.</summary>
    private Vector2 FilterButtonPosition() => new(ControlRowsInset + ControlRowsWidth - NewRecordButtonSpace - _filterButtonWidth, 0);

    private float NewRecordButtonSpace => NewRecordLabel is null ? 0f : NewRecordButtonWidth + SearchGap;

    /// <summary>The filter button's share of the search row: its width, with no gap, so it sits against the search box.</summary>
    private float FilterButtonSpace => _filter is null ? 0f : _filterButtonWidth;

    private Vector2 PreviewPosition(Rectangle area) =>
        HasInspector
            ? new Vector2(area.X + Margin * 3 + BrowserWidth + InspectorWidth(area), area.Y + Margin)
            : new Vector2(area.X + Margin * 2 + BrowserWidth, area.Y + Margin);

    private Vector2 PreviewMaximumSize(Rectangle area) => new(PreviewWidth, area.Height - Margin * 2);

    private Vector2 DetailsPosition(Rectangle area) => PreviewPosition(area) + new Vector2(HasPreview ? PreviewWidth + Margin : 0, 0);

    /// <summary>The room the preview column takes beside the inspector: its width and the margin before it; none without a preview.</summary>
    private float PreviewSpace => HasPreview ? PreviewWidth + Margin : 0f;

    private Vector2 DetailsMaximumSize(Rectangle area) => new(DetailsWidth, area.Height - Margin * 2);
}
