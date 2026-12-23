using Presentation.UI;
using Presentation.UI.Details;
using SpriteFormat;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>A sheet's details: its name, the whole sheet cut by its grid (SpriteSheetView), and the lines it compares by -- cell size, grid, and how many sprites draw from it.</summary>
public sealed class SheetDetailsContent(ElementServices services, SpriteCellDrawer drawer, Func<Guid, int> spritesDrawingFrom, Func<SpriteSheetRecord, float> gameScaleOf, EffectTextNames names)
    : IDetailsContent
{
    public const string StatsHeading = "Sheet";
    public const string PathKey = "sheet:path";
    public const string CellSizeKey = "sheet:cell";
    public const string GridKey = "sheet:grid";
    public const string SpritesKey = "sheet:sprites";

    private const float SheetViewHeight = 520f;
    private const string IconGlyph = "#";

    private readonly ActivatableDetailsSections _sections = new(services.ElementPoolService, services.FontService, names);

    private SpriteSheetRecord? _sheet;

    public void Configure(SpriteSheetRecord sheet) => _sheet = sheet;

    public void Refresh()
    {
    }

    public bool HasChanged() => false;

    public IReadOnlyList<ItemComparisonStat> ComparisonStats(DetailsMode mode) => StatsOf(_sheet!);

    public void Build(DetailsSection section, Window host, float width, in DetailsColumn column)
    {
        var sheet = _sheet!;
        switch (section)
        {
            case DetailsSection.Header:
                _sections.BuildNameRowWithButtons(host, null, IconGlyph, WindowPalette.BodyTextColor, Path.GetFileName(sheet.Path), width, column.HeaderButtons);
                DetailsPreviewRow.Build<SpriteSheetView>(services.ElementPoolService, host, width, SheetViewHeight, view =>
                {
                    view.Configure(drawer);
                    view.Show(null, sheet, null, gameScaleOf(sheet));
                });
                break;
            case DetailsSection.Effects:
                _sections.BuildStatSection(host, width, StatsHeading, StatsOf(sheet), column.LineStyle);
                break;
        }
    }

    /// <summary>The lines a sheet compares by: its path (no better or worse), its cell size, its grid of whole cells, and how many sprites draw from it.</summary>
    public IReadOnlyList<ItemComparisonStat> StatsOf(SpriteSheetRecord sheet)
    {
        var texture = drawer.TextureOf(sheet);
        var users = spritesDrawingFrom(sheet.Id);
        return
        [
            new(PathKey, $"Path: {sheet.Path}", null, true),
            new(CellSizeKey, CellSizeText(sheet), null, true),
            new(GridKey, texture is null
                ? "Grid: the file isn't in the spritesheets folder"
                : $"Grid: {sheet.ColumnsAcross(texture.Width)} columns x {sheet.RowsDown(texture.Height)} rows ({texture.Width} x {texture.Height} pixels)", null, true),
            new(SpritesKey, $"Sprites drawing from it: {users}", users, true),
        ];
    }

    /// <summary>"Cell: 16 x 16 pixels", then the margin and the spacing when either isn't none.</summary>
    private static string CellSizeText(SpriteSheetRecord sheet)
    {
        var text = $"Cell: {sheet.CellWidth} x {sheet.CellHeight} pixels";
        if (sheet.MarginX != 0 || sheet.MarginY != 0)
        {
            text += $", margin {sheet.MarginX} x {sheet.MarginY}";
        }

        if (sheet.SpacingX != 0 || sheet.SpacingY != 0)
        {
            text += $", spacing {sheet.SpacingX} x {sheet.SpacingY}";
        }

        return text;
    }
}
