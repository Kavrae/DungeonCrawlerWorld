using Game.Modules.Currency;
using Game.Modules.Inventory;

namespace Presentation.Input.DragDrop;

/// <summary>
/// Everything an IDragDropResolver needs to decide what a content-drag drop means -- the origin and
/// destination entities (the destination is what an InventoryDropTarget named), and the payload
/// being dragged. Exactly one of
/// StackInstanceIds/CurrencyType is set, from the DragPayload the drag
/// started with; one stack is a list of one.
/// </summary>
internal readonly record struct DragDropContext(
    int OriginEntityId,
    int DestinationEntityId,
    ItemStackInstanceIds? StackInstanceIds,
    CurrencyType? CurrencyType);
