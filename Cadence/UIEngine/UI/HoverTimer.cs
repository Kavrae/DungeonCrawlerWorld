namespace UIEngine.UI;

/// <summary>Counts how many updates in a row the pointer has been over the same target, for a popup that waits before it shows.</summary>
/// <typeparam name="TTarget">What tells one target from another, in its nullable form: an element, or a value naming a part of one.</typeparam>
/// <remarks>Its owner calls Update every update, and Reset when it stops updating (closed, deactivated), so the next hover waits the whole delay.</remarks>
public sealed class HoverTimer<TTarget>
{
    private TTarget? _target;
    private int _hoveredFrames;

    /// <summary>How many updates target has been hovered for, this one included: 1 when it differs from the last one, 0 when it is null.</summary>
    public int Update(TTarget? target)
    {
        if (target is null)
        {
            Reset();
            return 0;
        }

        if (!EqualityComparer<TTarget?>.Default.Equals(target, _target))
        {
            _target = target;
            _hoveredFrames = 0;
        }

        return ++_hoveredFrames;
    }

    /// <summary>Forgets the target, so hovering it again counts from the start.</summary>
    public void Reset()
    {
        _target = default;
        _hoveredFrames = 0;
    }
}
