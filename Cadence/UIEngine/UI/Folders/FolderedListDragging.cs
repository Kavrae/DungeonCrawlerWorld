using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.Input;

namespace UIEngine.UI.Folders;

/// <summary>Dragging a FolderedList's items into, between and out of its folders; registered with UiInputController while the list is shown.</summary>
/// <remarks>
/// A drop makes the same IListFolderEdits.Move a menu option does, and none when every item is already there. Anywhere but
/// this list, another FolderedList included, refuses the drag; everywhere does for items the edits refuse to move
/// (IListFolderEdits.MoveRefusal), the cursor saying why.
/// </remarks>
/// <param name="itemsDraggedWith">What a drag from an item's row takes: the whole selection when the item is selected, else that item alone.</param>
/// <param name="nameOf">What the cursor shows while these items are dragged: the item's name, or how many there are.</param>
/// <param name="dragStarted">Told the item whose row was picked up once its press becomes a drag, never on the press: the host selects it alone unless it is selected already.</param>
public sealed class FolderedListDragging<TItem, TKey> : IContentDropHandler, IContentDropTarget
    where TItem : notnull
    where TKey : notnull
{
    private readonly FolderedList<TItem, TKey> _list;
    private readonly ListFolders<TKey> _folders;
    private readonly IListFolderEdits<TKey> _edits;
    private readonly Func<TItem, TKey> _keyOf;
    private readonly Func<TItem, IReadOnlyList<TItem>> _itemsDraggedWith;
    private readonly Func<IReadOnlyList<TItem>, FormattedText> _nameOf;
    private readonly Action<TItem> _dragStarted;

    /// <summary>Whether the press holding an item has become a drag: OnDragOver is also called for a press held still.</summary>
    private bool _isDragging;

    public FolderedListDragging(FolderedList<TItem, TKey> list, ListFolders<TKey> folders, IListFolderEdits<TKey> edits, Func<TItem, TKey> keyOf, Func<TItem, IReadOnlyList<TItem>> itemsDraggedWith, Func<IReadOnlyList<TItem>, FormattedText> nameOf, Action<TItem> dragStarted)
    {
        _list = list;
        _folders = folders;
        _edits = edits;
        _keyOf = keyOf;
        _itemsDraggedWith = itemsDraggedWith;
        _nameOf = nameOf;
        _dragStarted = dragStarted;
        list.Attach(this);
    }

    /// <summary>The items one drag carries, the one whose row was picked up, and the list they came from; Refusal is why none of them may be moved, null when they may.</summary>
    private sealed record DraggedItems(FolderedListDragging<TItem, TKey> Origin, TItem PickedUp, IReadOnlyList<TKey> Keys, FormattedText? Refusal, FormattedText DragText) : ITextDragPayload;

    private sealed class RowSource(FolderedListDragging<TItem, TKey> dragging, TItem item) : IContentDragSource
    {
        public bool TryBeginContentDrag(Point pressPosition, KeyModifiers modifiers, out ContentDragStart start)
        {
            var items = dragging._itemsDraggedWith(item);
            IReadOnlyList<TKey> keys = [.. items.Select(dragging._keyOf)];
            var refusal = dragging._edits.MoveRefusal(keys);
            start = new ContentDragStart(new DraggedItems(dragging, item, keys, refusal, refusal ?? dragging._nameOf(items)), Vector2.Zero);
            return true;
        }
    }

    /// <summary>What picks item up from a row of the host's own (FolderedList.AddLeadingRows); the list's rows have theirs.</summary>
    public IContentDragSource SourceFor(TItem item) => new RowSource(this, item);

    private bool IsOwn(object payload, out IReadOnlyList<TKey> keys)
    {
        var dragged = payload as DraggedItems;
        keys = dragged?.Keys ?? [];
        return ReferenceEquals(dragged?.Origin, this);
    }

    private bool WouldMove(IReadOnlyList<TKey> keys, FolderPlace place) => keys.Any(key => _folders.FolderOf(key)?.Id != place.FolderId);

    public object? DropTargetFor(object payload, Point position) => IsOwn(payload, out _) && ((DraggedItems)payload).Refusal is null ? _list.PlaceAt(position) : null;

    public void OnDragStarted(object payload)
    {
        if (!IsOwn(payload, out var keys))
        {
            return;
        }

        _isDragging = true;
        var dragged = (DraggedItems)payload;
        _dragStarted(dragged.PickedUp);
        if (dragged.Refusal is null && keys.Any(key => _folders.FolderOf(key) is not null))
        {
            _list.OfferTakeOutRow(keys.Count == 1 ? "Drop here to remove from its folder" : "Drop here to remove from their folders");
        }
    }

    public void OnDragOver(object payload, object? dropTarget, Point position)
    {
        if (!_isDragging || !IsOwn(payload, out var keys))
        {
            return;
        }

        _list.ScrollNearEdge(position);
        _list.Highlight(dropTarget is FolderPlace place && WouldMove(keys, place) ? place : null);
    }

    public void OnDragEnded(object payload)
    {
        if (IsOwn(payload, out _))
        {
            _isDragging = false;
            _list.OfferTakeOutRow(null);
            _list.Highlight(null);
        }
    }

    public bool IsDropRefusedAt(object payload, object? dropTarget, Point position) => IsOwn(payload, out _) && dropTarget is not FolderPlace;

    public bool TryDrop(object payload, object? dropTarget, Point position)
    {
        if (!IsOwn(payload, out var keys) || dropTarget is not FolderPlace place)
        {
            return false;
        }

        if (WouldMove(keys, place))
        {
            _edits.Move(keys, place.FolderId);
        }

        return true;
    }
}
