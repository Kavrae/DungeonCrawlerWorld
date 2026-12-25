using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Presentation.UI.Inventory;

/// <summary>Asks for a number in a NumberEntryPopup in the middle of the screen.</summary>
/// <remarks>A menu window, so the game holds still while it is open.</remarks>
public sealed class AmountPrompt(ElementPoolService elementPoolService, UiLayerStack layers, Vector2 screenSize) : IAmountPrompt
{
    /// <summary>Raised with the number box as a prompt opens, for whoever moves the focus.</summary>
    public event Action<Element>? Opened;

    /// <summary>Raised as a prompt closes, answered or not.</summary>
    public event Action? Closed;

    public void Ask(NumberEntryRequest request, Action<int> accepted)
    {
        var popup = NumberEntryPopup.Show(elementPoolService, layers, new Rectangle(0, 0, (int)screenSize.X, (int)screenSize.Y), request, accepted);
        popup.Closed += _ => Closed?.Invoke();
        Opened?.Invoke(popup.NumberBox);
    }
}
