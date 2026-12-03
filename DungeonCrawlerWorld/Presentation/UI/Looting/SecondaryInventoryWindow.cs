using Game.Modules.Death;
using Game.Modules.Inventory;
using Game.Spawning;
using Game.Views;
using Game.World;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Presentation.UI.Looting;

/// <summary>The non-player side of looting -- a corpse, or a container such as a treasure chest (lootable while alive) -- with its name, killer and death tick above a five-column grid.</summary>
/// <remarks>
/// No tabs, sort or filter (TODO.md "Corpse looting"). Holds at most its InventoryCapacity.StackCapacityOf stacks,
/// which the header counts against; the grid's four rows fit MaxNonPlayerStackCount and scroll past it (ContainerInventoryWindow has the shared layout rules).
/// </remarks>
public sealed class SecondaryInventoryWindow(
    ElementServices services,
    InventoryServices inventoryServices,
    World world,
    ContextMenuController contextMenuController,
    MapViewState mapViewState,
    EntityNaming entityNaming,
    HealthView healthView,
    ActionSourceNaming actionSourceNaming)
    : ContainerInventoryWindow(services, inventoryServices, world, contextMenuController, mapViewState)
{
    private const float TakeAllButtonWidth = 64f;

    private readonly LootCommands _lootCommands = inventoryServices.LootCommands;
    private readonly InventoryView _inventoryView = inventoryServices.InventoryView;
    private readonly World _world = world;

    /// <summary>Five plain cells, the "2x5" shape a ten-item corpse reads as.</summary>
    protected override int GridColumns => 5;

    protected override float GridCellWidth => InventoryGridContent.CellSize.X;

    protected override int MinimumGridRows => 2;

    protected override int MaximumGridRows => InventoryCapacity.MaxNonPlayerStackCount / GridColumns;

    protected override int? StackCapacity => _inventoryView.StackCapacityOf(EntityId);

    protected override IReadOnlyList<string> BuildSummaryLines() =>
        [entityNaming.NameOf(EntityId), $"Slain by: {ResolveKillerName()}", $"Died at tick: {ResolveDiedAtFrame()}"];

    protected override CurrencyRowButton BuildFooterButton() => new(
        TakeAllLabel.For(_lootCommands, EntityId),
        TakeAllButtonWidth,
        () => _lootCommands.CanTakeAll(EntityId, _world.PlayerEntityId),
        () => _lootCommands.TakeAll(EntityId, _world.PlayerEntityId));

    private string ResolveKillerName() =>
        healthView.TryGetDeath(EntityId, out var death)
            ? actionSourceNaming.Describe(death.KilledBy, EntityId)
            : "Unknown";

    private long ResolveDiedAtFrame() => healthView.TryGetDeath(EntityId, out var death) ? death.DiedAtFrame : 0;
}
