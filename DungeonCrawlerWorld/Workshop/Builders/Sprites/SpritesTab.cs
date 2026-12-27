using System.Text.Json.Nodes;
using Builders.Browsing;
using Builders.Editing;
using Engine.Content;
using Engine.Text;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Details;
using SpriteFormat;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Fields;
using UIEngine.UI.Filtering;
using Workshop.Editing;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>The Sprites tab: every sprite of the Sprites table, options, linked sets and walls apart, edited in the inspector, shown in Sprite Details, and its sheet with its cells marked (ContentEditingTab).</summary>
/// <remarks>
/// <para>
/// A row shows the sprite itself, as the Workshop draws it now: held edits included (HeldSprites). The sheet is the tab's
/// details pane (SpriteSheetWindow), right of Sprite Details. Both are about one cell, the selected cell, whose fields
/// the inspector shows under its picker (SpriteInspectorSource): chosen there, by Sprite Details' arrows or a click on a piece
/// in its previews, or by a click on it on the sheet, and kept per sprite while the IDE runs. Sprites are presentation content: no trial build decodes them,
/// so a record breaking a rule the game loads sprites by is an error at its field (SpriteRecordProblems.ChecksOf), which
/// keeps it in Drafts with its reason, as the trial build keeps a failing item.
/// </para>
/// <para>
/// Disabling a sprite asks between a replacement and none (whatever names it then draws its glyph); Cascade is never
/// offered, since a missing sprite fails nothing.
/// </para>
/// </remarks>
public sealed class SpritesTab(ContentEditingTable<SpriteManifestEntry> table, ContentEditing editing, IContentInspectorSource inspectorSource, ElementPoolService elementPool, SpriteCellDrawer drawer)
    : ContentEditingTab<SpriteManifestEntry, SpriteDetailsWindow>(table, editing, inspectorSource, elementPool), ISpriteCellPicking
{
    public const string TabTitle = "Sprites";

    private const float SpritePreviewWidth = 380f;
    private const float SheetWidth = 480f;

    private static readonly IReadOnlyList<string> KindsInOrder = [SpriteDetailsContent.KindText(SpriteEntryKind.Options), SpriteDetailsContent.KindText(SpriteEntryKind.LinkedSet), SpriteDetailsContent.KindText(SpriteEntryKind.Wall)];

    private readonly Dictionary<Guid, SpriteCellSelection> _selectedCells = [];

    public override string Title => TabTitle;

    protected override string SearchGhostText => "Search sprites";

    protected override string PreviewTitle => "Sprite Details";

    protected override string DisableTooltip => "Keep it whole in master but never load it -- asking first what to do about whatever names it.\nWhat names it draws the sprite that replaces it, or its own glyph if nothing does.";

    protected override string DetailsTitle => "Sheet";

    protected override float PreviewWidth => SpritePreviewWidth;

    protected override float DetailsWidth => SheetWidth;

    protected override string SingularName => NewRecords.SingularName;

    protected override string NameKey => NewRecords.NameKey;

    /// <summary>A new sprite: a name and no cells, options -- kept in Drafts until it holds a cell (SpriteRecordProblems.ChecksOf).</summary>
    public static ContentNewRecords NewRecords { get; } = new("sprite", SpriteContentCodecs.NameKey, static name => new JsonObject { [SpriteContentCodecs.NameKey] = name });

    protected override bool HasFolders => true;

    protected override IReadOnlyList<RecordBrowserSection<SpriteManifestEntry>> SectionsOf(IEnumerable<SpriteManifestEntry> definitions, string search) =>
        RecordBrowserSections.WithoutHeadings(definitions, static entry => entry.Name, search, Workspace.Session.Catalogs.GameplayTags);

    /// <summary>Kind (options, linked set, wall), any of; a record with warnings is a Show only choice, as on every tab.</summary>
    protected override IReadOnlyList<ListFilterGroup<ContentRecordDocument<SpriteManifestEntry>>> TableFilterGroups =>
    [
        RecordFilterGroups.OneOf<ContentRecordDocument<SpriteManifestEntry>>("kind", "Kind", KindsInOrder, static document => SpriteDetailsContent.KindText(SpritePartEdits.KindOf(document.LastGood))),
    ];

    protected override RecordRowAppearance LookOf(SpriteManifestEntry entry) => new(entry.Name, entry.Id, "?", WindowPalette.BodyTextColor) { Detail = entry.Sizes.Count switch { 0 => null, 1 => "1 size", var count => $"{count} sizes" } };

    protected override void ShowDefinition(SpriteDetailsWindow preview, SpriteManifestEntry entry, float contentWidth) =>
        preview.Configure(entry, contentWidth, SelectedCellOf(entry.Id), cell => ChooseCell(entry.Id, cell), (partIndex, x, y) => Edit(entry.Id, current => SpritePartEdits.SetPivot(current, partIndex, x, y)));

    /// <summary>Sprite Details' content for entry, for a column of Compare Previews.</summary>
    protected override IDetailsContent DetailsContentOf(SpriteManifestEntry entry)
    {
        var content = new SpriteDetailsContent(ElementServices, drawer, EffectTextNames.Of(Workspace.Session.Catalogs));
        content.Configure(entry, SelectedCellOf(entry.Id));
        return content;
    }

    protected override bool HasDetails => true;

    protected override Window? CreateDetailsWindow(ElementPoolService elementPool, ElementOptions options) =>
        elementPool.CreateElement<SpriteSheetWindow>(null, options);

    protected override void ShowInDetails(Window details, ContentRecordDocument<SpriteManifestEntry> document, float contentWidth)
    {
        var id = document.Id;
        ((SpriteSheetWindow)details).Configure(document.LastGood, contentWidth, SelectedCellOf(id), cell => ChooseCell(id, cell),
            cell => Edit(id, entry => PlaceAtShownSelection(entry, SelectedCellOf(id), cell)),
            reason => Context.Status.Show(reason));
    }

    /// <summary>Places cell into the cell every window shows selected -- selected resolved against entry, its first cell when none was chosen -- so a placement lands where the highlight is.</summary>
    private SpriteEditResult PlaceAtShownSelection(SpriteManifestEntry entry, SpriteCellSelection? selected, SpriteManifestCell cell)
    {
        var shown = SpriteCellSelection.Resolve(SpriteEntryView.Of(entry, drawer.Sheets, drawer.SheetExists, drawer.PlacementRules), selected);
        return shown is { IsSize: true } size
            ? SpritePartEdits.PlaceSize(entry, size.CellIndex, cell, drawer.Sheets)
            : SpritePartEdits.Place(entry, shown?.PartIndex ?? 0, shown, cell);
    }

    /// <summary>
    /// Runs edit on sprite id as its record reads now, writes what it makes back through the codec -- keeping the record's
    /// disabled envelope -- and applies it as one undo step, then selects the cell it names; a refusal, or a record that doesn't
    /// decode, goes to the status line, and the inspector is shown again as the record stands (a Kind picked but refused).
    /// </summary>
    public void Edit(Guid id, Func<SpriteManifestEntry, SpriteEditResult> edit)
    {
        if (Table.Find(id) is not { } document)
        {
            return;
        }

        var result = ApplyEdit(Table, Workspace.Types, document, edit);
        if (result.IsRefused)
        {
            Context.Status.Show(result.Description);
            if (SelectedRecord?.Id == id)
            {
                RebuildInspector();
            }

            return;
        }

        if (result.Selects is { } selects)
        {
            _selectedCells[id] = selects;
        }

        if (SelectedRecord?.Id == id)
        {
            RefreshPreviewAndDetails();
            RebuildInspector();
        }
    }

    /// <summary>Runs edit on document's sprite as its record reads now and applies what it makes to table as one undo step, written through the codec with the record's disabled envelope kept; returns the result, refused when edit refuses or the record doesn't decode.</summary>
    public static SpriteEditResult ApplyEdit(ContentEditingTable<SpriteManifestEntry> table, ContentTypeRegistry types, ContentRecordDocument<SpriteManifestEntry> document, Func<SpriteManifestEntry, SpriteEditResult> edit)
    {
        if (table.Decode(document.Record.Json, out var failure) is not { } current)
        {
            return SpriteEditResult.Refused($"The sprite doesn't read as it stands ({failure}); fix its fields first.");
        }

        var result = edit(current with { Id = document.Id });
        if (result.Entry is not { } changed)
        {
            return result;
        }

        var json = JsonNode.Parse(ContentTable.WriteLine(changed with { Id = document.Id }, types))!.AsObject();
        foreach (var key in (string[])[ContentTable.DisabledKey, ContentTable.ReplacementKey])
        {
            if (document.Record.Root[key] is { } envelope)
            {
                json[key] = envelope.DeepClone();
            }
        }

        var written = json.ToJsonString();
        table.Apply(document, new ContentInspectorEdit(result.Description, record => record.Restore(written), null, ChangesShape: true));
        return result;
    }

    public bool CanQuarterTurn(SpriteManifestCell cell) => drawer.Sheets.SheetOf(cell) is { } sheet && cell.CanQuarterTurnOn(sheet);

    /// <summary>Asks how part partIndex of sprite id fills its empty slots -- mirrored left-right (on by default), top-bottom, turned, where its layout joins that way -- then fills them as one step.</summary>
    public void OpenFillEmpty(Guid id, int partIndex)
    {
        if (ViewOf(id) is not { } view || partIndex >= view.Parts.Count || view.Parts[partIndex].Layout is not { } layout)
        {
            return;
        }

        var choices = new List<(string Label, bool Offered, bool On)>
        {
            ("Mirror left-right", true, true),
            ("Mirror top-bottom", layout.MirrorTopBottom is not null, false),
            ("Turn by quarters", layout.TurnClockwise is not null, false),
        };
        var chosen = choices.Select(static choice => choice.On).ToArray();
        ShowSpriteDialog($"Fill empty slots of the {view.Parts[partIndex].Label.ToLowerInvariant()}",
            "Fills every empty slot from a filled one, flipped or turned to join the right sides. Filled slots are left alone. Top-down art is usually lit from above, which a left-right mirror keeps and a turn doesn't.",
            "Fill", body =>
            {
                for (var index = 0; index < choices.Count; index++)
                {
                    if (choices[index].Offered)
                    {
                        var captured = index;
                        AddDialogRow(body, new FieldEditorDescription(choices[index].Label, FieldValueKind.Boolean) { IsSet = true }, FieldValue.OfBoolean(chosen[index]), value => chosen[captured] = value.Boolean);
                    }
                }
            },
            () => Edit(id, entry => SpritePartEdits.FillEmpty(entry, partIndex, chosen[0], chosen[1] && choices[1].Offered, chosen[2] && choices[2].Offered, CanQuarterTurn)));
    }

    /// <summary>Asks which slots of its variant set the piece in cell is copied into, and how -- as it is, turned or mirrored, the turns only for a square piece in a layout that turns -- then copies it as one step.</summary>
    public void OpenCopyTo(Guid id, SpriteCellSelection cell)
    {
        if (ViewOf(id) is not { } view || cell.PartIndex >= view.Parts.Count || view.Parts[cell.PartIndex].Layout is not { } layout || cell.CellIn(view) is not { } piece)
        {
            return;
        }

        var setStart = cell.CellIndex / layout.SlotCount * layout.SlotCount;
        var cells = view.Parts[cell.PartIndex].Part.Cells;
        var targets = Enumerable.Range(0, layout.SlotCount).Where(mask => setStart + mask != cell.CellIndex).ToList();
        var turns = Enum.GetValues<SpriteCellTurn>()
            .Where(turn => (!SpritePartEdits.IsQuarterTurn(turn) || CanQuarterTurn(piece) && layout.TurnClockwise is not null)
                && (turn is not (SpriteCellTurn.TurnClockwise or SpriteCellTurn.Turn180 or SpriteCellTurn.TurnAnticlockwise or SpriteCellTurn.MirrorTopBottom) || layout.MirrorTopBottom is not null))
            .ToList();
        IReadOnlyList<int> chosenTargets = [];
        var chosenTurn = 0;
        ShowSpriteDialog($"Copy the {layout.Describe(cell.CellIndex % layout.SlotCount)} piece to...",
            "Copies the piece into the slots chosen, in its own variant set, for combinations of sides the art has no piece for. A filled slot chosen is replaced.",
            "Copy", body =>
            {
                AddDialogRow(body, new FieldEditorDescription("Copy as", FieldValueKind.Choice) { Choices = [.. turns.Select(static turn => (FormattedText)SpritePartEdits.TextOf(turn))], IsSet = true }, FieldValue.OfChoice(0), value => chosenTurn = Math.Max(0, value.ChoiceIndex));
                AddDialogRow(body, new FieldEditorDescription("Into slots", FieldValueKind.MultiChoice)
                {
                    Choices = [.. targets.Select(mask => (FormattedText)(setStart + mask < cells.Count && cells[setStart + mask] is not null ? $"{layout.Describe(mask)} (filled)" : layout.Describe(mask)))],
                    IsSet = true,
                }, FieldValue.OfChoices([]), value => chosenTargets = value.ChoiceIndices ?? []);
            },
            () => Edit(id, entry => SpritePartEdits.CopyTo(entry, cell.PartIndex, cell.CellIndex, [.. chosenTargets.Select(index => targets[index])], turns[chosenTurn], CanQuarterTurn)));
    }

    private const float SpriteDialogWidth = 420f;

    /// <summary>A dialog titled title: message, the rows fillRows adds, then confirmLabel (running confirmed) and Cancel.</summary>
    private void ShowSpriteDialog(string title, string message, string confirmLabel, Action<Window> fillRows, Action confirmed)
    {
        var screen = Context.UiEngine.RenderService.ScreenSize;
        ModalDialog.Show(Context.UiEngine.ElementPoolService, Context.Layers, new Rectangle(0, 0, (int)screen.X, (int)screen.Y), new ModalDialogRequest(title,
        [
            new DialogButton(confirmLabel, confirmed),
            new DialogButton("Cancel", static () => { }),
        ], CancelButtonIndex: 1)
        {
            Message = message,
            BodySize = new Vector2(SpriteDialogWidth, 120f),
            FillBody = body =>
            {
                _dialogRowTop = 0f;
                fillRows(body);
            },
            DefaultButtonIndex = 0,
        });
    }

    private float _dialogRowTop;

    private void AddDialogRow(Window body, FieldEditorDescription description, FieldValue value, Action<FieldValue> committed)
    {
        var height = FieldRow.HeightOf(description);
        var size = new Vector2(SpriteDialogWidth, height);
        var row = Context.UiEngine.ElementPoolService.CreateElement<FieldRow>(body, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0f, _dialogRowTop), Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        row.Configure(description, value);
        row.Committed += committed;
        body.AddChild(row);
        _dialogRowTop += height + 4f;
    }

    protected override string DetailsTitleFor(ContentRecordDocument<SpriteManifestEntry> document) =>
        SpriteEntryView.Of(document.LastGood, drawer.Sheets, drawer.SheetExists, drawer.PlacementRules).Sheets switch
        {
            [] => DetailsTitle,
            [var only] => $"{DetailsTitle}: {only.DisplayName}",
            var sheets => $"Sheets ({sheets.Count})",
        };

    /// <summary>The cell chosen last for sprite id while the IDE runs; null before one is (the windows then show its first).</summary>
    public SpriteCellSelection? SelectedCellOf(Guid id) => _selectedCells.TryGetValue(id, out var cell) ? cell : null;

    /// <summary>The cell a path in a sprite record is inside: under a part's cells (the face's at the root, a wall's top under "top") or its sizes, the element it is in; null anywhere else.</summary>
    public static SpriteCellSelection? CellAt(ContentPath path) => path.Segments switch
    {
        [{ Key: SpriteContentCodecs.CellsKey }, { IsIndex: true } cell, ..] => new SpriteCellSelection(0, cell.Index),
        [{ Key: SpriteContentCodecs.TopKey }, { Key: SpriteContentCodecs.CellsKey }, { IsIndex: true } cell, ..] => new SpriteCellSelection(1, cell.Index),
        [{ Key: SpriteContentCodecs.SizesKey }, { IsIndex: true } size, ..] => SpriteCellSelection.OfSize(size.Index),
        _ => null,
    };

    /// <summary>Makes cell sprite id's selected cell, and shows it again in the inspector, Sprite Details and the sheet when it is the sprite shown.</summary>
    public void ChooseCell(Guid id, SpriteCellSelection cell)
    {
        if (SelectedCellOf(id) == cell)
        {
            return;
        }

        _selectedCells[id] = cell;
        if (SelectedRecord?.Id == id)
        {
            RefreshPreviewAndDetails();
            RebuildInspector();
        }
    }

    public Guid? InspectedId => SelectedRecord?.Id;

    public SpriteEntryView? ViewOf(Guid id) => Table.Find(id) is { } document ? SpriteEntryView.Of(document.LastGood, drawer.Sheets, drawer.SheetExists, drawer.PlacementRules) : null;

    /// <summary>A record standing in for one that doesn't decode: its own name when it has one as text, else "Sprite {Guid}", with no cells.</summary>
    public static string PlaceholderJsonOf(EditableContentRecord record) =>
        new JsonObject
        {
            [ContentTable.IdKey] = ContentGuid.Format(record.Id),
            [SpriteContentCodecs.NameKey] = record.Root[SpriteContentCodecs.NameKey] is JsonValue value && value.TryGetValue<string>(out var name) && name.Length > 0 ? name : $"Sprite {ContentGuid.Format(record.Id)}",
        }.ToJsonString();

    /// <summary>The factories of the tab's windows that read no session: registered once per IDE run (Sprite Details reads the session's names, so BuilderTabs swaps its factory with the session's).</summary>
    public static void RegisterElementFactories(ElementPoolService elementPool, ElementServices services, SpriteCellDrawer drawer)
    {
        elementPool.RegisterFactory(() => new SpriteSheetView(services));
        elementPool.RegisterFactory(() => new SpritePlacementPreview(services));
        elementPool.RegisterFactory(() => new SpriteLinkPreview(services));
        elementPool.RegisterFactory(() => new SpriteCellTile(services));
        elementPool.RegisterFactory(() => new SpriteSizesPreview(services));
        elementPool.RegisterFactory(() => new SpriteSheetWindow(services, drawer));
    }
}
