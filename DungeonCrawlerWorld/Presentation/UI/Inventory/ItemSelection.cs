using UIEngine.Input;
using UIEngine.UI.Selection;

namespace Presentation.UI.Inventory;

/// <summary>The item stacks selected in the grids: one selection in the game, belonging to one inventory at a time.</summary>
/// <remarks>
/// A gesture in another inventory's grid starts a new selection there, so an action on it never means stacks of two
/// inventories at once. Every grid showing the inventory (the Inventory window's tabs) shares it, and a stack a tab or
/// search hides stays selected. The grid decides which stacks may be selected together and lets go of those that left
/// (InventoryGridContent); the selection ends when the window showing it closes.
/// </remarks>
public sealed class ItemSelection
{
    private readonly ListSelection<uint> _stackInstanceIds = new() { Mode = SelectionMode.Multiple };

    /// <summary>The entity whose inventory the selected stacks are in; null with nothing selected.</summary>
    public int? EntityId { get; private set; }

    /// <summary>How many stacks are selected, shown or hidden.</summary>
    public int Count => _stackInstanceIds.Count;

    public bool IsSelected(int entityId, uint stackInstanceId) => EntityId == entityId && _stackInstanceIds.IsSelected(stackInstanceId);

    /// <summary>Whether two or more of entityId's stacks are selected.</summary>
    public bool IsSeveralOf(int entityId) => EntityId == entityId && Count > 1;

    /// <summary>How many of entityId's selected stacks listedStacks doesn't hold.</summary>
    public int HiddenCount(int entityId, IReadOnlyList<uint> listedStacks) => EntityId == entityId ? _stackInstanceIds.HiddenCount(listedStacks) : 0;

    /// <summary>The selected stacks in the order an action takes them: those of listedStacks in its order, then the hidden ones, oldest first.</summary>
    public IReadOnlyList<uint> InActionOrder(IReadOnlyList<uint> listedStacks)
    {
        var listed = _stackInstanceIds.SelectedInOrder(listedStacks).ToList();
        return [.. listed, .. _stackInstanceIds.Selected.Except(listed).Order()];
    }

    /// <summary>A click on entityId's stack with modifiers held (ListSelection.Click), a range running over listedStacks.</summary>
    public void Click(int entityId, uint stackInstanceId, KeyModifiers modifiers, IReadOnlyList<uint> listedStacks)
    {
        BeginIn(entityId);
        _stackInstanceIds.Click(stackInstanceId, modifiers, listedStacks);
        ForgetEntityWhenEmpty();
    }

    /// <summary>A right-click on entityId's stack, before its menu opens: a selected one keeps the selection, any other is selected alone.</summary>
    public void ContextClick(int entityId, uint stackInstanceId)
    {
        BeginIn(entityId);
        _stackInstanceIds.ContextClick(stackInstanceId);
    }

    /// <summary>A drag of entityId's stack begins: a selected one keeps the selection, which is dragged with it, and any other is selected alone, so what is selected is what is carried.</summary>
    public void BeginDrag(int entityId, uint stackInstanceId) => ContextClick(entityId, stackInstanceId);

    /// <summary>Adds every one of entityId's stacks in stackInstanceIds; nothing when there are none.</summary>
    public void SelectAll(int entityId, IReadOnlyList<uint> stackInstanceIds)
    {
        if (stackInstanceIds.Count > 0)
        {
            BeginIn(entityId);
            _stackInstanceIds.SelectAll(stackInstanceIds);
        }
    }

    /// <summary>Lets go of each of entityId's selected stacks that keep refuses.</summary>
    public void Keep(int entityId, Func<uint, bool> keep)
    {
        if (EntityId == entityId)
        {
            _stackInstanceIds.Keep(keep);
            ForgetEntityWhenEmpty();
        }
    }

    public void Clear()
    {
        _stackInstanceIds.Clear();
        EntityId = null;
    }

    /// <summary>Ends the selection if it is of entityId's stacks -- the window showing them closed.</summary>
    public void EndFor(int entityId)
    {
        if (EntityId == entityId)
        {
            Clear();
        }
    }

    private void BeginIn(int entityId)
    {
        if (EntityId != entityId)
        {
            _stackInstanceIds.Clear();
            EntityId = entityId;
        }
    }

    private void ForgetEntityWhenEmpty()
    {
        if (Count == 0)
        {
            Clear();
        }
    }
}
