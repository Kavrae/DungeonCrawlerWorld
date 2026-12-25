using Microsoft.Xna.Framework;

namespace Presentation.UI.Chrome;

/// <summary>Position/sizing constants for the InventoryManagementWindow InventoryWindowController opens -- see HudChrome's own doc comment for why these are plain
/// mutable fields rather than readonly.</summary>
public static class InventoryChrome
{
    /// <summary>Right of the menu sidebar, and far enough left that a shop fits beside the window on a 1600 pixel wide screen.</summary>
    public static Vector2 WindowPosition = new(100, 150);

    /// <summary>Height 30% taller than the original 350 (455) -- more room for the grid now that cells are smaller (see InventoryGridContent.CellSize).</summary>
    public static float WindowHeight = 455f;

    /// <summary>The Inventory and Actions windows' width: 24 icons or 4 cards a row (InventoryGridContent.CellSize, ShopCellWidthMultiplier), whether or not the list shows its scrollbar.</summary>
    public static float WindowWidth = 920f;
}
