using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Game.Modules.Core.Components;

namespace Tests.GameTests.Modules.Core.Components;

[TestClass]
public sealed class ActionLockGateTests
{
    private static PackedComponentPool<ActionLockComponent> CreatePool() =>
        new(entityCapacity: 10, initialCapacity: 4,
            static (ref existing, incoming) => existing = incoming);

    private static PackedComponentPool<ActionLockComponent> PoolLockedUntil(uint unlockedAtFrame, ushort totalFrames = 5)
    {
        var pool = CreatePool();
        pool.Add(0, new ActionLockComponent(currentLockTotalFrames: totalFrames, unlockedAtFrame));
        return pool;
    }

    /// <summary>An entity with no lock component at all reads as blocked -- unchanged from when this was a countdown, and what stops a half-built entity from acting.</summary>
    [TestMethod]
    public void IsBlocked_MissingComponent_ReturnsTrue() =>
        Assert.IsTrue(ActionLockGate.IsBlocked(CreatePool(), 0, now: 0));

    [TestMethod]
    public void IsBlocked_BeforeItsUnlockFrame_ReturnsTrue() =>
        Assert.IsTrue(ActionLockGate.IsBlocked(PoolLockedUntil(100), 0, now: 99));

    [TestMethod]
    public void IsBlocked_OnItsUnlockFrame_ReturnsFalse() =>
        Assert.IsFalse(ActionLockGate.IsBlocked(PoolLockedUntil(100), 0, now: 100));

    /// <summary>Nothing ticks the lock down, so a frame long past the deadline has to read as unlocked too -- there is no "stuck at a stale value" state a countdown could leave behind.</summary>
    [TestMethod]
    public void IsBlocked_LongAfterItsUnlockFrame_ReturnsFalse() =>
        Assert.IsFalse(ActionLockGate.IsBlocked(PoolLockedUntil(100), 0, now: 100_000));

    [TestMethod]
    public void IsBlocked_NeverLocked_ReturnsFalse() =>
        Assert.IsFalse(ActionLockGate.IsBlocked(PoolLockedUntil(0, totalFrames: 0), 0, now: 0));

    [TestMethod]
    public void Lock_SetsTheDeadlineRelativeToNow()
    {
        var pool = PoolLockedUntil(0, totalFrames: 0);

        ActionLockGate.Lock(pool, 0, now: 100, framesToWait: 42);

        Assert.AreEqual(142u, pool.GetReadonly(0).UnlockedAtFrame);
        Assert.IsTrue(ActionLockGate.IsBlocked(pool, 0, now: 141));
        Assert.IsFalse(ActionLockGate.IsBlocked(pool, 0, now: 142));
    }

    /// <summary>Lock sets the UI's denominator too -- a fresh action always resets "how much of the lock is left, as a fraction of the whole", not just the deadline.</summary>
    [TestMethod]
    public void Lock_AlsoSetsTotalLockFrames()
    {
        var pool = PoolLockedUntil(0, totalFrames: 10);

        ActionLockGate.Lock(pool, 0, now: 100, framesToWait: 42);

        Assert.AreEqual((ushort)42, pool.GetReadonly(0).CurrentLockTotalFrames);
    }

    [TestMethod]
    public void Lock_MissingComponent_DoesNotThrow() =>
        ActionLockGate.Lock(CreatePool(), 0, now: 0, framesToWait: 42);

    [TestMethod]
    public void FramesRemaining_CountsDownWithoutAnythingTickingIt()
    {
        var actionLock = PoolLockedUntil(100).GetReadonly(0);

        Assert.AreEqual(100, ActionLockGate.FramesRemaining(actionLock, now: 0));
        Assert.AreEqual(1, ActionLockGate.FramesRemaining(actionLock, now: 99));
        Assert.AreEqual(0, ActionLockGate.FramesRemaining(actionLock, now: 100));
        Assert.AreEqual(0, ActionLockGate.FramesRemaining(actionLock, now: 500), "Never negative.");
    }

    [TestMethod]
    public void HoldInPlace_LocksForItsDuration_AndReleaseFreesNothingUntilItEnds()
    {
        var pool = PoolLockedUntil(0);

        ActionLockGate.HoldInPlace(pool, 0, now: 10, framesToHold: 300);
        ActionLockGate.Release(pool, 0, now: 20);

        Assert.IsTrue(ActionLockGate.IsHeldInPlace(pool, 0, now: 20));
        Assert.IsTrue(ActionLockGate.IsBlocked(pool, 0, now: 309), "A release while held leaves the hold's lock.");
        Assert.IsFalse(ActionLockGate.IsBlocked(pool, 0, now: 310));
        Assert.IsFalse(ActionLockGate.IsHeldInPlace(pool, 0, now: 310));
    }

    [TestMethod]
    public void Lock_WhileHeld_NeverEndsSoonerThanTheHold_ButMayEndLater()
    {
        var pool = PoolLockedUntil(0);
        ActionLockGate.HoldInPlace(pool, 0, now: 0, framesToHold: 100);

        ActionLockGate.Lock(pool, 0, now: 10, framesToWait: 30);
        Assert.AreEqual(100u, pool.GetReadonly(0).UnlockedAtFrame);

        ActionLockGate.Lock(pool, 0, now: 10, framesToWait: 200);
        Assert.AreEqual(210u, pool.GetReadonly(0).UnlockedAtFrame);
    }

    [TestMethod]
    public void HoldInPlace_Again_ExtendsTheHold_NeverShortensIt()
    {
        var pool = PoolLockedUntil(0);
        ActionLockGate.HoldInPlace(pool, 0, now: 0, framesToHold: 300);

        ActionLockGate.HoldInPlace(pool, 0, now: 100, framesToHold: 100);
        Assert.AreEqual(300u, pool.GetReadonly(0).HeldInPlaceUntilFrame);

        ActionLockGate.HoldInPlace(pool, 0, now: 250, framesToHold: 300);
        Assert.AreEqual(550u, pool.GetReadonly(0).HeldInPlaceUntilFrame);
        Assert.AreEqual(550u, pool.GetReadonly(0).UnlockedAtFrame);
    }

    [TestMethod]
    public void HoldInPlace_KeepsALockAlreadyRunningPastItsEnd()
    {
        var pool = PoolLockedUntil(600, totalFrames: 600);

        ActionLockGate.HoldInPlace(pool, 0, now: 100, framesToHold: 300);

        Assert.AreEqual(400u, pool.GetReadonly(0).HeldInPlaceUntilFrame);
        Assert.AreEqual(600u, pool.GetReadonly(0).UnlockedAtFrame);
        Assert.AreEqual((ushort)600, pool.GetReadonly(0).CurrentLockTotalFrames);
    }

    [TestMethod]
    public void HoldInPlace_WithNoActionLock_HoldsNothing()
    {
        Assert.IsFalse(ActionLockGate.HoldInPlace(CreatePool(), 0, now: 0, framesToHold: 300));
    }

    [TestMethod]
    public void EndHold_FreesTheLockTheHoldSet_AtOnce()
    {
        var pool = PoolLockedUntil(0);
        ActionLockGate.HoldInPlace(pool, 0, now: 0, framesToHold: 300);

        ActionLockGate.EndHold(pool, 0, now: 50);

        Assert.IsFalse(ActionLockGate.IsHeldInPlace(pool, 0, now: 50));
        Assert.IsFalse(ActionLockGate.IsBlocked(pool, 0, now: 50));
    }

    [TestMethod]
    public void EndHold_PutsBackTheLockRunningWhenTheHoldBegan()
    {
        var pool = PoolLockedUntil(200);
        ActionLockGate.HoldInPlace(pool, 0, now: 100, framesToHold: 300);

        ActionLockGate.EndHold(pool, 0, now: 150);

        Assert.AreEqual(200u, pool.GetReadonly(0).UnlockedAtFrame, "A Stagger's lock under the hold still runs once it is cured.");
    }

    [TestMethod]
    public void EndHold_PutsBackTheLastLockGivenDuringTheHold_AReleaseIncluded()
    {
        var pool = PoolLockedUntil(200);
        ActionLockGate.HoldInPlace(pool, 0, now: 100, framesToHold: 300);
        ActionLockGate.Lock(pool, 0, now: 110, framesToWait: 50);
        Assert.AreEqual(400u, pool.GetReadonly(0).UnlockedAtFrame);
        ActionLockGate.EndHold(pool, 0, now: 120);
        Assert.AreEqual(160u, pool.GetReadonly(0).UnlockedAtFrame);

        ActionLockGate.HoldInPlace(pool, 0, now: 130, framesToHold: 300);
        ActionLockGate.Release(pool, 0, now: 140);
        ActionLockGate.EndHold(pool, 0, now: 150);
        Assert.IsFalse(ActionLockGate.IsBlocked(pool, 0, now: 150));
    }

    [TestMethod]
    public void EndHold_KeepsALockRunningPastTheHold()
    {
        var pool = PoolLockedUntil(0);
        ActionLockGate.HoldInPlace(pool, 0, now: 0, framesToHold: 300);
        ActionLockGate.Lock(pool, 0, now: 10, framesToWait: 500);

        ActionLockGate.EndHold(pool, 0, now: 50);

        Assert.IsFalse(ActionLockGate.IsHeldInPlace(pool, 0, now: 50));
        Assert.AreEqual(510u, pool.GetReadonly(0).UnlockedAtFrame);
    }
}
