using Presentation.UI;
using UIEngine.Input;

namespace Presentation.Input;

/// <summary>Every hotbar slot's key, the bar's and the menu sidebar's alike: each presses its slot, as a click on it does, wherever focus is -- and, every frame, writes an activation such a press buffered.</summary>
/// <remarks>
/// A key something else used, or one that goes with text being typed, presses nothing. Whether a press does
/// anything while the game is paused is what the slot holds, not where it sits (ActionTargetingController.HandleHotkeySlotPress).
/// A press made while its action is cooling down is buffered; it is written here once ready
/// (ActionTargetingController.FlushBufferedActivation), not only while the map has focus. Counts the updates a double-tap is
/// timed by (ActionTargetingController.AdvanceInputFrame).
/// </remarks>
public sealed class HotbarKeyInputHandler(ActionTargetingController actionTargeting) : IUiInputHandler
{
    public void HandleKeys(FrameKeys keys)
    {
        actionTargeting.AdvanceInputFrame();
        actionTargeting.HandleHotbarHotkeys(keys);
        actionTargeting.FlushBufferedActivation();
    }
}
