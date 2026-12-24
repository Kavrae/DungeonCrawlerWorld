using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency;
using Game.Modules.Death;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Modules.Lootboxes;
using Game.Modules.Movement.Components;
using Game.Modules.Shops;

namespace Game.Bootstrap;

/// <summary>Every per-session service that changes game state from outside a system, each holding what it needs so a caller passes only ids and values.</summary>
/// <remarks>Built from the built-in pools, which a game always has. The static rules each one delegates to stay the implementation, since systems call them with pools of their own.</remarks>
/// <param name="playerWalk">The player's walk, which PlayerCommands alone steers and GameViews.PlayerWalk shows.</param>
public sealed class GameCommands(World.World world, GameModuleContext context, PlayerWalk playerWalk)
{
    public InventoryCommands InventoryCommands { get; } = new(context.ComponentManager, context.Items, world);

    public CurrencyCommands CurrencyCommands { get; } = new(context.ComponentManager);

    public ShopCommands ShopCommands { get; } = new(context.ComponentManager, context.Items, context.EventBus, world);

    public HotkeyBindingCommands HotkeyBindingCommands { get; } = new(
        context.ComponentManager,
        context.Items,
        context.EventBus,
        EntityActions.For(context.ComponentManager, context.Actions, context.Definitions));

    public LootboxCommands LootboxCommands { get; } = new(context.LootboxOpener);

    public LootCommands LootCommands { get; } = new(context.ComponentManager, context.Items, world);

    /// <summary>The player putting items and currency down, at once.</summary>
    public ItemDropCommands ItemDropCommands { get; } = new(ItemPilesModule.ItemDropsFor(context), world);

    /// <summary>The player's one pending command and the only writer of the player's step and activation requests.</summary>
    public PlayerCommands PlayerCommands { get; } = new(
        world,
        context.ComponentManager.GetDirectPool<TransformComponent>(),
        context.ComponentManager.GetPackedPool<MovementComponent>(),
        context.ComponentManager.GetPackedPool<ActionLockComponent>(),
        context.ComponentManager.GetPackedPool<PendingActionActivationComponent>(),
        context.ComponentManager.GetPackedPool<PendingItemActivationComponent>(),
        context.ComponentManager.GetPackedPool<PendingWindupComponent>(),
        context.ComponentManager.GetMultiPool<InventoryItemStackComponent>(),
        context.Items,
        context.SimulationClock,
        EntityActions.For(context.ComponentManager, context.Actions, context.Definitions),
        context.TargetResolution,
        context.EventBus,
        playerWalk,
        PlayerAttackRules.For(context),
        context.Toggles);
}
