using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Tests.Fixtures;

/// <summary>Records what the player is asked, and answers with Answer, or cancels while it is null.</summary>
internal sealed class TestAmountPrompt : IAmountPrompt
{
    public List<NumberEntryRequest> Requests { get; } = [];

    public int? Answer { get; set; }

    public void Ask(NumberEntryRequest request, Action<int> accepted)
    {
        Requests.Add(request);
        if (Answer is { } answer)
        {
            accepted(answer);
        }
    }
}
