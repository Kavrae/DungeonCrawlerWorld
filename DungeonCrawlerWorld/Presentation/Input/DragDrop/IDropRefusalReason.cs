using Microsoft.Xna.Framework;

namespace Presentation.Input.DragDrop;

/// <summary>A drop handler that can refuse a drop, and says why.</summary>
/// <remarks>Its IsDropRefusedAt is only whether there is a reason, so the refusal cursor and the text beside it (DragDropArming) can't disagree.</remarks>
public interface IDropRefusalReason
{
    /// <summary>Why payload can't be dropped on dropTarget at position, in the words of DropRefusalText; null when this handler doesn't refuse it.</summary>
    string? DropRefusalReasonAt(object payload, object? dropTarget, Point position);
}
