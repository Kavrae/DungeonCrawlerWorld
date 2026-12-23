using System.Text.Json;
using Engine.Content;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.UI;
using Workshop.Editing;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>The Sheets tab's inspector over the game's: under a sheet's fields, the sheet itself cut by its grid as the fields have it now (SpriteSheetView).</summary>
/// <remarks>Drawn again after every edit, so a change to the cell size shows at once. The wheel zooms and a right-drag pans, as on the Sprites tab.</remarks>
/// <param name="gameScaleOf">The scale the game draws a sheet's sprites at (SpriteGameScale), which the sheet opens at.</param>
public sealed class SheetInspectorSource(IContentInspectorSource inner, ElementPoolService elementPool, SpriteCellDrawer drawer, Func<SpriteSheetRecord, float> gameScaleOf)
    : DelegatingContentInspectorSource(inner)
{
    /// <summary>The heading over the sheet.</summary>
    public const string SheetTitle = "Sheet";

    private const float SheetViewHeight = 600f;

    public override ContentInspectorDecoration? DecorationFor(ContentSchema schema) =>
        schema.TypeName == nameof(SpriteSheetRecord)
            ? new ContentInspectorDecoration(SheetTitle, null, SheetViewHeight, FillSheet) { AfterFields = true }
            : base.DecorationFor(schema);

    private void FillSheet(Window host, JsonElement json, float width)
    {
        if (SheetOf(json) is not { } sheet)
        {
            return;
        }

        var view = elementPool.CreateElement<SpriteSheetView>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(width, SheetViewHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserFocus = false },
        });
        view.Configure(drawer);
        host.AddChild(view);
        view.Show(null, sheet, null, gameScaleOf(sheet));
    }

    /// <summary>The sheet json holds as it is now, its cell size left out read as the default; null without a path.</summary>
    private static SpriteSheetRecord? SheetOf(JsonElement json)
    {
        if (!json.TryGetProperty(SpriteContentCodecs.SheetPathKey, out var path) || path.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var cellWidth = json.TryGetProperty(SpriteContentCodecs.CellWidthKey, out var width) && width.TryGetInt32(out var parsedWidth) && parsedWidth > 0 ? parsedWidth : SpriteSheetRecord.DefaultCellPixels;
        var cellHeight = json.TryGetProperty(SpriteContentCodecs.CellHeightKey, out var height) && height.TryGetInt32(out var parsedHeight) && parsedHeight > 0 ? parsedHeight : SpriteSheetRecord.DefaultCellPixels;
        var id = json.TryGetProperty(ContentTable.IdKey, out var idJson) && idJson.ValueKind == JsonValueKind.String && ContentGuid.TryParse(idJson.GetString()!, out var parsedId) ? parsedId : Guid.Empty;
        return new SpriteSheetRecord(path.GetString()!, cellWidth, cellHeight) { Id = id, MarginX = PixelsOf(json, SpriteContentCodecs.MarginXKey), MarginY = PixelsOf(json, SpriteContentCodecs.MarginYKey), SpacingX = PixelsOf(json, SpriteContentCodecs.SpacingXKey), SpacingY = PixelsOf(json, SpriteContentCodecs.SpacingYKey), Smooth = json.TryGetProperty(SpriteContentCodecs.SmoothKey, out var smooth) && smooth.ValueKind == JsonValueKind.True };
    }

    private static int PixelsOf(JsonElement json, string key) =>
        json.TryGetProperty(key, out var pixels) && pixels.TryGetInt32(out var parsedPixels) && parsedPixels > 0 ? parsedPixels : 0;
}
