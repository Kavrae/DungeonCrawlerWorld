using Engine.Utilities;

namespace UIEngine.UI;

/// <summary>How long something waits, hovered, before it shows more.</summary>
public enum HoverActionDelay : byte
{
    /// <summary>A short tooltip: a word or a value's breakdown.</summary>
    Immediate,

    /// <summary>A popup large enough to be in the way when it wasn't wanted, after a wait the user can set (HoverDelays.SetDelayedSeconds).</summary>
    Delayed,
}

/// <summary>The hover delays every popup counts against, in updates (HoverTimer).</summary>
public static class HoverDelays
{
    public const float DefaultDelayedSeconds = 1f;

    private const float ImmediateSeconds = 0.4f;

    private static float _delayedSeconds = DefaultDelayedSeconds;

    /// <summary>How many updates in a row something is hovered before it shows more: at least 1, the first update of a hover.</summary>
    public static int FramesFor(HoverActionDelay delay) =>
        System.Math.Max(1, (int)GameTiming.FramesForSeconds(delay == HoverActionDelay.Immediate ? ImmediateSeconds : _delayedSeconds));

    /// <summary>Sets how long HoverActionDelay.Delayed waits, from the next update on.</summary>
    public static void SetDelayedSeconds(float seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        _delayedSeconds = seconds;
    }
}
