using Engine.Utilities;

namespace UIEngine.Input;

/// <summary>When a held key acts again: after a delay, then at a steady rate until released.</summary>
internal static class KeyRepeat
{
    internal static readonly int InitialDelayFrames = GameTiming.FramesForSeconds(0.4f);
    internal static readonly int IntervalFrames = GameTiming.FramesForSeconds(0.05f);

    /// <summary>Whether a key acts again heldFrames after the frame it was pressed.</summary>
    public static bool IsDueAt(int heldFrames) => heldFrames >= InitialDelayFrames && (heldFrames - InitialDelayFrames) % IntervalFrames == 0;
}
