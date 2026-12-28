using Microsoft.Xna.Framework;
using UIEngine.Input;
using UIEngine.UI.Content;

namespace Presentation.Input.DragDrop;

/// <summary>Says at the cursor why something the player tries to drag isn't picked up (ItemPickupRule).</summary>
/// <remarks>Only once the press has moved far enough to be a drag, so a click on it says nothing.</remarks>
public sealed class PickupRefusalCursorText(ItemPickupRule itemPickupRule, CursorTextContent cursorText) : IContentDropHandler
{
    public void OnDragStartRefused(object payload)
    {
        if (itemPickupRule.WhyNotPickedUp(payload) is { } reason)
        {
            cursorText.Show(reason);
        }
    }

    /// <summary>Claims nothing: nothing was picked up.</summary>
    public bool TryDrop(object payload, object? dropTarget, Point position) => false;
}
