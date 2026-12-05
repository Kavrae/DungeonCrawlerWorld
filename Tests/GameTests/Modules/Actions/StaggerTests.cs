using Engine.ECS.Context;
using Engine.Events;
using Engine.Math;
using Engine.Modules;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Movement;
using Game.Modules.ProcessingTier;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

/// <summary>Drives ActionsModule's own EntityInterruptedEvent subscription (a Stagger), wired by the module build the same way the game wires it.</summary>
[TestClass]
public sealed class StaggerTests
{
    private const uint LockedUntilFrame = 60;

    private static (EcsContext EcsContext, EventBus EventBus, int TargetEntityId) Build()
    {
        var pass = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1)), initialEntityCapacity: 10, initialComponentCapacity: 10);
        var ecsContext = pass.EcsContext;

        var targetEntityId = ecsContext.EntityManager.CreateEntity();
        ecsContext.ComponentManager.Merge(targetEntityId, new ActionLockComponent(currentLockTotalFrames: 60, unlockedAtFrame: LockedUntilFrame));
        return (ecsContext, pass.Context.EventBus, targetEntityId);
    }

    [TestMethod]
    public void Staggered_DuringAWindup_CancelsTheWindupAndKeepsTheLock()
    {
        var (ecsContext, eventBus, targetEntityId) = Build();
        var componentManager = ecsContext.ComponentManager;
        componentManager.Merge(targetEntityId, PendingWindupComponent.ForAction(TestContent.Action(BuiltInActionIds.QuickAttack), TestSelections.At(new Vector3Int(2, 2, 0)), LockedUntilFrame));

        eventBus.Publish(new EntityInterruptedEvent(targetEntityId, ActionSource.Admin, InterruptionCause.Stagger));

        Assert.IsFalse(componentManager.GetPackedPool<PendingWindupComponent>().Has(targetEntityId));
        Assert.AreEqual(LockedUntilFrame, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(targetEntityId).UnlockedAtFrame, "The time the windup already cost is lost, not given back.");
    }

    [TestMethod]
    public void Staggered_WithNoWindup_LeavesTheLockAlone()
    {
        var (ecsContext, eventBus, targetEntityId) = Build();

        eventBus.Publish(new EntityInterruptedEvent(targetEntityId, ActionSource.Admin, InterruptionCause.Stagger));

        Assert.AreEqual(LockedUntilFrame, ecsContext.ComponentManager.GetPackedPool<ActionLockComponent>().GetReadonly(targetEntityId).UnlockedAtFrame);
    }
}
