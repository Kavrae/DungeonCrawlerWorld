using FontStashSharp;
using Game.Modules.Rarity;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.Rendering;
using Presentation.UI.Chrome;
using UIEngine;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Content;

/// <summary>Item Details Comparison's own per-cell state while armed (see MapViewState.CompareRequiredActivatorType/InventoryGridContent's own per-frame sync) -- None outside compare mode entirely.</summary>
public enum CellCompareState
{
    None,
    Eligible,
    Ineligible,
}

/// <summary>
/// One square in the inventory grid: an item stack's sprite-else-glyph icon, plus its quantity
/// in the bottom-left corner when greater than 1 -- bottom-left, not bottom-right, for consistency
/// with ShopItemStackCell/TradeItemStackCell's own quantity placement, both of which reserve the
/// bottom-right corner for price. A plain Element (not Window) -- no title/
/// chrome needed, same reasoning Folder/Button use. IsBlocked gray-tints the icon, mirroring
/// Folder's own disabled tint and MapWindow's dead-entity tint (all three now share the same
/// SpriteOrGlyphRenderer draw primitive). A drag source (TryBeginContentDrag): a press picks up
/// its stack as a DragPayload. Every cell stands for exactly one stack (StackInstanceId), so what a
/// click, a drag or a menu option acts on is never in question.
/// </summary>
/// <summary>Not sealed -- ShopItemStackCell subclasses this for the shop-mode grid (sprite+name+price layout instead of icon+quantity-badge), reusing Configure and the state highlights (GridCellHighlights) with its own DrawContent override. See that class's own doc comment.</summary>
public class InventoryItemStackCell(ElementServices services, SpriteSheetService spriteSheetService)
    : Element(services), IContentDragSource, IContentDropTarget, IShowsItemStacks
{
    /// <summary>protected, not private -- ShopItemStackCell's own DrawContent override reads these directly (its sprite/name/price layout replaces the icon+quantity-badge one below entirely, so it can't reuse this class's own DrawContent body, only its Configure-computed data).</summary>
    private SpriteView? _sprite;
    protected string _glyph = string.Empty;
    protected Color _glyphColor;
    private ItemRarity? _rarity;
    private int _quantity;
    protected FontStashTextMeasurer _iconGlyphFontMeasurer = null!;
    protected SpriteFontBase _quantityFont = null!;
    protected SpriteFontBase _nameFont = null!;
    private SpriteFontBase _keyLabelFont = null!;

    /// <summary>The quantity badge's text, rebuilt only when the quantity changes.</summary>
    private readonly KeyedCache<int, string> _quantityBadgeText = new();

    private readonly TextSizeCache _quantityBadgeTextSize = new();

    private InventoryDropTarget? _dropTarget;

    public Guid ItemDefinitionId { get; private set; }

    /// <summary>The entity whose inventory this cell belongs to -- what UiInputController's content-drag path reads as a transfer's origin entity when dropped onto a different entity's own grid (see InventoryActions.MoveUnits). Every inventory grid has exactly one owning entity, so this is the same value for every cell InventoryGridContent builds.</summary>
    public int EntityId { get; private set; }

    /// <summary>The exact stack this cell represents -- what UiInputController's content-drag path reads to bind a hotbar slot to one specific physical stack, not just "some stack of this item id" (see ItemHotkeyBindingComponent's own doc comment).</summary>
    public uint StackInstanceId { get; private set; }

    /// <summary>The key of the hotbar slot bound to this cell's stack, drawn over the icon as the slot draws it; null when no slot with a key holds it. Set every frame by InventoryGridContent, the player's grid only.</summary>
    public string? KeyLabel { get; set; }

    /// <summary>False for an item that can never be bound to a hotbar slot (ItemHotkeyBindingQueries.CanBind -- a loot box).</summary>
    public bool CanBindToHotbar { get; private set; }

    /// <summary>False for an item that never leaves its owner's inventory (ItemDefinition.CanTrade) -- no Give, Take, Sell, Buy or trade option is offered for it.</summary>
    public bool CanTrade { get; private set; }

    /// <summary>False for a cell that only displays an item and never starts a drag, such as a loot box reward; reset to true by every Configure.</summary>
    public bool IsDragSource { get; set; }

    /// <summary>The several selected stacks a drag from this cell carries, with how many units the largest holds; null, or giving null, when it carries only this cell's. Set by InventoryGridContent after Configure, which resets it.</summary>
    public Func<(DraggedStacks Stacks, int LargestQuantity)?>? SeveralStacksToDrag { get; set; }

    /// <summary>Draws the gold inner+outer glow of a selected cell (GridCellHighlights.Selected), the look of an armed hotbar slot -- true when this cell's stack is selected (MapViewState.ItemSelection). Set every frame by InventoryGridContent, not a rebuild-driven Configure parameter, since selection changes independently of any grid rebuild.</summary>
    public bool IsSelected { get; set; }

    /// <summary>Whether the open context menu is about a stack this cell shows -- opened for this cell, another showing the same stack, or a hotbar slot bound to it -- as InventoryGridContent last read it from the menu; drawn over selection and hover.</summary>
    public bool IsContextMenuTarget { get; set; }

    public bool ShowsStack(int entityId, uint stackInstanceId) => entityId == EntityId && StackInstanceId == stackInstanceId;

    /// <summary>Item Details Comparison's own per-frame state, set alongside IsSelected, independent of shop mode -- Eligible glows green (this item shares the anchor's Activator type, so clicking it would add it), Ineligible grey-tints the icon the same way IsDisabled already does, None (comparison not armed) draws neither. Comparison and what the shop takes (DealableQuantity below) are computed and rendered independently -- an item the shop refuses that's still comparison-eligible shows both cues at once (greyed icon, green comparison glow).</summary>
    public CellCompareState CompareState { get; set; }

    /// <summary>The most units of this stack the open shop's deal rule takes now (a sale, or a purchase from the shop's grid), 0 for none; null when it takes them all, or no shop is open.</summary>
    /// <remarks>
    /// Set by InventoryGridContent.UpdateShopDeals. At 0 the cell is greyed; at part of the stack only its count is (and a card shows the
    /// numbers). It only informs: what a menu, drag or double-click may do is asked of the deal rule as it is done (StackMoves). In a trade
    /// column it is 0 when the item itself would stop the trade.
    /// </remarks>
    public int? DealableQuantity { get; set; }

    /// <summary>Whether the open shop trades in this item (ShopActions.CanTrade), so the stack can be staged in the trade window even when it can't be dealt for Gold; false outside shop mode. Set with DealableQuantity; it gates "Add to trade" and starting a drag (InventoryTransferDropHandler.AllowsDragStart).</summary>
    public bool CanStageInTrade { get; set; }

    /// <summary>True for a lit unit of a toggle item -- draws ToggleActiveMarker. Set after Configure, which resets it, by whatever built the cell; a pooled cell never carries it over.</summary>
    public bool IsToggledOn { get; set; }

    /// <summary>Whether the player marked this stack as junk -- draws JunkMarker. Set after Configure, which resets it, as IsToggledOn is.</summary>
    public bool IsJunk { get; set; }

    /// <summary>Whether the cell's owner can't use its stack right now (ActionStateView.GetItemBlocker): the icon is greyed. Refreshed every frame by the grid, since a blocker comes and goes with no inventory change (the Disabled status).</summary>
    public bool IsBlocked { get; set; }

    /// <summary>
    /// cellSize is the caller's known fixed cell size (see InventoryGridContent), not ContentSize
    /// -- Configure runs immediately after CreateElement, before this cell's own layout has
    /// necessarily settled.
    /// </summary>
    public void Configure(int entityId, Guid itemDefinitionId, uint stackInstanceId, Guid? spriteId, string glyph, Color glyphColor, int quantity, bool canTrade, bool canBindToHotbar, Vector2 cellSize, ItemRarity? rarity = null)
    {
        _rarity = rarity;
        CanTrade = canTrade;
        CanBindToHotbar = canBindToHotbar;
        EntityId = entityId;
        ItemDefinitionId = itemDefinitionId;
        StackInstanceId = stackInstanceId;
        _dropTarget = null;
        KeyLabel = null;
        _sprite = spriteSheetService.Sprites.FirstOrNull(spriteId);
        _glyph = glyph;
        _glyphColor = glyphColor;
        IsDragSource = true;
        SeveralStacksToDrag = null;
        _quantity = quantity;
        IsBlocked = false;
        DealableQuantity = null;
        CanStageInTrade = false;
        IsToggledOn = false;
        IsJunk = false;
        _iconGlyphFontMeasurer = FontService.GetTextMeasurer(FontService.GetFont((int)(cellSize.Y * GameFontChrome.InventoryStackIconGlyphFontFraction)));
        _quantityFont = ItemIconRenderer.QuantityFontFor(FontService, cellSize);
        _nameFont = FontService.GetFont((int)(cellSize.Y * GameFontChrome.InventoryStackBadgeFontFraction));
        _keyLabelFont = HotkeyKeyLabel.FontFrom(FontService);
    }

    /// <summary>The count's colour: grey while the open shop's deal rule doesn't take the whole stack.</summary>
    internal Color QuantityColor => DealableQuantity is null ? Color.White : Color.Gray;

    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;
        var bounds = LocalContentRectangle;

        DrawIcon(spriteBatch, bounds, ContentSize);

        if (_quantity > 1)
        {
            var quantityText = _quantityBadgeText.Get(_quantity, static quantity => quantity.ToString());
            ItemIconRenderer.DrawBottomAligned(spriteBatch, _quantityFont, quantityText, _quantityBadgeTextSize.SizeOf(_quantityFont, quantityText), Vector2.Zero, ContentSize, alignRight: false, QuantityColor);
        }

        DrawKeyLabel(spriteBatch, bounds);
    }

    /// <summary>KeyLabel, if any, at the top-left of iconBounds -- the icon's square, as a hotbar slot draws its key.</summary>
    protected void DrawKeyLabel(SpriteEffectBatch spriteBatch, Rectangle iconBounds)
    {
        if (KeyLabel is { } keyLabel)
        {
            HotkeyKeyLabel.Draw(spriteBatch, _keyLabelFont, keyLabel, iconBounds);
        }
    }

    protected override Color ContentBackgroundColor => WindowPalette.GridSquareBase;

    protected override void AddHighlightsUnderContent(List<ElementHighlight> highlights)
    {
        base.AddHighlightsUnderContent(highlights);
        GridCellHighlights.AddTo(highlights, IsContextMenuTarget, IsSelected, IsPointerOver, CompareState);
    }

    /// <summary>
    /// Shared sprite-or-glyph icon and lit marker draw
    /// every cell in this family starts with -- ShopItemStackCell/TradeItemStackCell's own
    /// DrawContent overrides call this too (with their own iconSize -- ShopItemStackCell's own
    /// left-aligned sprite square is smaller than the cell itself, unlike this class's own
    /// full-ContentSize icon), then draw only whatever comes after it that's actually unique to
    /// their own layout. Returns isGreyedOut so a caller's own trailing text (name/price/quantity)
    /// can match this same disabled/ineligible tint without recomputing the same condition itself.
    /// </summary>
    protected bool DrawIcon(SpriteEffectBatch spriteBatch, Rectangle bounds, Vector2 iconSize)
    {
        var isGreyedOut = IsBlocked || CompareState == CellCompareState.Ineligible || DealableQuantity == 0;
        var spriteTint = isGreyedOut ? Color.Gray : Color.White;
        var glyphColor = isGreyedOut ? Color.Gray : _glyphColor;

        var iconTopLeft = Vector2.Zero;
        var iconSquareWidth = iconSize.X;
        if (_rarity is { } rarity)
        {
            (iconTopLeft, iconSize) = RarityFrameRenderer.Draw(spriteBatch, spriteSheetService, rarity, Vector2.Zero, iconSize, spriteTint);
        }

        SpriteOrGlyphRenderer.Draw(spriteBatch, spriteSheetService, _sprite, _iconGlyphFontMeasurer, _glyph, glyphColor, iconTopLeft, iconSize, SpriteFit.Contain, spriteTint);

        if (IsToggledOn)
        {
            ToggleActiveMarker.Draw(spriteBatch, bounds);
        }

        if (IsJunk)
        {
            JunkMarker.Draw(spriteBatch, spriteSheetService, FontService, iconSquareWidth);
        }

        return isGreyedOut;
    }

    /// <summary>This cell's inventory, and the stack in it dropped on; null for a cell that only displays an item.</summary>
    public object? DropTargetFor(object payload, Point position) => IsDragSource ? _dropTarget ??= new InventoryDropTarget(EntityId, StackInstanceId) : null;

    /// <summary>
    /// Picks up this cell's stack, or every selected one when it is one of several (SeveralStacksToDrag). An item that can neither leave its owner's inventory nor bind to the hotbar (a loot box) has nowhere a drop could send it, and a display-only cell (a
    /// loot box reward) stands for an item rather than holding it -- neither starts a drag.
    /// </summary>
    /// <remarks>
    /// The ghost is the size of the cell's icon whatever the cell's shape -- a ShopItemStackCell is far wider than
    /// tall, and the ghost draws only the item's icon, which stretched to the cell's width read as squashed (confirmed live).
    /// </remarks>
    public bool TryBeginContentDrag(Point pressPosition, KeyModifiers modifiers, out ContentDragStart start)
    {
        if (!IsDragSource || (!CanTrade && !CanBindToHotbar))
        {
            start = default;
            return false;
        }

        var payload = new DragPayload(DragPayloadOrigin.InventoryCell, OriginEntityId: EntityId, CanStageInTrade: CanStageInTrade);
        payload = SeveralStacksToDrag?.Invoke() is { } several
            ? (payload with { SeveralStacks = several.Stacks }).WithAmountFor(modifiers, several.LargestQuantity)
            : (payload with { ItemStackInstanceId = StackInstanceId }).WithAmountFor(modifiers, _quantity);
        var ghostDimension = System.Math.Min(ContentSize.X, ContentSize.Y);
        start = new ContentDragStart(payload, new Vector2(ghostDimension, ghostDimension));
        return true;
    }
}
