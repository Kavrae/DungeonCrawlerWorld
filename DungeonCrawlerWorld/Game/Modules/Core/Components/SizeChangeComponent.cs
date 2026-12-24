using Engine.ECS.Components;
using Engine.ECS.Properties;

namespace Game.Modules.Core.Components;

/// <summary>Which way a size change goes.</summary>
public enum SizeChangeDirection : byte
{
    /// <summary>One tile longer each way, or no longer Tiny for an entity that is.</summary>
    Grow,

    /// <summary>One tile shorter each way, or Tiny for an entity of a single tile.</summary>
    Shrink,
}

/// <summary>A footprint changed for a while: what was added to the entity's own size, taken off again on ExpiresAtFrame.</summary>
/// <remarks>A Packed pool: an entity has one size change at a time. Written only through SizeChanges, and a scheduled timer SizeChangeExpirySystem ends.</remarks>
[DescribedComponent]
public partial struct SizeChangeComponent(SizeChangeDirection direction, sbyte addedColumns, sbyte addedRows, bool changesTiny, uint expiresAtFrame) : IScheduledTimer
{
    private uint _timerWheelMark;

    [ReadOnlyProperty]
    public SizeChangeDirection Direction { get; init; } = direction;

    /// <summary>How many columns of the footprint are the change's: negative for a shrunk one.</summary>
    [ReadOnlyProperty]
    public sbyte AddedColumns { get; init; } = addedColumns;

    /// <summary>How many rows of the footprint are the change's: negative for a shrunk one.</summary>
    [ReadOnlyProperty]
    public sbyte AddedRows { get; init; } = addedRows;

    /// <summary>Whether the change is to being Tiny rather than to the footprint: a single-tile entity shrunk to Tiny, or a Tiny one grown out of it.</summary>
    [ReadOnlyProperty]
    public bool ChangesTiny { get; init; } = changesTiny;

    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint ExpiresAtFrame { get; set; } = expiresAtFrame;

    uint IScheduledTimer.NextTickFrame { readonly get => ExpiresAtFrame; set => ExpiresAtFrame = value; }

    uint IScheduledTimer.TimerWheelMark { readonly get => _timerWheelMark; set => _timerWheelMark = value; }
}
