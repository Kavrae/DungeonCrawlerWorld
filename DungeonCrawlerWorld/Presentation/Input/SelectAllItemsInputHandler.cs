using Microsoft.Xna.Framework.Input;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.Input;

/// <summary>Ctrl+A: selects every listed stack of the item grid under the pointer, else of the one showing the selection.</summary>
/// <remarks>Held back while something takes typed text, so in the search box it selects the text.</remarks>
public sealed class SelectAllItemsInputHandler(PointerState pointerState, UiLayerStack layers, ItemSelection itemSelection) : IUiInputHandler
{
    public void HandleKeys(KeyboardState current, KeyboardState previous, bool isTakingTypedText)
    {
        if (isTakingTypedText || !Element.WasKeyPressed(current, previous, Keys.A) || current.HeldModifiers() != KeyModifiers.Control)
        {
            return;
        }

        (GridUnderPointer() ?? GridShowingSelection())?.SelectEveryListedStack();
    }

    private InventoryGridContent? GridUnderPointer()
    {
        for (var element = pointerState.HoveredElement; element is not null; element = element.ParentElement)
        {
            if (element.DropTarget is InventoryGridContent grid)
            {
                return grid;
            }
        }

        return null;
    }

    private InventoryGridContent? GridShowingSelection()
    {
        if (itemSelection.EntityId is not { } entityId)
        {
            return null;
        }

        foreach (var layer in UiLayerStack.LayersDescending())
        {
            foreach (var root in layers[layer])
            {
                if (FindGridOf(entityId, root) is { } grid)
                {
                    return grid;
                }
            }
        }

        return null;
    }

    private static InventoryGridContent? FindGridOf(int entityId, Element element)
    {
        if (element.DropTarget is InventoryGridContent grid && grid.EntityId == entityId)
        {
            return grid;
        }

        foreach (var child in element.ChildElements)
        {
            if (FindGridOf(entityId, child) is { } childGrid)
            {
                return childGrid;
            }
        }

        return null;
    }
}
