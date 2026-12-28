using Game.Modules.Currency;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.UI.Inventory;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.UI.Content;

/// <summary>
/// Replaces the old static CurrencyRow -- two independently hoverable/draggable/right-clickable
/// CurrencyElement children (Gold, Credits) sharing one fixed-height row, instead of a single
/// read-only TextWindow. Hosted via Window.SetFooterContent (see its own doc comment) rather than
/// built by hand -- Initialize mirrors InventoryGridContent.Initialize's own shape exactly,
/// including naming itself as hostWindow.DropTarget, so a drop on the row or either element lands
/// in entityId's inventory.
/// </summary>
public sealed class CurrencyRowContent(
    int entityId,
    InventoryServices inventoryServices,
    World world,
    ContextMenuController contextMenuController,
    ElementPoolService elementPoolService,
    Func<int?> getSecondaryTargetEntityId,
    MapViewState mapViewState,
    // False for the trade window's own two currency footers -- "10 [sprite]"
    // instead of "Gold : 10 [sprite]", the column being too narrow to spare the label.
    bool showLabels = true,
    CurrencyRowButton? rowButton = null,
    bool alwaysStacksAmounts = false) : IElementContent, IContentDropTarget
{
    private readonly CurrencyView _currencyView = inventoryServices.CurrencyView;
    private readonly ShopView _shopView = inventoryServices.ShopView;
    private readonly CurrencyMoves _currencyMoves = new(inventoryServices.CurrencyView, inventoryServices.CurrencyCommands, inventoryServices.ShopCommands);

    public const float Height = 24f;

    /// <summary>The height with each currency on its own row.</summary>
    public const float StackedHeight = Height * 2;

    private const int LargestAmountSharingARow = 9999;

    private Window _hostWindow = null!;
    private CurrencyElement? _goldElement;
    private CurrencyElement? _creditsElement;
    private Button? _rowButtonElement;

    public int EntityId => entityId;

    /// <summary>The height the row needs for the amounts held now: one row, or one per currency when it always stacks or a row with a button that asks for it (CurrencyRowButton.StacksLargeAmounts) holds an amount past four digits.</summary>
    public float RequiredHeight => StacksAmounts ? StackedHeight : Height;

    private bool StacksAmounts =>
        alwaysStacksAmounts ||
        (rowButton is { StacksLargeAmounts: true } &&
         _currencyView.TryGetCurrency(EntityId, out var currency) &&
         (currency.Gold > LargestAmountSharingARow || currency.Credits > LargestAmountSharingARow));

    private readonly InventoryDropTarget _dropTarget = new(entityId);

    /// <summary>A drop anywhere on this row lands in its entity's inventory -- an item as well as currency.</summary>
    public object? DropTargetFor(object payload, Point position) => _dropTarget;

    public void Initialize(Window hostWindow)
    {
        _hostWindow = hostWindow;
        hostWindow.DropTarget = this;

        Reposition(hostWindow.ContentSize.X);
        hostWindow.Resized += (_) => Reposition(hostWindow.ContentSize.X);
    }

    /// <summary>Creates the two elements on first call (when _hostWindow's own ContentSize is already final -- see Window.OnChildrenInitialized), just repositions/resizes them on every later call (the host window's own Resized, e.g. the outer window being drag-resized).</summary>
    private void Reposition(float width)
    {
        var amountsWidth = width - (rowButton?.Width ?? 0f);
        var halfWidth = amountsWidth / 2f;
        var stacksAmounts = StacksAmounts;
        var goldSize = new Vector2(stacksAmounts ? amountsWidth : halfWidth, Height);
        var creditsPosition = stacksAmounts ? new Vector2(0, Height) : new Vector2(halfWidth, 0);
        var creditsSize = new Vector2(stacksAmounts ? amountsWidth : amountsWidth - halfWidth, Height);

        if (_goldElement is null || _creditsElement is null)
        {
            _goldElement = CreateElement(CurrencyType.Gold, new Vector2(0, 0), goldSize);
            _creditsElement = CreateElement(CurrencyType.Credits, creditsPosition, creditsSize);
            if (rowButton is not null)
            {
                _rowButtonElement = CreateRowButton(rowButton, new Vector2(amountsWidth, 0));
            }
        }
        else
        {
            _goldElement.SetRelativePosition(new Vector2(0, 0));
            _goldElement.SetSize(goldSize);
            _creditsElement!.SetRelativePosition(creditsPosition);
            _creditsElement.SetSize(creditsSize);
            _rowButtonElement?.SetRelativePosition(new Vector2(amountsWidth, 0));
        }
    }

    private Button CreateRowButton(CurrencyRowButton definition, Vector2 relativePosition)
    {
        var button = elementPoolService.CreateElement<Button>(_hostWindow, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = new Vector2(definition.Width, Height), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, BorderStyle = BorderStyle.Outset, CanUserFocus = false },
        });
        ApplyState(button, definition.GetState());
        button.Clicked += _ => definition.Pressed();
        _hostWindow.AddChild(button);
        return button;
    }

    private static void ApplyState(Button button, CurrencyRowButtonState state)
    {
        if (button.Text != state.Label)
        {
            button.SetText(state.Label);
        }

        button.Enabled = state.IsEnabled;
        button.IsVisible = state.IsShown;
    }

    private CurrencyElement CreateElement(CurrencyType type, Vector2 relativePosition, Vector2 size)
    {
        var element = elementPoolService.CreateElement<CurrencyElement>(_hostWindow, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        element.Configure(entityId, type, size, showLabels);
        _hostWindow.AddChild(element);
        element.OnRightClicked = clickPosition =>
        {
            var options = BuildCurrencyContextMenu(element);
            if (options.Count > 0)
            {
                contextMenuController.Open(new Vector2(clickPosition.X, clickPosition.Y), options);
            }
        };
        return element;
    }

    public void Update(GameTime gameTime)
    {
        RefreshAmounts();
        if (_rowButtonElement is not null)
        {
            ApplyState(_rowButtonElement, rowButton!.GetState());
        }
    }

    public void DrawContent(GameTime gameTime) { }

    /// <summary>Re-reads the current CurrencyComponent and pushes it into both elements -- no version watcher (Currency has none), the same unconditional-refresh cost the old CurrencyRow.Format paid every Update.</summary>
    private void RefreshAmounts()
    {
        var gold = 0;
        var credits = 0;
        if (_currencyView.TryGetCurrency(EntityId, out var currency))
        {
            gold = currency.Gold;
            credits = currency.Credits;
        }

        _goldElement!.SetAmount(gold);
        _creditsElement!.SetAmount(credits);
    }

    /// <summary>The clicked currency's moves, in the order an item's menu lists them: "Add to trade" or "Remove from trade", "Give" or "Take", and "Drop". Each opens the amounts (StackMove.ToOption), and is disabled while none is held.</summary>
    /// <remarks>
    /// "Add to trade" is offered while a shop is open, on the player's own row and the shop's. "Give" is offered on the
    /// player's row while another window is open beside it, "Take" on that window's, and never on a shop's: Gold given to a
    /// shop is never taken back. "Drop" is offered on the player's row while no shop is open, as for an item.
    /// </remarks>
    private List<DropdownOption> BuildCurrencyContextMenu(CurrencyElement element)
    {
        List<DropdownOption> options = [];
        var currencyType = element.Type;
        var playerEntityId = world.PlayerEntityId;

        if (FindTradeMove(currencyType) is { } tradeMove)
        {
            options.Add(tradeMove.ToOption(inventoryServices.AmountPrompt));
        }

        if (getSecondaryTargetEntityId() is { } secondaryTargetEntityId && secondaryTargetEntityId != playerEntityId)
        {
            if (entityId == playerEntityId)
            {
                options.Add(_currencyMoves.Transfer("Give", playerEntityId, secondaryTargetEntityId, currencyType).ToOption(inventoryServices.AmountPrompt));
            }
            else if (entityId == secondaryTargetEntityId && !_shopView.IsTradingShop(secondaryTargetEntityId))
            {
                options.Add(_currencyMoves.Transfer("Take", secondaryTargetEntityId, playerEntityId, currencyType).ToOption(inventoryServices.AmountPrompt));
            }
        }

        if (entityId == playerEntityId && mapViewState.OpenShopEntityId is null)
        {
            options.Add(_currencyMoves.Drop(inventoryServices.PlayerItemDrops, playerEntityId, currencyType).ToOption(inventoryServices.AmountPrompt));
        }

        return options;
    }

    /// <summary>Staging this row's currency in the open trade, or taking it back out; null with no shop open, or for a row on neither side of it.</summary>
    private StackMove? FindTradeMove(CurrencyType currencyType)
    {
        if (mapViewState.OpenShopEntityId is not { } shopEntityId || mapViewState.ReservedEntityIds is not { } reservedEntityIds)
        {
            return null;
        }

        if (entityId == world.PlayerEntityId)
        {
            return _currencyMoves.AddToTrade(entityId, reservedEntityIds.TradeOfferPlayerEntityId, currencyType);
        }

        if (entityId == shopEntityId)
        {
            return _currencyMoves.AddToTrade(entityId, reservedEntityIds.TradeOfferShopEntityId, currencyType);
        }

        if (entityId == reservedEntityIds.TradeOfferPlayerEntityId)
        {
            return _currencyMoves.RemoveFromTrade(entityId, world.PlayerEntityId, currencyType);
        }

        return entityId == reservedEntityIds.TradeOfferShopEntityId ? _currencyMoves.RemoveFromTrade(entityId, shopEntityId, currencyType) : null;
    }
}
