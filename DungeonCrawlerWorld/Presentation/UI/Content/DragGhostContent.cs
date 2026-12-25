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
/// how many units it is, or "?" while the amount is still to be asked; all of it shows no number. Several stacks show the pressed
/// one's icon with how many they are ("x4") in the top corner, and the same number for the units they give together.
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

    private readonly KeyedCache<int, string> _stackCountText = new();

    private readonly TextSizeCache _stackCountTextSize = new();

    private Window _hostWindow = null!;

    public void Initialize(Window hostWindow) => _hostWindow = hostWindow;

    public void Update(GameTime gameTime) { }

    public void DrawContent(GameTime gameTime)
    {
        var state = pointerState.ContentDrag;
        DragPayload drag;
        Vector2 size;
        Point mousePosition;
        ItemStackInstanceIds? severalStacks = null;
        if (state.Visible && state.Payload is DragPayload heldDrag)
        {
            (drag, size, mousePosition) = (heldDrag, state.SourceSize, state.CursorPosition);
            severalStacks = heldDrag.SeveralStacks?.StackInstanceIds;
        }
        else if (actionTargeting.AimedDrop is { } armedDrop)
        {
            (drag, size, mousePosition) = (PayloadOf(armedDrop), HotbarContent.SlotSize, pointerState.CursorPosition);
            severalStacks = armedDrop.StackInstanceIds;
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

        var holderEntityId = drag.OriginEntityId ?? world.PlayerEntityId;
        if ((drag.ItemStackInstanceId ?? ShownStackOf(drag.SeveralStacks, holderEntityId)) is { } stackInstanceId &&
            inventoryView.TryGetStack(holderEntityId, stackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item))
        {
            (spriteId, glyph, glyphColor, rarity) = (item.SpriteId, item.Glyph, item.GlyphColor, item.Rarity);
            amountText = severalStacks is null ? AmountTextOf(drag, stack.Quantity) : AmountTextOf(drag, holderEntityId, severalStacks);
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
            if (currencyView.TryGetCurrency(holderEntityId, out var currency))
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

        if (severalStacks is not null)
        {
            var stackCountFont = fontService.GetFont((int)(size.Y * GameFontChrome.InventoryStackQuantityFontFraction));
            var stackCountText = _stackCountText.Get(severalStacks.Count, static count => $"x{count}");
            ItemIconRenderer.DrawStackCountBadge(_hostWindow.Render.Batch, stackCountFont, stackCountText, _stackCountTextSize.SizeOf(stackCountFont, stackCountText), center - size / 2f, size);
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

        return PartTextOf(drag.Amount.UnitsOf(heldQuantity), heldQuantity);
    }

    /// <summary>The number on a drag of several of holderEntityId's stacks: the units they give together, "?" while that is still to be asked; null for all of them.</summary>
    internal string? AmountTextOf(DragPayload drag, int holderEntityId, ItemStackInstanceIds stackInstanceIds)
    {
        if (drag.AsksForAmount)
        {
            return AskedAmountText;
        }

        if (!drag.IsPartOfStack)
        {
            return null;
        }

        var units = 0;
        var heldQuantity = 0;
        for (var index = 0; index < stackInstanceIds.Count; index++)
        {
            if (inventoryView.TryGetStack(holderEntityId, stackInstanceIds[index], out var stack))
            {
                units += drag.Amount.UnitsOf(stack.Quantity);
                heldQuantity += stack.Quantity;
            }
        }

        return PartTextOf(units, heldQuantity);
    }

    private string? PartTextOf(int units, int heldQuantity) =>
        units < heldQuantity ? _amountText.Get(units, static shownUnits => shownUnits.ToString()) : null;

    /// <summary>The stack whose icon stands for several dragged ones: the one pressed, or the first still held once it is gone; null when severalStacks is.</summary>
    private uint? ShownStackOf(DraggedStacks? severalStacks, int holderEntityId)
    {
        if (severalStacks is null)
        {
            return null;
        }

        return inventoryView.TryGetStack(holderEntityId, severalStacks.PressedStackInstanceId, out _)
            ? severalStacks.PressedStackInstanceId
            : FirstHeldOf(severalStacks.StackInstanceIds, holderEntityId);
    }

    /// <summary>The first of holderEntityId's stacks still held; the first of them when none is.</summary>
    private uint FirstHeldOf(ItemStackInstanceIds stackInstanceIds, int holderEntityId)
    {
        for (var index = 0; index < stackInstanceIds.Count; index++)
        {
            if (inventoryView.TryGetStack(holderEntityId, stackInstanceIds[index], out _))
            {
                return stackInstanceIds[index];
            }
        }

        return stackInstanceIds[0];
    }

    /// <summary>What a drag of the player's own goods carrying drop would hold: the stack (of several, the one whose icon is drawn) or the currency, by the same amount.</summary>
    private DragPayload PayloadOf(ItemDrop drop) => drop.Kind switch
    {
        ItemDropKind.Stack => new(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: drop.StackInstanceId, OriginEntityId: world.PlayerEntityId, Amount: drop.Amount),
        ItemDropKind.Stacks => new(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: FirstHeldOf(drop.StackInstanceIds!, world.PlayerEntityId), OriginEntityId: world.PlayerEntityId, Amount: drop.Amount),
        ItemDropKind.Currency => new(DragPayloadOrigin.Currency, CurrencyType: drop.CurrencyType, OriginEntityId: world.PlayerEntityId, Amount: drop.Amount),
        _ => throw new ArgumentOutOfRangeException(nameof(drop), drop.Kind, null),
    };
}
