using Engine.Text;
using Game.Modules.Death;
using Game.Modules.Inventory;
using Game.Spawning;
using Game.Views;
using Game.World;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Presentation.UI.Looting;

/// <summary>The non-player side of looting -- a corpse, or a container such as a treasure chest (lootable while alive) -- with its name, and once it has died its killer and death tick, above a five-column grid.</summary>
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

    protected override IReadOnlyList<FormattedText> BuildSummaryLines() =>
        healthView.TryGetDeath(EntityId, out var death)
            ? [entityNaming.NameOf(EntityId), $"Slain by: {actionSourceNaming.Describe(death.KilledBy, EntityId)}", $"Died at tick: {death.DiedAtFrame}"]
            : [entityNaming.NameOf(EntityId)];

    protected override SummarySubject Subject => new(
        entityNaming.TryGetOnlyItemShown(EntityId, out var item) ? item.Id : null,
        healthView.TryGetDeath(EntityId, out _));

    protected override CurrencyRowButton BuildFooterButton()
    {
        var label = TakeAllLabel.For(_lootCommands, EntityId);
        return new CurrencyRowButton(
            TakeAllButtonWidth,
            () => new CurrencyRowButtonState(label, _lootCommands.CanTakeAll(EntityId, _world.PlayerEntityId)),
            () => _lootCommands.TakeAll(EntityId, _world.PlayerEntityId));
    }
}
