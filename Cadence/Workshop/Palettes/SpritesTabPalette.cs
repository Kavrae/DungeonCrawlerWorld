using Microsoft.Xna.Framework;

namespace Workshop.Palettes;

/// <summary>What the Sprites tab draws around the sprites it shows -- backgrounds, grids, outlines, marks -- each named from WorkshopColors.</summary>
public static class SpritesTabPalette
{
    /// <summary>Behind a sheet and a placement preview.</summary>
    public static Color ViewBackground => WorkshopColors.Canvas;

    /// <summary>The shades a sheet may be shown on, by name: dark art reads on a light one, light art on a dark one.</summary>
    public static IReadOnlyList<(string Name, Color Color)> SheetShades =>
    [
        ("Dark", WorkshopColors.Canvas),
        ("Grey", WorkshopColors.DisabledText),
        ("Light", WorkshopColors.Text),
        ("Black", WorkshopColors.Black),
    ];

    /// <summary>The outline of what releasing the press on a sheet would place.</summary>
    public static Color PendingPlacement => WorkshopColors.Success;

    /// <summary>The cell grid over a sheet.</summary>
    public static Color SheetGrid => WorkshopColors.White * 0.15f;

    /// <summary>The outlines of the selected entry's cells on its sheet, one colour per part, in turn.</summary>
    public static Color[] PartOutlines => [WorkshopColors.Accent, WorkshopColors.Information];

    /// <summary>The outlines of the selected entry's sizes on their sheets.</summary>
    public static Color SizeOutline => WorkshopColors.Success;

    /// <summary>The outline of the selected cell, on its sheet and in the slot it fills.</summary>
    public static Color SelectedCell => WorkshopColors.White;

    /// <summary>The tile grid of a placement preview.</summary>
    public static Color PlacementGrid => WorkshopColors.Border;

    /// <summary>The tiles an entity stands on, in a placement preview.</summary>
    public static Color Footprint => WorkshopColors.Information * 0.35f;

    /// <summary>The box a sprite must stay inside.</summary>
    public static Color ReachBox => WorkshopColors.Warning;

    /// <summary>A sprite that leaves its reach box.</summary>
    public static Color Breach => WorkshopColors.Error;

    /// <summary>The pivot's crosshair.</summary>
    public static Color Pivot => WorkshopColors.Success;

    /// <summary>The floor a linked set is laid on in its preview.</summary>
    public static Color LinkPreviewFloor => WorkshopColors.Control;

    /// <summary>An icon size's label over the game's own backgrounds, in the sizes preview.</summary>
    public static Color SizeLabel => WorkshopColors.Text;

    /// <summary>The label of a size the game has to shrink a larger picture for.</summary>
    public static Color ShrunkSizeLabel => WorkshopColors.Warning;

    /// <summary>The outline of a picked tile whose cell has an error.</summary>
    public static Color TileError => WorkshopColors.Error;

    /// <summary>The outline of a picked tile whose cell has a warning.</summary>
    public static Color TileWarning => WorkshopColors.Warning;

    /// <summary>An empty slot's tile in a cell picker.</summary>
    public static Color EmptySlot => WorkshopColors.White * 0.08f;

    /// <summary>The outline of a piece drawn in an empty slot's place -- its set's fallback -- in a cell picker's tile and the link preview.</summary>
    public static Color FallbackPiece => WorkshopColors.Information;
}
