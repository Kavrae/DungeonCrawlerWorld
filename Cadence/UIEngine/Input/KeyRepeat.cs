using Engine.Utilities;
using Microsoft.Xna.Framework.Input;

namespace UIEngine.Input;

/// <summary>Decides when a held key acts again: when first pressed, after a delay, then at a steady rate until released.</summary>
/// <remarks>Ask once a frame for each key that repeats, whether or not its action can run, so how long each has been held stays right.</remarks>
internal sealed class KeyRepeat
{
    internal static readonly int InitialDelayFrames = GameTiming.FramesForSeconds(0.4f);
    internal static readonly int IntervalFrames = GameTiming.FramesForSeconds(0.05f);

    private readonly Dictionary<Keys, int> _heldFramesByKey = [];

    /// <summary>Whether key acts this frame.</summary>
    public bool ShouldFire(Keys key, KeyboardState keyboardState)
    {
        if (!keyboardState.IsKeyDown(key))
        {
            _heldFramesByKey.Remove(key);
            return false;
        }

        if (!_heldFramesByKey.TryGetValue(key, out var heldFrames))
        {
            _heldFramesByKey[key] = 0;
            return true;
        }

        heldFrames++;
        _heldFramesByKey[key] = heldFrames;
        return heldFrames >= InitialDelayFrames && (heldFrames - InitialDelayFrames) % IntervalFrames == 0;
    }

    /// <summary>Forgets every held key, as when the control asking loses focus.</summary>
    public void Clear() => _heldFramesByKey.Clear();
}
