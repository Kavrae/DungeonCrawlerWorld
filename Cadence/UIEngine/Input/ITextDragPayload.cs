using Engine.Text;

namespace UIEngine.Input;

/// <summary>A content drag's payload that is shown as text at the cursor while it is held (TextDragGhostContent).</summary>
public interface ITextDragPayload
{
    /// <summary>What is dragged: an item's name, or how many items.</summary>
    FormattedText DragText { get; }
}
