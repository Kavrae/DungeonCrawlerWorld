using Presentation.UI;
using Presentation.UI.Details;
using SpriteFormat;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>A sprite's details from its record alone, about its selected cell: the cell's placement and joins as the game draws them -- what it says in words is the inspector's.</summary>
/// <remarks>
/// Header is the name row, the selected cell's row ("Cell 2 of 5", its ‹ › arrows choosing the one before or after,
/// CellChosen), then the placement preview drawing that cell (SpritePlacementPreview, on FootprintTiles) and, for a linked
/// set or a wall, the link preview showing its variant set and marking its slot (SpriteLinkPreview); for a sprite with sizes,
/// the picture at each size the game draws icons at (SpriteSizesPreview). A click on a piece in
/// either preview chooses the cell it was drawn from. It has no lines to compare, so Compare Previews puts the previews
/// side by side.
/// </remarks>
public sealed class SpriteDetailsContent(ElementServices services, SpriteCellDrawer drawer, EffectTextNames names)
    : IDetailsContent
{
    public const string PreviousCellLabel = "‹";
    public const string NextCellLabel = "›";

    private const float ArrowButtonWidth = 28f;
    private const float PlacementPreviewHeight = 230f;
    private const float LinkPreviewHeight = 160f;
    private const float RoomPreviewHeight = 230f;
    private const string IconGlyph = "?";

    private readonly ActivatableDetailsSections _sections = new(services.ElementPoolService, services.FontService, names);

    private SpriteEntryView? _view;
    private SpriteCellSelection? _selected;

    /// <summary>The footprint, in tiles a side, the placement preview places the sprite on: 1 to 3.</summary>
    public int FootprintTiles { get; set; } = 1;

    /// <summary>The placement preview the last Header built, so a host can move it to another footprint without building again; null before one is built.</summary>
    public SpritePlacementPreview? PlacementPreview { get; private set; }

    /// <summary>The sprite shown.</summary>
    public SpriteEntryView View => _view!;

    /// <summary>The cell shown; null when the sprite holds none.</summary>
    public SpriteCellSelection? Selected => _selected;

    /// <summary>Called with the cell an arrow or a click on a preview chose; the host keeps the choice and shows the sprite again. Null hides the arrows and leaves the previews unclickable.</summary>
    public Action<SpriteCellSelection>? CellChosen { get; set; }

    /// <summary>Called, while IsSettingPivot, with the part and the pixel of its cell a click on the placement preview picked; null leaves pivots unpicked.</summary>
    public Action<int, int, int>? PivotPicked { get; set; }

    /// <summary>Whether a click on the placement preview sets the pivot rather than choosing a cell.</summary>
    public bool IsSettingPivot { get; set; }

    /// <summary>Shows entry about selected, or its first cell when selected names none of its cells.</summary>
    public void Configure(SpriteManifestEntry entry, SpriteCellSelection? selected = null)
    {
        _view = SpriteEntryView.Of(entry, drawer.Sheets, drawer.SheetExists, drawer.PlacementRules);
        _selected = SpriteCellSelection.Resolve(_view, selected);
    }

    public void Refresh()
    {
    }

    public bool HasChanged() => false;

    public IReadOnlyList<ItemComparisonStat> ComparisonStats(DetailsMode mode) => [];

    public void Build(DetailsSection section, Window host, float width, in DetailsColumn column)
    {
        if (section != DetailsSection.Header)
        {
            return;
        }

        var view = _view!;
        _sections.BuildNameRowWithButtons(host, view.Entry.Id, IconGlyph, WindowPalette.BodyTextColor, view.Name, width, column.HeaderButtons);
        BuildCellRow(host, width, view);
        var selected = _selected;
        var chosen = CellChosen;
        DetailsPreviewRow.Build<SpritePlacementPreview>(services.ElementPoolService, host, width, PlacementPreviewHeight, preview =>
        {
            preview.Configure(drawer);
            preview.FootprintTiles = FootprintTiles;
            preview.IsSettingPivot = IsSettingPivot;
            if (PivotPicked is { } pivotPicked)
            {
                preview.PivotPicked += pivotPicked;
            }

            preview.Show(view, selected);
            if (chosen is not null)
            {
                preview.CellClicked += chosen;
            }

            PlacementPreview = preview;
        });
        if (view.Entry.Sizes.Count > 0)
        {
            var sizes = SpriteSizesPreview.SizesOf(view.Entry, drawer.Sheets, GameIcons.DrawnPixels);
            DetailsPreviewRow.Build<SpriteSizesPreview>(services.ElementPoolService, host, width, SpriteSizesPreview.HeightOf(sizes, width, GameIcons.Backgrounds.Count), preview =>
            {
                preview.Configure(drawer, GameIcons.Backgrounds);
                preview.Show(view.Entry, sizes);
            });
        }

        if (view.Kind != SpriteEntryKind.Options)
        {
            DetailsPreviewRow.Build<SpriteLinkPreview>(services.ElementPoolService, host, width, SpriteLinkPreview.ShowsARoom(view) ? RoomPreviewHeight : LinkPreviewHeight, preview =>
            {
                preview.Configure(drawer);
                preview.Show(view, selected);
                if (chosen is not null)
                {
                    preview.CellClicked += chosen;
                }
            });
        }
    }

    /// <summary>The selected cell's row: where it is among the sprite's cells, and the arrows -- one size -- to the one before and after when the host takes a choice and there is more than one.</summary>
    private void BuildCellRow(Window host, float width, SpriteEntryView view)
    {
        if (_selected is not { } selected)
        {
            _sections.BuildButtonRow(host, width, "No cells yet", []);
            return;
        }

        IReadOnlyList<(string Label, Action OnClicked)> arrows = CellChosen is { } chosen && SpriteCellSelection.AllOf(view).Count > 1
            ? [(PreviousCellLabel, () => chosen(SpriteCellSelection.Step(view, selected, -1)!.Value)), (NextCellLabel, () => chosen(SpriteCellSelection.Step(view, selected, 1)!.Value))]
            : [];
        _sections.BuildButtonRow(host, width, selected.Describe(view), arrows, ArrowButtonWidth);
    }

    public static string KindText(SpriteEntryKind kind) => kind switch
    {
        SpriteEntryKind.Wall => "Wall",
        SpriteEntryKind.LinkedSet => "Linked set",
        _ => "Options",
    };
}
