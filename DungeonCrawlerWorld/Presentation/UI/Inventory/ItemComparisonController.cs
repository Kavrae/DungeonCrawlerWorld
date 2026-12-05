using Game.Modules.Inventory;
using Game.Views;
using Microsoft.Xna.Framework;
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

    private Window? _anchorWindow;
    private ItemDetailsContent? _anchor;
    private (ItemHoverTarget Target, ItemDetailsContent Content)? _previewed;
    private (ItemHoverTarget Target, ItemDetailsContent Content)? _chosen;

    /// <summary>True from Arm until ClearComparison.</summary>
    public bool IsComparing { get; private set; }

    /// <summary>The anchor's content, shown on the left, while comparing.</summary>
    public ItemDetailsContent? Anchor => _anchor;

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

        if (_previewed is { } previewed && previewed.Target.IsSameCellAs(target))
        {
            return true;
        }

        var content = _chosen is { } chosen && chosen.Target.IsSameCellAs(target) ? chosen.Content : ContentOf(target, shopPricing);
        _previewed = (target, content);
        comparisonWindow.Preview(content);
        return true;
    }

    /// <summary>The hover left the grid without a click: the chosen item goes back on the right, or the empty message once its stack is gone.</summary>
    public void EndPreview()
    {
        if (!IsComparing || _previewed is null)
        {
            return;
        }

        _previewed = null;
        if (_chosen is { } chosen && chosen.Target.StackInstanceId is { } stackInstanceId && !inventoryView.TryGetStack(chosen.Target.EntityId, stackInstanceId, out _))
        {
            _chosen = null;
            comparisonWindow.Choose(null);
            return;
        }

        comparisonWindow.EndPreview();
    }

    public void Choose(in ItemHoverTarget target, IItemShopPricingSource shopPricing)
    {
        if (!IsComparing || !IsComparable(target))
        {
            return;
        }

        var content = _previewed is { } previewed && previewed.Target.IsSameCellAs(target) ? previewed.Content : ContentOf(target, shopPricing);
        _chosen = (target, content);
        _previewed = null;
        comparisonWindow.Choose(content);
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

        IsComparing = true;
        mapViewState.CompareRequiredActivatorType = activator.GetType();
        _anchor = contents.Item(entityId, stackId, definition, shopPricing);
        _anchorWindow = windowHoldingItemsOf(entityId);
        if (_anchorWindow is not null)
        {
            _anchorWindow.Closed += HandleAnchorWindowClosed;
        }

        comparisonWindow.Open(_anchor, InventoryChrome.WindowWidth, EmptyComparedText, openGridWindows(), _anchorWindow);
        BringAnchorCellIntoView(entityId, stackId);
        comparisonWindow.OnClosed = ClearComparison;
    }

    /// <summary>Ends compare mode and closes the Comparison window -- a no-op outside compare mode.</summary>
    public void ClearComparison()
    {
        if (!IsComparing)
        {
            return;
        }

        IsComparing = false;
        mapViewState.CompareRequiredActivatorType = null;
        if (_anchorWindow is not null)
        {
            _anchorWindow.Closed -= HandleAnchorWindowClosed;
            _anchorWindow = null;
        }

        _anchor = null;
        _previewed = null;
        _chosen = null;
        comparisonWindow.Close();
    }

    public void Compare(int entityId, uint stackInstanceId, IItemShopPricingSource shopPricing) => Arm(entityId, stackInstanceId, shopPricing);

    /// <summary>Lets go of entityId before its id is reused: ends the comparison when its anchor or chosen item is entityId's.</summary>
    public void ReleaseEntity(int entityId)
    {
        if (IsComparing && (_anchor?.EntityId == entityId || _chosen?.Target.EntityId == entityId || _previewed?.Target.EntityId == entityId))
        {
            ClearComparison();
        }
    }

    private ItemDetailsContent ContentOf(in ItemHoverTarget target, IItemShopPricingSource shopPricing) =>
        contents.Item(target.EntityId, target.StackInstanceId ?? ItemDetailsWindow.NoStackInstanceId, target.Definition, shopPricing);

    /// <summary>Scrolls the shrunk window holding the anchor so its cell shows.</summary>
    private void BringAnchorCellIntoView(int entityId, uint stackInstanceId)
    {
        if (_anchorWindow is { } window && FindCell(window, entityId, stackInstanceId) is { } cell)
        {
            cell.BringIntoView();
        }
    }

    private static InventoryItemStackCell? FindCell(Element element, int entityId, uint stackInstanceId)
    {
        foreach (var child in element.ChildElements)
        {
            if (child is InventoryItemStackCell cell && cell.EntityId == entityId && cell.StackInstanceId == stackInstanceId)
            {
                return cell;
            }

            if (FindCell(child, entityId, stackInstanceId) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void HandleAnchorWindowClosed(Element _) => ClearComparison();
}
