using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using Workshop.Palettes;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>
/// The Sprites tab's sheet: a toolbar -- the sheet shown, chosen from every sheet held, the span a click places and the shade
/// behind the sheet, with the sheet's cell size -- over the sheet, cut by its grid, the sprite's cells on it marked and the
/// selected one in its own colour (SpriteSheetView).
/// </summary>
/// <remarks>
/// The wheel zooms and a right-drag pans. A click on a marked cell selects it (cellChosen); a click elsewhere, or with Shift,
/// places a cell the span's size from there, and a drag places exactly the cells dragged over (placed) -- into the selected
/// cell's part: a new option, or the selected slot of a linked set. The sheet shown and the span are kept per sprite while
/// the IDE runs; a sprite's sheet starts as its selected cell's, and follows the selection when it moves to another sheet.
/// </remarks>
public sealed class SpriteSheetWindow(ElementServices services, SpriteCellDrawer drawer)
    : Window(services)
{
    private const float ToolbarHeight = 26f;
    private const float HintHeight = 20f;
    private const float SheetViewHeight = 620f;
    private const float Gap = 6f;
    private const float SpanFieldWidth = 44f;
    private const float ShadeChoiceWidth = 90f;
    private const float SpanLabelWidth = 40f;
    private const float TimesLabelWidth = 12f;

    private readonly Dictionary<Guid, Guid> _sheetIdBySprite = [];
    private readonly Dictionary<Guid, (int Columns, int Rows)> _spanBySprite = [];
    private int _shadeIndex;

    private SpriteManifestEntry? _entry;
    private SpriteEntryView? _view;
    private SpriteCellSelection? _selected;
    private Action<SpriteCellSelection>? _cellChosen;
    private Action<SpriteManifestCell>? _placed;
    private Action<string>? _refused;
    private bool _configured;
    private float _contentWidth;
    private float _builtWidth = -1f;
    private bool _childrenReady;
    private SpriteSheetView? _sheetView;
    private DropdownField? _sheetChoice;
    private NumericField? _spanColumnsField;
    private NumericField? _spanRowsField;
    private TextWindow? _cellSizeLabel;
    private IReadOnlyList<SpriteSheetRecord> _sheetChoices = [];

    /// <summary>The sheets the shown sprite draws from, in the order its cells name them; empty before Configure.</summary>
    public IReadOnlyList<SpriteSheetRecord> Sheets => _view?.Sheets ?? [];

    /// <summary>The sheet shown; null when none is held.</summary>
    public SpriteSheetRecord? ShownSheet => _entry is { } entry ? SheetShownFor(entry.Id) : null;

    /// <summary>The span a click places for the shown sprite: what was last set for it, else its selected part's span.</summary>
    public (int Columns, int Rows) Span => _entry is { } entry ? SpanFor(entry.Id) : (1, 1);

    /// <summary>Shows entry's sheet with its cells marked, every row built to contentWidth -- safe before the first Initialize and after.</summary>
    /// <param name="cellChosen">Called with the cell a click on the sheet chose.</param>
    /// <param name="placed">Called with the cell a click or drag on the sheet places.</param>
    /// <param name="refused">Called with why a click placed nothing (its span runs off the sheet).</param>
    public void Configure(SpriteManifestEntry entry, float contentWidth, SpriteCellSelection? selected = null, Action<SpriteCellSelection>? cellChosen = null, Action<SpriteManifestCell>? placed = null, Action<string>? refused = null)
    {
        var previousSelected = _entry?.Id == entry.Id ? _selected : null;
        _entry = entry;
        _view = SpriteEntryView.Of(entry, drawer.Sheets, drawer.SheetExists, drawer.PlacementRules);
        _selected = SpriteCellSelection.Resolve(_view, selected);
        _cellChosen = cellChosen;
        _placed = placed;
        _refused = refused;
        if (_selected != previousSelected && _selected?.CellIn(_view) is { } selectedCell && drawer.Sheets.SheetOf(selectedCell) is { } selectedSheet)
        {
            _sheetIdBySprite[entry.Id] = selectedSheet.Id;
        }

        _configured = true;
        _contentWidth = contentWidth;
        if (_childrenReady)
        {
            Refresh();
        }
    }

    /// <summary>Starts it as new each time the pool hands it out: its rows were closed with it, so nothing built before is kept.</summary>
    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);
        _childrenReady = false;
        _configured = false;
        _builtWidth = -1f;
        _sheetView = null;
        _sheetChoice = null;
        _spanColumnsField = null;
        _spanRowsField = null;
        _cellSizeLabel = null;
        _sheetChoices = [];
        _entry = null;
        _view = null;
        _selected = null;
    }

    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();
        _childrenReady = true;
        Refresh();
    }

    private void Refresh()
    {
        if (!_configured || _entry is not { } entry)
        {
            return;
        }

        if (_builtWidth != _contentWidth || _sheetView is null)
        {
            Build();
        }

        var sheets = drawer.Sheets.All.OrderBy(static sheet => sheet.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
        var shown = SheetShownFor(entry.Id);
        _sheetChoices = sheets;
        _sheetChoice!.SetOptions([.. sheets.Select(static sheet => sheet.DisplayName)], shown is null ? -1 : sheets.IndexOf(shown));

        _sheetChoice!.TooltipText = shown is null ? "No sheet is registered: add one on the Sheets tab." : $"The sheet shown, to place cells from: {shown.Path}";
        var span = SpanFor(entry.Id);
        _spanColumnsField!.SetValue(span.Columns);
        _spanRowsField!.SetValue(span.Rows);
        _cellSizeLabel!.UpdateText(shown is null ? "" : $"Cells {shown.CellWidth} x {shown.CellHeight} px. Click a marked cell to select it; click elsewhere (or Shift+click) to place {SpanText(span)}, or drag to place what you drag over.");
        _sheetView!.SetContentColor(SpritesTabPalette.SheetShades[_shadeIndex].Color);
        _sheetView.Show(_view, shown, _selected, shown is null ? 1f : SpriteGameScale.Of([entry], shown, drawer.GameTileWidth));
    }

    private void Build()
    {
        ElementPoolService.CloseAllChildren(this);
        _builtWidth = _contentWidth;
        _sheetChoices = [];
        var width = _contentWidth - ContentPadding.X * 2;
        var toolbar = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, ToolbarHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false },
        });
        AddChild(toolbar);

        var sheetChoiceWidth = Math.Max(120f, width - SpanLabelWidth - SpanFieldWidth * 2 - TimesLabelWidth - ShadeChoiceWidth - Gap * 4);
        var x = 0f;
        _sheetChoice = ElementPoolService.CreateElement<DropdownField>(toolbar, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, 0f), Size = new Vector2(sheetChoiceWidth, ToolbarHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
        });
        _sheetChoice.SelectionChanged += OnSheetChosen;
        toolbar.AddChild(_sheetChoice);
        x += sheetChoiceWidth + Gap;

        AddToolbarLabel(toolbar, ref x, SpanLabelWidth, "Span", "How many grid cells wide and tall a click places. A drag places exactly what it covers.");
        _spanColumnsField = AddSpanField(toolbar, ref x, "Columns a click places");
        AddToolbarLabel(toolbar, ref x, TimesLabelWidth, "x", null);
        _spanRowsField = AddSpanField(toolbar, ref x, "Rows a click places");
        _spanColumnsField.ValueChanged += value => SetSpan(columns: (int)value, rows: null);
        _spanRowsField.ValueChanged += value => SetSpan(columns: null, rows: (int)value);

        var shadeChoice = ElementPoolService.CreateElement<DropdownField>(toolbar, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, 0f), Size = new Vector2(ShadeChoiceWidth, ToolbarHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
        });
        shadeChoice.SetOptions([.. SpritesTabPalette.SheetShades.Select(static shade => shade.Name)], _shadeIndex);
        shadeChoice.TooltipText = "The shade behind the sheet: dark art reads on a light one.";
        shadeChoice.SelectionChanged += index =>
        {
            _shadeIndex = Math.Clamp(index, 0, SpritesTabPalette.SheetShades.Count - 1);
            _sheetView?.SetContentColor(SpritesTabPalette.SheetShades[_shadeIndex].Color);
        };
        toolbar.AddChild(shadeChoice);

        _cellSizeLabel = ElementPoolService.CreateElement<TextWindow>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, HintHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Text = new TextOptions { TextColor = WindowPalette.DimmedLabelTextColor },
        });
        _cellSizeLabel.SingleLine = true;
        AddChild(_cellSizeLabel);

        var sheetView = ElementPoolService.CreateElement<SpriteSheetView>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, SheetViewHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false },
        });
        sheetView.Configure(drawer);
        sheetView.CellClicked += cell => _cellChosen?.Invoke(cell);
        sheetView.PlaceRequested += OnPlaceRequested;
        AddChild(sheetView);
        _sheetView = sheetView;
    }

    private void AddToolbarLabel(Window toolbar, ref float x, float width, string text, string? tooltip)
    {
        var label = ElementPoolService.CreateElement<TextWindow>(toolbar, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, 3f), Size = new Vector2(width, ToolbarHeight - 3f), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Text = new TextOptions { Text = text, TextColor = WindowPalette.ControlLabelTextColor },
        });
        label.TooltipText = tooltip;
        toolbar.AddChild(label);
        x += width;
    }

    private NumericField AddSpanField(Window toolbar, ref float x, string tooltip)
    {
        var field = ElementPoolService.CreateElement<NumericField>(toolbar, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, 0f), Size = new Vector2(SpanFieldWidth, ToolbarHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.BodyTextColor },
        });
        field.Configure(1, 1, 16);
        field.TooltipText = tooltip;
        toolbar.AddChild(field);
        x += SpanFieldWidth + Gap;
        return field;
    }

    private void OnSheetChosen(int index)
    {
        if (_entry is not { } entry || index < 0 || index >= _sheetChoices.Count)
        {
            return;
        }

        _sheetIdBySprite[entry.Id] = _sheetChoices[index].Id;
        Refresh();
    }

    private void SetSpan(int? columns, int? rows)
    {
        if (_entry is not { } entry)
        {
            return;
        }

        var span = SpanFor(entry.Id);
        _spanBySprite[entry.Id] = (Math.Max(1, columns ?? span.Columns), Math.Max(1, rows ?? span.Rows));
        Refresh();
    }

    private void OnPlaceRequested((int Column, int Row) start, (int Column, int Row) end)
    {
        if (_entry is not { } entry || SheetShownFor(entry.Id) is not { } sheet || drawer.TextureOf(sheet) is not { } texture)
        {
            return;
        }

        var span = SpanFor(entry.Id);
        if (SpritePartEdits.CellBetween(sheet, (texture.Width, texture.Height), start, end, span) is { } cell)
        {
            _placed?.Invoke(cell);
            return;
        }

        _refused?.Invoke($"A {span.Columns} x {span.Rows} span from that cell runs off the sheet.");
    }

    /// <summary>The sheet shown for sprite id: the one chosen for it, else its selected cell's, else its first, else the first held.</summary>
    private SpriteSheetRecord? SheetShownFor(Guid id)
    {
        if (_sheetIdBySprite.TryGetValue(id, out var chosen) && drawer.Sheets.TryGet(chosen, out var chosenSheet))
        {
            return chosenSheet;
        }

        if (_view is { } view && _selected?.CellIn(view) is { } cell && drawer.Sheets.SheetOf(cell) is { } selectedSheet)
        {
            return selectedSheet;
        }

        return Sheets.Count > 0 ? Sheets[0] : drawer.Sheets.All.OrderBy(static sheet => sheet.DisplayName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    private (int Columns, int Rows) SpanFor(Guid id)
    {
        if (_spanBySprite.TryGetValue(id, out var span))
        {
            return span;
        }

        return _view is { } view && view.Parts.Count > 0 ? view.Parts[Math.Clamp(_selected?.PartIndex ?? 0, 0, view.Parts.Count - 1)].Span : (1, 1);
    }

    private static string SpanText((int Columns, int Rows) span) => span is (1, 1) ? "one grid cell" : $"a {span.Columns} x {span.Rows} span";
}
