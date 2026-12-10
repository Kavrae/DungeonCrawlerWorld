using Microsoft.Xna.Framework;

namespace Workshop.Palettes;

/// <summary>What the Sprites tab draws around the sprites it shows -- backgrounds, grids, outlines, marks -- each named from WorkshopColors.</summary>
public static class SpritesTabPalette
{
    /// <summary>Behind a sheet and a placement preview.</summary>
    public static Color ViewBackground => WorkshopColors.Canvas;

    /// <summary>The cell grid over a sheet.</summary>
    public static Color SheetGrid => WorkshopColors.White * 0.15f;

    /// <summary>The outlines of the selected entry's cells on its sheet, one colour per part, in turn.</summary>
    public static Color[] PartOutlines => [WorkshopColors.Accent, WorkshopColors.Information];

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
}
