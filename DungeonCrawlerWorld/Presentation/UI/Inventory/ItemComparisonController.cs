using Game.Modules.Inventory;
using Game.Views;
using Presentation.UI.Chrome;
using Presentation.UI.Content;
using Presentation.UI.Details;
using UIEngine.UI;

namespace Presentation.UI.Inventory;

/// <summary>Owns item compare mode and routes item hovers: to Item Details normally, to the Comparison window's right side while comparing.</summary>
/// <remarks>
/// Compare (Item Details' button, or an item's "Compare" option) closes every details window and opens the Comparison
/// window with the item -- the anchor -- on the left. While it lasts, hovering a comparable item (IsComparable, the rule
/// the grids grey the rest out by) previews it on the right at once, a click chooses it, and leaving the grid puts the
/// chosen one back; anything else only shows its name, under the refusal cursor (ComparisonInputHandler), and no details
/// popup opens. It ends on Stop Comparison, the window's close button, a right press, Escape, the window holding the
/// anchor closing, or the anchor's or the chosen item's holder being destroyed (ReleaseEntity).
/// </remarks>
public sealed class ItemComparisonController(
    MapViewState mapViewState,
    ItemDetailsWindowController itemDetails,
    ComparisonWindowController comparisonWindow,
    DetailsContentFactory contents,
    InventoryView inventoryView,
    ItemCatalog itemCatalog,
    Func<IReadOnlyList<Window>> openGridWindows,
    Func<int, Window?> windowHoldingItemsOf) : IItemDetailsPopup, IComparisonMode
{
    /// <summary>What the Comparison window's right side says while nothing is compared.</summary>
    public const string EmptyComparedText = "Hover an item to compare";

    private readonly ComparisonSession<ItemHoverTarget, ItemDetailsContent> _session = new(
        comparisonWindow,
        static (first, second) => first.IsSameCellAs(second),
        target => target.StackInstanceId is { } stackInstanceId && !inventoryView.TryGetStack(target.EntityId, stackInstanceId, out _),
        () => mapViewState.CompareRequiredActivatorType = null);

    /// <summary>True from Arm until ClearComparison.</summary>
    public bool IsComparing => _session.IsComparing;

    /// <summary>The anchor's content, shown on the left, while comparing.</summary>
    public ItemDetailsContent? Anchor => _session.Anchor;

    /// <summary>Settable late-bound: called as compare mode starts, before anything is shown -- ends the other compare mode and closes Action Details.</summary>
    public Action? OnComparisonStarting { get; set; }

    public bool OpensFor(in ItemHoverTarget target) => !IsComparing;

    /// <summary>Whether compare mode can compare target with the anchor: one stack (not a merged cell) with the same kind of activator (MapViewState.CompareRequiredActivatorType) -- the rule the grids grey the rest out by.</summary>
    public bool IsComparable(in ItemHoverTarget target) =>
        target.StackInstanceId is not null && mapViewState.CompareRequiredActivatorType is { } requiredType && target.Definition.Activator?.GetType() == requiredType;

    /// <summary>Over an item cell compare mode greyed out (InventoryGridContent sets CompareState by IsComparable's rule).</summary>
    public bool IsRefusedAt(Element? hoveredElement) => IsComparing && hoveredElement is InventoryItemStackCell { CompareState: CellCompareState.Ineligible };

    public bool IsShowing(in ItemHoverTarget target) => !IsComparing && itemDetails.IsShowing(target);

    public void OpenAtCursor(in ItemHoverTarget target, IItemShopPricingSource shopPricing)
    {
        if (!IsComparing)
        {
            itemDetails.OpenAtCursor(target, shopPricing);
        }
    }

    public bool TryPreview(in ItemHoverTarget target, IItemShopPricingSource shopPricing)
    {
        if (!IsComparing)
        {
            return false;
        }

        if (!IsComparable(target))
        {
            EndPreview();
            return false;
        }

        if (!_session.IsPreviewing(target))
        {
            Preview(target, shopPricing);
        }

        return true;
    }

    private void Preview(ItemHoverTarget target, IItemShopPricingSource shopPricing) => _session.Preview(target, () => ContentOf(target, shopPricing));

    public void EndPreview() => _session.EndPreview();

    public void Choose(in ItemHoverTarget target, IItemShopPricingSource shopPricing)
    {
        if (!IsComparing || !IsComparable(target))
        {
            return;
        }

        var chosenTarget = target;
        _session.Choose(target, () => ContentOf(chosenTarget, shopPricing));
    }

    /// <summary>
    /// Starts compare mode on entityId's stack, priced by shopPricing while a shop is open: closes every details window
    /// and opens the Comparison window on it, below the window holding it. A comparison already running ends first. A
    /// no-op for a stack that is gone or an item with no activator -- nothing to compare.
    /// </summary>
    public void Arm(int entityId, uint stackId, IItemShopPricingSource? shopPricing = null)
    {
        if (!inventoryView.TryGetStack(entityId, stackId, out var stack) ||
            !InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var definition) ||
            definition.Activator is not { } activator)
        {
            return;
        }

        shopPricing ??= itemDetails.Window?.ShopPricing;
        ClearComparison();
        OnComparisonStarting?.Invoke();
        itemDetails.Close();

        mapViewState.CompareRequiredActivatorType = activator.GetType();
        _session.Start(contents.Item(entityId, stackId, definition, shopPricing), windowHoldingItemsOf(entityId), EmptyComparedText, openGridWindows());
        _session.BringAnchorCellIntoView<InventoryItemStackCell>(cell => cell.EntityId == entityId && cell.StackInstanceId == stackId);
    }

    /// <summary>Ends compare mode and closes the Comparison window -- a no-op outside compare mode.</summary>
    public void ClearComparison() => _session.End();

    public void Compare(int entityId, uint stackInstanceId, IItemShopPricingSource shopPricing) => Arm(entityId, stackInstanceId, shopPricing);

    /// <summary>Lets go of entityId before its id is reused: ends the comparison when its anchor or chosen item is entityId's.</summary>
    public void ReleaseEntity(int entityId)
    {
        if (IsComparing && (Anchor?.EntityId == entityId || _session.Chosen?.EntityId == entityId || _session.Previewed?.EntityId == entityId))
        {
            ClearComparison();
        }
    }

    private ItemDetailsContent ContentOf(in ItemHoverTarget target, IItemShopPricingSource shopPricing) =>
        contents.Item(target.EntityId, target.StackInstanceId ?? ItemDetailsWindow.NoStackInstanceId, target.Definition, shopPricing);
}
