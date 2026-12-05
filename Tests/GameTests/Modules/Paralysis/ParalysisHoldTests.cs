using Engine.ECS.Context;
using Engine.Math;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Paralysis;
using Game.Modules.StatusEffects;
using Game.World;

namespace Tests.GameTests.Modules.Paralysis;

/// <summary>Paralysis's hold as the module build wires it: ActionsModule cancelling a windup on EntityInterruptedEvent (HeldInPlace), and a cure ending the hold.</summary>
[TestClass]
public sealed class ParalysisHoldTests
{
    private const uint WindupLockedUntilFrame = 60;

    private static (EcsContext EcsContext, GameModuleContext Context, int EntityId) Build(uint unlockedAtFrame)
    {
        var pass = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1)), initialEntityCapacity: 10, initialComponentCapacity: 10);
        var entityId = pass.EcsContext.EntityManager.CreateEntity();
        pass.EcsContext.ComponentManager.Merge(entityId, new ActionLockComponent(currentLockTotalFrames: 60, unlockedAtFrame: unlockedAtFrame));
        return (pass.EcsContext, pass.Context, entityId);
    }

    private static void Paralyse(EcsContext ecsContext, GameModuleContext context, int entityId) =>
        ParalysisEffects.Apply(ecsContext.ComponentManager, entityId, ActionSource.Admin, now: 0, context.EventBus, context.PlayerQuery);

    [TestMethod]
    public void Paralysed_DuringAWindup_CancelsTheWindup_AndHoldsItInPlace()
    {
        var (ecsContext, context, entityId) = Build(WindupLockedUntilFrame);
        var componentManager = ecsContext.ComponentManager;
        componentManager.Merge(entityId, PendingWindupComponent.ForAction(TestContent.Action(BuiltInActionIds.QuickAttack), TestSelections.At(new Vector3Int(2, 2, 0)), WindupLockedUntilFrame));

        Paralyse(ecsContext, context, entityId);

        Assert.IsFalse(componentManager.GetPackedPool<PendingWindupComponent>().Has(entityId), "A paralysed entity acts on nothing it began before.");
        Assert.AreEqual((uint)ParalysisEffects.DurationFrames, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(entityId).UnlockedAtFrame);
    }

    [TestMethod]
    public void Cured_EndsTheHold_AndFreesTheLockItSet()
    {
        var (ecsContext, context, entityId) = Build(unlockedAtFrame: 0);
        var actionLocks = ecsContext.ComponentManager.GetPackedPool<ActionLockComponent>();
        Paralyse(ecsContext, context, entityId);
        Assert.IsTrue(context.StatusEffectAppliers.TryGet(StatusEffectType.Paralysis, out var paralysis));

        Assert.IsTrue(paralysis.RemoveAllStacks(entityId, now: 0));

        Assert.IsFalse(ActionLockGate.IsHeldInPlace(actionLocks, entityId, now: 0));
        Assert.IsFalse(ActionLockGate.IsBlocked(actionLocks, entityId, now: 0), "Cured, it can move and act at once.");
    }
}
