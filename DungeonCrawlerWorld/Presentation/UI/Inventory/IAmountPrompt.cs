using UIEngine.UI;

namespace Presentation.UI.Inventory;

/// <summary>Asks the player for a number: how much of a stack to move.</summary>
public interface IAmountPrompt
{
    /// <summary>Asks request; accepted gets the number if the player confirms one, and nothing runs if they cancel.</summary>
    void Ask(NumberEntryRequest request, Action<int> accepted);
}
