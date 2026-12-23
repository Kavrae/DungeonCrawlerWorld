using Game;
using Game.Modules.Actions;

namespace Presentation.UI;

/// <summary>How an activation's timing reads in a details window: one word, and a tooltip saying what it means and how long it takes.</summary>
public static class TimingText
{
    /// <summary>The line for an activation that cancels its user's windup (ActionTiming.CancelsWindup).</summary>
    public const string CancelsWindup = "Cancels your current windup";

    /// <summary>The tooltip over CancelsWindup.</summary>
    public const string CancelsWindupTooltip = "Using it ends a windup you are in the middle of, so you can act again at once.";

    /// <summary>The tooltip over a Delayed activation's windup.</summary>
    public const string WindupTooltip = "How long it takes to land once you start it. You can't act in the meantime.";

    /// <summary>The tooltip over an activation's action lock.</summary>
    public const string ActionLockTooltip = "How long after using it before you can act again.";

    /// <summary>The tooltip over a cooldown that is its user's movement cooldown (ActionTiming.UsesMovementCooldown): Dodge's.</summary>
    public const string MovementCooldownTooltip = "Matches your movement speed.\nCancels current actions and movement.";

    /// <summary>The tooltip over an activation's cooldown.</summary>
    public const string CooldownTooltip = "How long after using it before it can be used again.";

    public static string Word(ActionTimingCategory category) => category switch
    {
        ActionTimingCategory.Immediate => "Immediate",
        ActionTimingCategory.Delayed => "Delayed",
        ActionTimingCategory.FreeCast => "Freecast",
        _ => category.ToString(),
    };

    /// <summary>What category means for whoever uses it.</summary>
    public static string Tooltip(ActionTimingCategory category) => category switch
    {
        ActionTimingCategory.Immediate => "Activates immediately with no windup.",
        ActionTimingCategory.Delayed => "Activates after a set windup. Can be cancelled or interrupted.",
        ActionTimingCategory.FreeCast => "Activates immediately while ignoring the action lock.",
        _ => category.ToString(),
    };

    /// <summary>frames in seconds to two decimal places at most ("0.5s", "0.25s", "5s").</summary>
    public static string Seconds(int frames) => $"{frames / (float)GameFrameRate.FramesPerSecond:0.##}s";
}
