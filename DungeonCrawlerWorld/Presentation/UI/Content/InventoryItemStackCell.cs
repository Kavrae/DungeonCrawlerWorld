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
/// <summary>Not sealed -- ShopItemStackCell subclasses this for the shop-mode grid (sprite+name+price layout instead of icon+quantity-badge), reusing Configure/the base fill+hover/selected/eligible-glow drawing via its own DrawContent override. See that class's own doc comment.</summary>
public class InventoryItemStackCell(ElementServices services, SpriteSheetService spriteSheetService)
    : Element(services), IContentDragSource, IContentDropTarget, IShowsItemStacks
{
    /// <summary>Item Details Comparison's own "eligible to add" glow -- distinct from WindowPalette.AttentionGlow (Gold, the grid-square selected/armed color); also the same color a comparison column's own advantage-highlighted lines use (ItemDetailsWindow.BetterColor), so "green" reads consistently as "good" everywhere this feature touches. Also reused as-is by ShopItemStackCell's own eligible-glow (shop trade eligibility, not comparison, but the same "green means you can" visual language).</summary>
    public static readonly Color CompareEligibleGlowColor = Color.LightGreen;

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

    /// <summary>As wide as the largest stack count can be: 1000, once Obsessive Collector raises the cap.</summary>
    private const string WidestQuantityText = "0000";

    /// <summary>The shadow drawn one pixel to the left of the count.</summary>
    private const float QuantityShadowWidth = 1f;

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

    /// <summary>Drives GridSquareRenderer's own gold inner+outer selected glow (see DrawStateOverlay, the same treatment HotbarContent's own ArmedSlot glow uses) -- true when this cell's stack is selected (MapViewState.ItemSelection). Set every frame by InventoryGridContent, not a rebuild-driven Configure parameter, since selection changes independently of any grid rebuild.</summary>
    public bool IsSelected { get; set; }

    /// <summary>Whether the open context menu is about a stack this cell shows -- opened for this cell, another showing the same stack, or a hotbar slot bound to it -- as InventoryGridContent last read it from the menu; drawn over selection and hover.</summary>
    public bool IsContextMenuTarget { get; set; }

    public bool ShowsStack(int entityId, uint stackInstanceId) => entityId == EntityId && StackInstanceId == stackInstanceId;

    /// <summary>Item Details Comparison's own per-frame state, set alongside IsSelected, independent of shop mode -- Eligible glows green (this item shares the anchor's Activator type, so clicking it would add it), Ineligible grey-tints the icon the same way IsDisabled already does, None (comparison not armed) draws neither. Comparison and shop-trade eligibility (ShopTradeEligible below) are computed and rendered independently -- a shop-ineligible item that's still comparison-eligible shows both cues at once (greyed icon, green comparison glow).</summary>
    public CellCompareState CompareState { get; set; }

    /// <summary>
    /// Shop mode only (true, the meaningless-outside-shop-mode default, otherwise), set alongside
    /// CompareState by InventoryGridContent.UpdateShopEligibilityState -- true when this item can be
    /// traded with the open shop (ShopActions.CanTrade tag match) AND whichever side would be paying
    /// Gold can currently afford it. False greys the icon out (see DrawBaseAndIcon) and blocks a
    /// direct drag/Give/Take/Sell/Buy (see InventoryTransferDropHandler.AllowsDragStart and
    /// BuildItemContextMenu's isShopIneligible) -- closes the currency-drain-style exploit a naive
    /// reuse of plain Give/Take would otherwise open for wrong-tag or unaffordable trades. Distinct
    /// from CanStageInTrade (tag match only, ignoring affordability, see its own doc comment) -- an
    /// unaffordable-but-tradeable item still reads ShopTradeEligible false (greyed out, still blocked
    /// from a direct buy/sell) but CanStageInTrade true, so it can still be dragged into the trade
    /// window to stage. Deliberately never drives the green eligible-glow (see DrawBaseAndIcon) --
    /// that glow is Item Details Comparison's own cue exclusively, so a shop-eligible item reads with
    /// no special highlight beyond its own price-line favorable/unfavorable coloring (ShopItemStackCell.
    /// PriceIsFavorable/PriceIsUnfavorable).
    /// </summary>
    public bool ShopTradeEligible { get; set; } = true;

    /// <summary>
    /// Shop mode only, set alongside ShopTradeEligible by InventoryGridContent.UpdateShopEligibilityState
    /// -- true whenever this item's tags actually match the open shop's own AcceptedItems
    /// (ShopActions.CanTrade), regardless of whether the paying side can currently afford it. An
    /// unaffordable-but-tradeable item still reads ShopTradeEligible false (greyed out, still blocked
    /// from a direct buy/sell -- ShopActions.TryBuyFromShop/TrySellToShop's own affordability check
    /// refuses it with no state changed either way) but CanStageInTrade true, so
    /// InventoryTransferDropHandler.AllowsDragStart/BuildItemContextMenu's "Add to trade" can still let it be picked up and
    /// staged in the trade window -- only a wrong-tag item (CanTrade false) is ever fully blocked
    /// from that. False outside shop mode entirely.
    /// </summary>
    public bool CanStageInTrade { get; set; }

    /// <summary>True for a lit unit of a toggle item -- draws ToggleActiveMarker. Set after Configure, which resets it, by whatever built the cell; a pooled cell never carries it over.</summary>
    public bool IsToggledOn { get; set; }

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
        ShopTradeEligible = true;
        IsToggledOn = false;
        _iconGlyphFontMeasurer = FontService.GetTextMeasurer(FontService.GetFont((int)(cellSize.Y * GameFontChrome.InventoryStackIconGlyphFontFraction)));
        _quantityFont = QuantityFontFittingWidestCount(cellSize);
        _nameFont = FontService.GetFont((int)(cellSize.Y * GameFontChrome.InventoryStackBadgeFontFraction));
        _keyLabelFont = FontService.GetFont((int)(cellSize.Y * GameFontChrome.HotbarOverlayFontFraction));
    }

    /// <summary>The stack count's font: the chrome's fraction of the cell's height, made smaller only as far as the widest count needs to fit the cell's width.</summary>
    private SpriteFontBase QuantityFontFittingWidestCount(Vector2 cellSize)
    {
        var fontSize = (int)(cellSize.Y * GameFontChrome.InventoryStackQuantityFontFraction);
        var font = FontService.GetFont(fontSize);
        var widestCountWidth = font.MeasureString(WidestQuantityText).X + QuantityShadowWidth;
        return widestCountWidth <= cellSize.X ? font : FontService.GetFont((int)(fontSize * cellSize.X / widestCountWidth));
    }

    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;
        var bounds = LocalContentRectangle;

        DrawBaseAndIcon(spriteBatch, bounds, ContentSize);

        if (_quantity > 1)
        {
            var quantityText = _quantityBadgeText.Get(_quantity, static quantity => quantity.ToString());
            ItemIconRenderer.DrawQuantityBadge(spriteBatch, _quantityFont, quantityText, _quantityBadgeTextSize.SizeOf(_quantityFont, quantityText), Vector2.Zero, ContentSize);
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

    /// <summary>The one state overlay the cell shows: a context menu's target over the selected item over the hovered one.</summary>
    private GridSquareState StateOverlay =>
        IsContextMenuTarget ? GridSquareState.ContextMenuTarget
        : IsSelected ? GridSquareState.Selected
        : IsPointerOver ? GridSquareState.Hovered
        : GridSquareState.Normal;

    /// <summary>
    /// Shared grid-square base + state overlay + compare-eligible glow + sprite-or-glyph icon draw
    /// every cell in this family starts with -- ShopItemStackCell/TradeItemStackCell's own
    /// DrawContent overrides call this too (with their own iconSize -- ShopItemStackCell's own
    /// left-aligned sprite square is smaller than the cell itself, unlike this class's own
    /// full-ContentSize icon), then draw only whatever comes after it that's actually unique to
    /// their own layout. Returns isGreyedOut so a caller's own trailing text (name/price/quantity)
    /// can match this same disabled/ineligible tint without recomputing the same condition itself.
    /// </summary>
    protected bool DrawBaseAndIcon(SpriteEffectBatch spriteBatch, Rectangle bounds, Vector2 iconSize)
    {
        GridSquareRenderer.DrawBase(spriteBatch, bounds);
        GridSquareRenderer.DrawStateOverlay(spriteBatch, bounds, StateOverlay);

        if (CompareState == CellCompareState.Eligible)
        {
            GlowRenderer.Draw(spriteBatch, bounds, CompareEligibleGlowColor, GlowMode.ExteriorFade);
            GlowRenderer.Draw(spriteBatch, bounds, CompareEligibleGlowColor, GlowMode.InteriorFade);
        }

        var isGreyedOut = IsBlocked || CompareState == CellCompareState.Ineligible || !ShopTradeEligible;
        var spriteTint = isGreyedOut ? Color.Gray : Color.White;
        var glyphColor = isGreyedOut ? Color.Gray : _glyphColor;

        var iconTopLeft = Vector2.Zero;
        if (_rarity is { } rarity)
        {
            (iconTopLeft, iconSize) = RarityFrameRenderer.Draw(spriteBatch, spriteSheetService, rarity, Vector2.Zero, iconSize, spriteTint);
        }

        SpriteOrGlyphRenderer.Draw(spriteBatch, spriteSheetService, _sprite, _iconGlyphFontMeasurer, _glyph, glyphColor, iconTopLeft, iconSize, SpriteFit.Contain, spriteTint);

        if (IsToggledOn)
        {
            ToggleActiveMarker.Draw(spriteBatch, bounds);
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
    /// The ghost is square at the cell's smaller side whatever the cell's shape -- a ShopItemStackCell is 4x wider than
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
        var ghostDimension = System.Math.Min(CurrentSize.X, CurrentSize.Y);
        start = new ContentDragStart(payload, new Vector2(ghostDimension, ghostDimension));
        return true;
    }
}
