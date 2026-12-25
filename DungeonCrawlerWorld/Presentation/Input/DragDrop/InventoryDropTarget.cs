namespace Presentation.Input.DragDrop;

/// <summary>An entity's inventory and currency, as what a content drop lands on -- named by its grid, its currency row, or a whole window showing it (InventoryManagementWindow, ShopWindow, a TradeWindow column).</summary>
/// <remarks>A class, kept by whatever names it, so the drop target asked for every frame of a drag allocates nothing.</remarks>
/// <param name="StackInstanceId">The stack of the cell under the cursor; null between the cells and anywhere else.</param>
public sealed record InventoryDropTarget(int EntityId, uint? StackInstanceId = null);
