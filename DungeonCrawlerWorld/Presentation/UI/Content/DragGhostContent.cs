using Game.Modules.Actions;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Modules.Rarity;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;

using Presentation.Input.DragDrop;
using Presentation.Rendering;
using Presentation.UI.Chrome;
using Presentation.UI.Menus;
using UIEngine;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Presentation.UI.Content;

/// <summary>
/// A cursor-following copy of a dragged item's, action's or menu command's icon while a content drag
/// carrying a DragPayload is in progress (see PointerState.ContentDrag) -- purely visual feedback, no gameplay state of its own. Sized to the dragged
/// element's own on-screen size (see ContentDragState.SourceSize) -- rather than one fixed size for
/// every drag, so the ghost doesn't visibly jump in scale relative to wherever it was picked up
/// from. Hosted in a minimal (zero-size, fully transparent) User-tier Window -- see
/// ShellBootstrapper.BuildUserWindows -- since everything this draws is positioned directly at the live
/// mouse position, not relative to any window's own bounds. A drop aimed on the map (ActionTargetingController.AimedDrop: armed from a menu, or a toggle item armed in Ground mode) carries the
/// same ghost, at the size of a hotbar slot, so it looks exactly like dragging what it drops. A part of a stack or a currency shows
/// how many units it is, or "?" while the amount is still to be asked; all of it shows no number.
/// </summary>
public sealed class DragGhostContent(
    PointerState pointerState,
    ActionTargetingController actionTargeting,
    World world,
    ActionCatalog actionCatalog,
    ItemCatalog itemCatalog,
    InventoryView inventoryView,
    CurrencyView currencyView,
    FontService fontService,
    SpriteSheetService spriteSheetService,
    MenuCommandCatalog menuCommands,
    DropCursorText dropCursorText) : IElementContent
{
    private const string AskedAmountText = "?";

    private readonly KeyedCache<int, string> _amountText = new();

    private readonly TextSizeCache _amountTextSize = new();

    private Window _hostWindow = null!;

    public void Initialize(Window hostWindow) => _hostWindow = hostWindow;

    public void Update(GameTime gameTime) { }

    public void DrawContent(GameTime gameTime)
    {
        var state = pointerState.ContentDrag;
        DragPayload drag;
        Vector2 size;
        Point mousePosition;
        if (state.Visible && state.Payload is DragPayload heldDrag)
        {
            (drag, size, mousePosition) = (heldDrag, state.SourceSize, state.CursorPosition);
        }
        else if (actionTargeting.AimedDrop is { } armedDrop)
        {
            (drag, size, mousePosition) = (PayloadOf(armedDrop), HotbarContent.SlotSize, pointerState.CursorPosition);
        }
        else
        {
            return;
        }

        Guid? spriteId;
        string glyph;
        Color glyphColor;
        ItemRarity? rarity = null;
        string? amountText = null;

        if (drag.ItemStackInstanceId is { } stackInstanceId &&
            inventoryView.TryGetStack(drag.OriginEntityId ?? world.PlayerEntityId, stackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item))
        {
            (spriteId, glyph, glyphColor, rarity) = (item.SpriteId, item.Glyph, item.GlyphColor, item.Rarity);
            amountText = AmountTextOf(drag, stack.Quantity);
        }
        else if (drag.ActionId is { } actionId && actionCatalog.TryGet(actionId, out var action))
        {
            (spriteId, glyph, glyphColor) = (action.SpriteId, action.Glyph, action.GlyphColor);
        }
        else if (drag.MenuCommandId is { } menuCommandId && menuCommands.TryGet(menuCommandId, out var command))
        {
            (spriteId, glyph, glyphColor) = (command.SpriteId, command.Glyph, command.GlyphColor);
        }
        else if (drag.CurrencyType is { } currencyType)
        {
            (spriteId, glyph, glyphColor) = currencyType switch
            {
                CurrencyType.Gold => (PresentationSpriteIds.Gold, "G", Color.Gold),
                CurrencyType.Credits => (PresentationSpriteIds.Credit, "C", Color.LightBlue),
                _ => throw new ArgumentOutOfRangeException(),
            };
            if (currencyView.TryGetCurrency(drag.OriginEntityId ?? world.PlayerEntityId, out var currency))
            {
                amountText = AmountTextOf(drag, currency.AmountOf(currencyType));
            }
        }
        else
        {
            return;
        }

        SpriteView? sprite = spriteSheetService.Sprites.FirstOrNull(spriteId);
        var glyphFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(size.Y * GameFontChrome.DragGhostGlyphFontFraction)));

        var center = _hostWindow.ToContentLocal(new Vector2(mousePosition.X, mousePosition.Y));
        DragGhostRenderer.Draw(
            _hostWindow.Render.Batch, spriteSheetService, glyphFontMeasurer,
            sprite, glyph, glyphColor, center, size, rarity);

        if (amountText is not null)
        {
            var amountFont = fontService.GetFont((int)(size.Y * GameFontChrome.InventoryStackQuantityFontFraction));
            ItemIconRenderer.DrawQuantityBadge(_hostWindow.Render.Batch, amountFont, amountText, _amountTextSize.SizeOf(amountFont, amountText), center - size / 2f, size);
        }
    }

    /// <summary>The number on a dragged part of heldQuantity units: "?" while it is still to be asked; null for all of them, and for a drag that only binds or unbinds a slot.</summary>
    internal string? AmountTextOf(DragPayload drag, int heldQuantity)
    {
        if (dropCursorText.IsDragForHotbar)
        {
            return null;
        }

        if (drag.AsksForAmount)
        {
            return AskedAmountText;
        }

        var units = drag.Amount.UnitsOf(heldQuantity);
        return units < heldQuantity ? _amountText.Get(units, static shownUnits => shownUnits.ToString()) : null;
    }

    /// <summary>What a drag of the player's own goods carrying drop would hold: the stack or the currency, by the same amount.</summary>
    private DragPayload PayloadOf(ItemDrop drop) => drop.Kind switch
    {
        ItemDropKind.Stack => new(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: drop.StackInstanceId, OriginEntityId: world.PlayerEntityId, Amount: drop.Amount),
        ItemDropKind.Currency => new(DragPayloadOrigin.Currency, CurrencyType: drop.CurrencyType, OriginEntityId: world.PlayerEntityId, Amount: drop.Amount),
        _ => throw new ArgumentOutOfRangeException(nameof(drop), drop.Kind, null),
    };
}
