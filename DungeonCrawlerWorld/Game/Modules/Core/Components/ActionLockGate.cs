using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;

namespace Game.Modules.Core.Components;

/// <summary>The one place the shared action lock is read and written. Every gate (Immediate/Delayed activation, consumables) goes through IsBlocked, and every lock through Lock.</summary>
/// <remarks>Deadline-based: locking writes the frame the entity is next free on, and nothing ticks it down (see ActionLockComponent). Both methods therefore need the current simulation frame -- a system passes EngineTime.FrameCount, anything else a SimulationClock.</remarks>
/// <cleanupVersion>1</cleanupVersion>
public static class ActionLockGate
{
    /// <summary>Whether entityId is currently barred from acting. An entity with no ActionLockComponent at all reads as blocked, unchanged from when this was a countdown.</summary>
    public static bool IsBlocked(PackedComponentPool<ActionLockComponent> actionLocks, int entityId, long now) =>
        !actionLocks.TryGetReadonly(entityId, out var actionLock) || IsLocked(in actionLock, now);

    /// <summary>Whether actionLock bars its entity from acting as of now, for a caller that already holds it.</summary>
    public static bool IsLocked(in ActionLockComponent actionLock, long now) => !FrameDeadline.IsReached(actionLock.UnlockedAtFrame, now);

    /// <summary>Locks entityId for framesToWait frames from now. Sets the UI's total alongside the deadline, so a fresh action always resets the fraction's denominator too.</summary>
    /// <remarks>A lock with no duration of its own is the entity's standard lock -- the caller resolves it (StandardActionLockFrames). While the entity is held in place (HoldInPlace), a lock ending before the hold does changes only the lock a cure (EndHold) puts back.</remarks>
    public static void Lock(PackedComponentPool<ActionLockComponent> actionLocks, int entityId, long now, ushort framesToWait)
    {
        using var lockedAction = actionLocks.TryWrite(entityId);
        if (!lockedAction.Found)
        {
            return;
        }

        var unlockedAtFrame = FrameDeadline.After(now, framesToWait);
        if (!FrameDeadline.IsReached(lockedAction.Value.HeldInPlaceUntilFrame, now) && unlockedAtFrame < lockedAction.Value.HeldInPlaceUntilFrame)
        {
            lockedAction.Value.UnlockedWithoutHoldAtFrame = unlockedAtFrame;
            return;
        }

        lockedAction.Value.CurrentLockTotalFrames = framesToWait;
        lockedAction.Value.UnlockedAtFrame = unlockedAtFrame;
    }

    /// <summary>Holds entityId in place for framesToHold frames from now, extending a hold already running, and locks it at least as long: it can't move, a dodge takes no step, and nothing frees its lock sooner (Release included). A FreeCast still works.</summary>
    /// <remarks>A lock already running past the hold's end is kept: being held never shortens one.</remarks>
    /// <returns>Whether the entity has an action lock to hold it by.</returns>
    public static bool HoldInPlace(PackedComponentPool<ActionLockComponent> actionLocks, int entityId, long now, ushort framesToHold)
    {
        using var held = actionLocks.TryWrite(entityId);
        if (!held.Found)
        {
            return false;
        }

        var heldUntilFrame = FrameDeadline.After(now, framesToHold);
        if (FrameDeadline.IsReached(held.Value.HeldInPlaceUntilFrame, now))
        {
            held.Value.UnlockedWithoutHoldAtFrame = held.Value.UnlockedAtFrame;
            held.Value.HeldInPlaceUntilFrame = heldUntilFrame;
        }
        else if (heldUntilFrame > held.Value.HeldInPlaceUntilFrame)
        {
            held.Value.HeldInPlaceUntilFrame = heldUntilFrame;
        }

        if (FrameDeadline.IsReached(held.Value.UnlockedAtFrame, now) || heldUntilFrame > held.Value.UnlockedAtFrame)
        {
            held.Value.CurrentLockTotalFrames = framesToHold;
            held.Value.UnlockedAtFrame = heldUntilFrame;
        }

        return true;
    }

    /// <summary>Ends entityId's hold as of now (what held it was removed: Paralysis cured): the lock goes back to what it would be without the hold -- the lock running when the hold began, or the last one given during it -- and a lock running past the hold's end is kept.</summary>
    public static void EndHold(PackedComponentPool<ActionLockComponent> actionLocks, int entityId, long now)
    {
        using var held = actionLocks.TryWrite(entityId);
        if (!held.Found || FrameDeadline.IsReached(held.Value.HeldInPlaceUntilFrame, now))
        {
            return;
        }

        if (held.Value.UnlockedAtFrame <= held.Value.HeldInPlaceUntilFrame)
        {
            held.Value.UnlockedAtFrame = held.Value.UnlockedWithoutHoldAtFrame;
        }

        held.Value.HeldInPlaceUntilFrame = 0;
        held.Value.UnlockedWithoutHoldAtFrame = 0;
    }

    /// <summary>Whether entityId is held in place as of now (HoldInPlace).</summary>
    public static bool IsHeldInPlace(PackedComponentPool<ActionLockComponent> actionLocks, int entityId, long now) =>
        actionLocks.TryGetReadonly(entityId, out var actionLock) && IsHeldInPlace(in actionLock, now);

    /// <summary>Whether actionLock holds its entity in place as of now, for a caller that already holds it.</summary>
    public static bool IsHeldInPlace(in ActionLockComponent actionLock, long now) => !FrameDeadline.IsReached(actionLock.HeldInPlaceUntilFrame, now);

    /// <summary>Frees entityId from its current lock as of now -- not while it is held in place.</summary>
    public static void Release(PackedComponentPool<ActionLockComponent> actionLocks, int entityId, long now) =>
        Lock(actionLocks, entityId, now, framesToWait: 0);

    /// <summary>Frames left on the current lock, 0 once it has passed -- what the HUD fills divide by CurrentLockTotalFrames.</summary>
    public static int FramesRemaining(in ActionLockComponent actionLock, long now) => FrameDeadline.Remaining(actionLock.UnlockedAtFrame, now);
}
