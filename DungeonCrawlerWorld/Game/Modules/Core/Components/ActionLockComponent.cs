using Engine.ECS.Properties;

namespace Game.Modules.Core.Components;

/// <summary>Action-prevention lock shared across all immediate and delayed actions and items. Movement has a cooldown of its own (MovementCooldown); only the hold in place stops a step.</summary>
/// <remarks>
/// A deadline, not a countdown: nothing ticks this down -- readers compare UnlockedAtFrame against
/// the current simulation frame through ActionLockGate, so an entity costs nothing at all while
/// locked, at any processing tier. CurrentLockTotalFrames is kept alongside
/// it purely as the denominator of the UI's "how far through the windup" fraction (see
/// ActionLockContent/HotbarContent/MapWindow's charge fill). How long an entity's standard lock is
/// isn't stored here: it comes from its Dexterity and modifiers (StandardActionLockFrames).
/// </remarks>
/// <param name="currentLockTotalFrames">How long the current lock was set for, in frames -- the denominator UI fills divide by.</param>
/// <param name="unlockedAtFrame">The simulation frame the entity can act again on -- FrameDeadline.After(now, lockFrames). 0 means unlocked.</param>
/// <cleanupVersion>1</cleanupVersion>
[DescribedComponent]
public partial struct ActionLockComponent(ushort currentLockTotalFrames, uint unlockedAtFrame)
{
    [PropertyMeaning(ComponentPropertyMeaningNames.Frames)]
    public ushort CurrentLockTotalFrames { get; set; } = currentLockTotalFrames;

    /// <summary>The simulation frame this entity is free to act again on. Reached (or 0) means unlocked -- see ActionLockGate.IsBlocked.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint UnlockedAtFrame { get; set; } = unlockedAtFrame;

    /// <summary>The simulation frame the entity is no longer held in place on (Paralysis): until then no lock it is given ends sooner, a release included, and a dodge takes no step. Reached (or 0) means not held -- see ActionLockGate.IsHeldInPlace.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint HeldInPlaceUntilFrame { get; set; }

    /// <summary>While held in place, the frame the lock would end on without the hold: what it was when the hold began, then whatever a lock given during the hold set it to (a release included). A cure (ActionLockGate.EndHold) puts it back.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint UnlockedWithoutHoldAtFrame { get; set; }
}
