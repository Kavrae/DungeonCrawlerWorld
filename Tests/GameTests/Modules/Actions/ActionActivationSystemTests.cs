using Game.Effects;
using Game.Effects.Entries;
using Engine.Tags;
using Game.Tags;
using Engine.ECS.Entities;
using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.AbilityScores;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Actions.Systems;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.Mana.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.Modules.Paralysis;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatusEffects;
using Game.World;
using Game.Blueprints;

namespace Tests.GameTests.Modules.Actions;

[TestClass]
public sealed class ActionActivationSystemTests
{
    private const int CasterEntityId = 1;
    private const int TargetEntityId = 2;
    private static readonly Guid ImmediateActionId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DelayedActionId = new("22222222-2222-2222-2222-222222222222");
    private static readonly Guid FreeCastActionId = new("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ImmediateWithCooldownActionId = new("44444444-4444-4444-4444-444444444444");
    private static readonly Guid DelayedWithCooldownActionId = new("55555555-5555-5555-5555-555555555555");
    private static readonly Guid ImmediateWithManaCostActionId = new("66666666-6666-6666-6666-666666666666");
    private static readonly Guid FreeCastWithManaCostActionId = new("77777777-7777-7777-7777-777777777777");
    private static readonly Guid ImmediateWithActivationEffectsActionId = new("2b9d4e61-7c3a-4f58-9e12-6a8f0c5d3b47");
    private static readonly Guid DelayedWithActivationEffectsActionId = new("8e1c5a93-4d27-4b6f-a0e8-3f9b7d2c6a15");
    private static readonly Guid FreeCastCancellingWindupActionId = new("88888888-8888-8888-8888-888888888888");
    private static readonly Guid ImmediateStandardLockActionId = new("5f2a7c19-3e84-4d06-b1c9-8d4e6a20f7b3");
    private static readonly Guid DodgeTimedActionId = new("c3d81f4a-62b7-4e09-9a5d-17e4b8f2c360");
    private static readonly Vector3Int TargetTile = new(5, 5, 0);

    private sealed class FakeMapQuery : IMapQuery
    {
        private readonly Dictionary<(int, int, int), int> _occupantByPosition = [];

        public MapBounds Bounds { get; } = new(0, 0, 100, 100, 1);
        public bool IsOnMap(Vector3Int position) => true;
        public bool IsBlocking(int entityId) => true;

        public void SetOccupant(Vector3Int position, int entityId) => _occupantByPosition[(position.X, position.Y, position.Z)] = entityId;

        public int GetEntityIdAt(Vector3Int position) =>
            _occupantByPosition.TryGetValue((position.X, position.Y, position.Z), out var id) ? id : -1;

        public IReadOnlyList<int> GetOccupantEntityIdsAt(Vector3Int position) =>
            GetEntityIdAt(position) is var entityId && entityId != -1 ? [entityId] : [];

        public ReadOnlySpan<int> GetOccupantEntityIdSpanAt(Vector3Int position) =>
            GetEntityIdAt(position) is var entityId && entityId != -1 ? new[] { entityId } : [];
    }

    /// <summary>Never rolls a crit -- NextDouble always returns 1.0, comfortably above any crit chance -- so damage-amount assertions here stay deterministic.</summary>
    private static (ActionActivationSystem System, ComponentManager ComponentManager, ActionCatalog Catalog, FakeMapQuery MapQuery) Build()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        TestTransforms.Set(componentManager, CasterEntityId, new TransformComponent(new Vector3Int(1, 1, 0), new Vector2Byte(1, 1)));

        var mapQuery = new FakeMapQuery();
        var eventBus = new EventBus();
        var mathUtility = new MathUtility();
        var damageEffects = new Effect[] { new([new DirectDamage(GameTags.DamagePhysical, 0, 0)]) };
        var targeting = new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 10);

        var actionCatalog = new ActionCatalog();
        actionCatalog.Register(new ActionDefinition(
            ImmediateActionId, "Test Immediate Attack", null, "#", default, [], damageEffects,
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        actionCatalog.Register(new ActionDefinition(
            DelayedActionId, "Test Delayed Attack", null, "#", default, [], damageEffects,
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 30, CooldownFrames: null))));
        actionCatalog.Register(new ActionDefinition(
            FreeCastActionId, "Test FreeCast Bolt", null, "#", default, [], damageEffects,
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.FreeCast, ActionLockFrames: 0, CooldownFrames: 40))));
        actionCatalog.Register(new ActionDefinition(
            ImmediateWithCooldownActionId, "Test Immediate Attack With Cooldown", null, "#", default, [], damageEffects,
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 10, CooldownFrames: 200))));
        actionCatalog.Register(new ActionDefinition(
            DelayedWithCooldownActionId, "Test Delayed Attack With Cooldown", null, "#", default, [], damageEffects,
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 30, CooldownFrames: 150))));
        actionCatalog.Register(new ActionDefinition(
            ImmediateWithManaCostActionId, "Test Immediate Spell", null, "#", default, [], damageEffects,
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null)))
        {
            ActivationEffects = [new Effect([new ManaDrain(5)])],
        });
        actionCatalog.Register(new ActionDefinition(
            FreeCastWithManaCostActionId, "Test FreeCast Spell", null, "#", default, [], damageEffects,
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.FreeCast, ActionLockFrames: 0, CooldownFrames: null)))
        {
            ActivationEffects = [new Effect([new ManaDrain(5)])],
        });
        actionCatalog.Register(new ActionDefinition(
            ImmediateStandardLockActionId, "Test Immediate Attack With The Caster's Lock", null, "#", default, [], damageEffects,
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.Immediate))));
        actionCatalog.Register(new ActionDefinition(
            FreeCastCancellingWindupActionId, "Test Windup-Cancelling FreeCast", null, "#", default, [], [Effect.None],
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.FreeCast, CooldownFrames: 40, CancelsWindup: true))));
        actionCatalog.Register(new ActionDefinition(
            DodgeTimedActionId, "Test Dodge-Timed FreeCast", null, "#", default, [], [Effect.None],
            new SpellActivator(targeting, new ActionTiming(ActionTimingCategory.FreeCast, CancelsWindup: true, UsesMovementCooldown: true))));

        actionCatalog.Register(new ActionDefinition(
            ImmediateWithActivationEffectsActionId, "Test Immediate Attack Draining Its User", null, "#", default, [], damageEffects,
            new DirectAction(targeting, new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null)))
        {
            ActivationEffects = [new Effect([new ManaDrain(3)])],
        });
        actionCatalog.Register(new ActionDefinition(
            DelayedWithActivationEffectsActionId, "Test Delayed Attack Draining Its User", null, "#", default, [], damageEffects,
            new DirectAction(targeting, new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 30, CooldownFrames: null)))
        {
            ActivationEffects = [new Effect([new ManaDrain(3)])],
        });

        var system = TestSystems.ActionActivationSystem(
            componentManager.GetPackedPool<PendingActionActivationComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            ActionsOf(componentManager, actionCatalog),
            componentManager.GetPackedPool<PendingWindupComponent>(),
            componentManager.GetPackedPool<SimpleHealthComponent>(),
            mapQuery,
            eventBus,
            mathUtility,
            playerQuery: null,
            new StatusEffectApplierRegistry(),
            componentManager,
            new EntityKeys(),
            componentManager.GetMultiPool<StatModifierComponent>(),
            componentManager.GetPackedPool<DeadComponent>(),
            componentManager.GetPackedPool<ManaComponent>(),
            componentManager.GetPackedPool<AbilityScoresComponent>());

        return (system, componentManager, actionCatalog, mapQuery);
    }

    private static EntityActions ActionsOf(ComponentManager componentManager, ActionCatalog actionCatalog) =>
        EntityActions.For(componentManager, actionCatalog, new BlueprintRegistry());

    /// <summary>Grants an action whose Override pins the catalog action's physical damage to a fixed flat value (no Override for 0, which some fixture actions deal none of), mirroring how a real race grant (see ActionOverrideEffects) makes damage deterministic instead of rolling MinFlatDamage..MaxFlatDamage (0..0 for every test fixture action here).</summary>
    /// <param name="cooldownFramesRemaining">Cooldown still running as of frame 0 -- the frame every test here runs at (`default` EngineTime) unless it says otherwise.</param>
    private static void GrantAction(ComponentManager componentManager, ActionCatalog actionCatalog, int entityId, Guid actionId, ushort damageAmount, ushort cooldownFramesRemaining = 0)
    {
        actionCatalog.TryGet(actionId, out var baseAction);
        componentManager.Merge(entityId, new ActionInstanceComponent(actionId, damageAmount == 0 ? null : ActionOverrideEffects.OverrideFlatDamage(baseAction!, GameTags.DamagePhysical, damageAmount)));

        if (cooldownFramesRemaining > 0)
        {
            ActionsOf(componentManager, actionCatalog).SetCooldown(entityId, actionId, cooldownFramesRemaining, now: 0);
        }
    }

    private static float ManaOf(ComponentManager componentManager, int entityId) =>
        componentManager.GetPackedPool<ManaComponent>().TryGetReadonly(entityId, out var mana) ? mana.CurrentMana : -1f;

    private static float HealthOf(ComponentManager componentManager, int entityId) =>
        componentManager.GetPackedPool<SimpleHealthComponent>().TryGetReadonly(entityId, out var health) ? health.CurrentHealth : -1f;

    /// <summary>Frames of cooldown left on the action as of <paramref name="now"/> (frame 0 by default, matching GrantAction).</summary>
    private static ushort CooldownOf(ComponentManager componentManager, ActionCatalog actionCatalog, int entityId, Guid actionId, long now = 0) =>
        (ushort)ActionsOf(componentManager, actionCatalog).CooldownFramesRemaining(entityId, actionId, now);

    /// <summary>A cooldown is a deadline relative to the frame the action fired on, not a count from 0 -- the property the old frames-remaining field got for free and a deadline has to get right.</summary>
    [TestMethod]
    public void FreeCast_CooldownRunsFromTheFrameItFired()
    {
        const long firedOnFrame = 500;
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, FreeCastActionId, 20);
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(FreeCastActionId, TestSelections.At(TargetTile)));

        system.Update(new EngineTime(default, default, false, firedOnFrame), 0);

        Assert.AreEqual((ushort)40, CooldownOf(componentManager, actionCatalog, CasterEntityId, FreeCastActionId, now: firedOnFrame), "40 frames left on the frame it fired.");
        Assert.AreEqual((ushort)1, CooldownOf(componentManager, actionCatalog, CasterEntityId, FreeCastActionId, now: firedOnFrame + 39), "Still running on its 40th frame.");
        Assert.AreEqual((ushort)0, CooldownOf(componentManager, actionCatalog, CasterEntityId, FreeCastActionId, now: firedOnFrame + 40), "Ready 40 frames after it fired.");
    }

    [TestMethod]
    public void Immediate_NotBlocked_AppliesDamageAndLocksAndConsumesRequest()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        DamageAssert.HealthAfterDamage(startingHealth: 100, expectedNormalDamage: 15, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(CasterEntityId));
    }

    [TestMethod]
    public void Immediate_NoLockOfItsOwn_LocksForTheCastersDexterityAndActionLockModifiers()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateStandardLockActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        AbilityScoreEffects.Grant(componentManager, CasterEntityId, AbilityScoreType.Dexterity, 300);
        StatModifierEffects.Apply(componentManager, CasterEntityId, StatModifierTarget.ActionLockFrames, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff,
            canModify: false, magnitude: 1f, FrameDeadline.Never, ActionSource.Admin);
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateStandardLockActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame, "Dexterity 300 is 15 frames, doubled by the modifier.");
    }

    [TestMethod]
    [DataRow(false, 15u, DisplayName = "At rest")]
    [DataRow(true, 35u, DisplayName = "Twenty frames left of a step")]
    public void ADodge_AddsOneStepToWhatIsLeft_AndLeavesTheActionLockAlone(bool isMidStep, uint expectedEndFrame)
    {
        var (system, componentManager, actionCatalog, _) = Build();
        var movements = componentManager.GetPackedPool<MovementComponent>();
        movements.Add(CasterEntityId, new MovementComponent(null, null));
        if (isMidStep)
        {
            MovementCooldown.StartStep(movements, CasterEntityId, now: 0, stepFrames: 20);
        }

        GrantAction(componentManager, actionCatalog, CasterEntityId, DodgeTimedActionId, 0);
        AbilityScoreEffects.Grant(componentManager, CasterEntityId, AbilityScoreType.Dexterity, 300);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 50, unlockedAtFrame: 50));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(DodgeTimedActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(expectedEndFrame, movements.GetReadonly(CasterEntityId).CooldownEndsAtFrame, "Dexterity 300 is a 15-frame step.");
        Assert.AreEqual(MovementCooldownCause.Dodge, movements.GetReadonly(CasterEntityId).CooldownCause);
        Assert.AreEqual(50u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame, "A dodge no longer frees an attack's lock.");
    }

    [TestMethod]
    public void ADodge_DuringAWindup_CancelsItAndOwesOnlyItsOwnStep()
    {
        var (system, componentManager, actionCatalog, _) = Build();
        var movements = componentManager.GetPackedPool<MovementComponent>();
        movements.Add(CasterEntityId, new MovementComponent(null, null));
        GrantAction(componentManager, actionCatalog, CasterEntityId, DodgeTimedActionId, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        Windups.Begin(componentManager.GetPackedPool<ActionLockComponent>(), movements, componentManager.GetPackedPool<PendingWindupComponent>(), CasterEntityId, now: 0, lockFrames: 120,
            PendingWindupComponent.ForAction(actionCatalog.Get(DelayedActionId), TestSelections.At(TargetTile), readyAtFrame: 0));
        Assert.AreEqual(120u, movements.GetReadonly(CasterEntityId).HeldByWindupUntilFrame, "A windup holds its user still until it resolves.");
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(DodgeTimedActionId, TestSelections.At(TargetTile)));

        system.Update(new EngineTime(default, default, false, 5), 0);

        Assert.IsFalse(componentManager.GetPackedPool<PendingWindupComponent>().Has(CasterEntityId));
        Assert.IsFalse(ActionLockGate.IsBlocked(componentManager.GetPackedPool<ActionLockComponent>(), CasterEntityId, now: 5));
        Assert.AreEqual(35u, movements.GetReadonly(CasterEntityId).CooldownEndsAtFrame);
        Assert.AreEqual(0u, movements.GetReadonly(CasterEntityId).HeldByWindupUntilFrame);
    }

    [TestMethod]
    [DataRow(10, 90u, DisplayName = "A windup shorter than what is left of the step")]
    [DataRow(200, 90u, DisplayName = "A longer one")]
    public void AWindupStartedMidStep_ThenCancelled_NeverShortensTheStep(int windupFrames, uint stepEndsAtFrame)
    {
        var (_, componentManager, actionCatalog, _) = Build();
        var movements = componentManager.GetPackedPool<MovementComponent>();
        var actionLocks = componentManager.GetPackedPool<ActionLockComponent>();
        var windups = componentManager.GetPackedPool<PendingWindupComponent>();
        movements.Add(CasterEntityId, new MovementComponent(null, null));
        MovementCooldown.StartStep(movements, CasterEntityId, now: 0, stepFrames: 90);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        Windups.Begin(actionLocks, movements, windups, CasterEntityId, now: 5, lockFrames: (ushort)windupFrames,
            PendingWindupComponent.ForAction(actionCatalog.Get(DelayedActionId), TestSelections.At(TargetTile), readyAtFrame: 0));
        Assert.IsFalse(MovementCooldown.MayStep(movements, actionLocks, CasterEntityId, System.Math.Max(stepEndsAtFrame - 1, 5 + windupFrames)));
        Assert.IsTrue(WindupCancel.TryCancelAndRelease(windups, actionLocks, movements, CasterEntityId, now: 6));

        Assert.IsFalse(MovementCooldown.MayStep(movements, actionLocks, CasterEntityId, stepEndsAtFrame - 1));
        Assert.IsTrue(MovementCooldown.MayStep(movements, actionLocks, CasterEntityId, stepEndsAtFrame));
        Assert.IsFalse(ActionLockGate.IsBlocked(actionLocks, CasterEntityId, now: 6));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "Step")]
    [DataRow(true, DisplayName = "Dodge")]
    public void Immediate_GoesDuringAStepOrADodge_AndLeavesTheMovementCooldownAlone(bool isDodge)
    {
        var (system, componentManager, actionCatalog, _) = Build();
        var movements = componentManager.GetPackedPool<MovementComponent>();
        movements.Add(CasterEntityId, new MovementComponent(null, null));
        if (isDodge)
        {
            MovementCooldown.AddDodge(movements, CasterEntityId, now: 0, stepFrames: 20);
        }
        else
        {
            MovementCooldown.StartStep(movements, CasterEntityId, now: 0, stepFrames: 20);
        }

        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateActionId, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateActionId, TestSelections.At(TargetTile)));
        system.Update(new EngineTime(default, default, false, 1), 0);
        Assert.IsTrue(ActionLockGate.IsBlocked(componentManager.GetPackedPool<ActionLockComponent>(), CasterEntityId, now: 1));
        Assert.AreEqual(20u, movements.GetReadonly(CasterEntityId).CooldownEndsAtFrame);
    }

    [TestMethod]
    public void Immediate_LockOfItsOwn_IgnoresTheCastersActionLockModifiers()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        StatModifierEffects.Apply(componentManager, CasterEntityId, StatModifierTarget.ActionLockFrames, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff,
            canModify: false, magnitude: 1f, FrameDeadline.Never, ActionSource.Admin);
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
    }

    [TestMethod]
    public void Immediate_CasterIsDead_DoesNothing()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateActionId, TestSelections.At(TargetTile)));
        componentManager.GetPackedPool<DeadComponent>().Add(CasterEntityId, new DeadComponent(KilledBy: ActionSource.Admin, DiedAtFrame: 0));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "A corpse can't act.");
        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(CasterEntityId), "Must still be cleared on death, not just skipped -- otherwise the entity stays in this system's stripe set (and carries the stale pending request) forever, since nothing else ever removes it once dead.");
    }

    [TestMethod]
    public void Immediate_ActionLockAlreadyBlocked_DoesNothing()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 30, unlockedAtFrame: 10));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "Blocked -- no damage should be applied.");
        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(CasterEntityId), "Still dropped -- a blocked activation is a one-shot failure, not something retried next frame.");
    }

    [TestMethod]
    public void Paralyzed_FreeCastStillLands_ImmediateDoesNot()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, FreeCastActionId, 20);
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateActionId, 15);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        ParalysisEffects.Apply(componentManager, CasterEntityId, ActionSource.Admin, now: 0, new EventBus(), TestPlayerQuery.NoPlayer);

        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateActionId, TestSelections.At(TargetTile)));
        system.Update(default, 0);
        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "Paralysis holds the action lock, so an Immediate action waits.");

        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(FreeCastActionId, TestSelections.At(TargetTile)));
        system.Update(default, 0);
        Assert.AreEqual(80, HealthOf(componentManager, TargetEntityId), "A FreeCast ignores the action lock, so it lands while paralyzed.");
    }

    [TestMethod]
    public void Paralyzed_ALockReleasingFreeCast_Fires_ButLeavesParalysisLockInPlace()
    {
        var (system, componentManager, actionCatalog, _) = Build();
        GrantAction(componentManager, actionCatalog, CasterEntityId, FreeCastCancellingWindupActionId, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        ParalysisEffects.Apply(componentManager, CasterEntityId, ActionSource.Admin, now: 0, new EventBus(), TestPlayerQuery.NoPlayer);
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(FreeCastCancellingWindupActionId, TestSelections.At(TargetTile)));

        system.Update(new EngineTime(default, default, false, 10), 0);

        Assert.AreEqual((ushort)40, CooldownOf(componentManager, actionCatalog, CasterEntityId, FreeCastCancellingWindupActionId, now: 10), "It fired.");
        Assert.IsTrue(ActionLockGate.IsBlocked(componentManager.GetPackedPool<ActionLockComponent>(), CasterEntityId, now: 10), "Its release doesn't end Paralysis's lock.");
        Assert.IsFalse(ActionLockGate.IsBlocked(componentManager.GetPackedPool<ActionLockComponent>(), CasterEntityId, now: ParalysisEffects.DurationFrames));
    }

    [TestMethod]
    public void Immediate_ActionLockClear_ButOwnCooldownStillActive_DoesNothing()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateWithCooldownActionId, 15, 50);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateWithCooldownActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "The shared ActionLock is clear, but the action's own longer cooldown must still gate it.");
        Assert.AreEqual((ushort)50, CooldownOf(componentManager, actionCatalog, CasterEntityId, ImmediateWithCooldownActionId), "A rejected activation must not restart or otherwise touch the existing cooldown.");
        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(CasterEntityId));
    }

    [TestMethod]
    public void Immediate_Fires_StartsBothTheSharedActionLockAndItsOwnLongerCooldown()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateWithCooldownActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateWithCooldownActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        DamageAssert.HealthAfterDamage(startingHealth: 100, expectedNormalDamage: 15, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual(10u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame, "The short shared ActionLock.");
        Assert.AreEqual((ushort)200, CooldownOf(componentManager, actionCatalog, CasterEntityId, ImmediateWithCooldownActionId), "The action's own, much longer cooldown -- outlives the shared lock.");
    }

    [TestMethod]
    public void Delayed_NotBlocked_LocksImmediately_ButDefersEffectToDelayedActionSystem()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, DelayedActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(DelayedActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "Delayed -- effect must not fire yet.");
        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame, "The windup lock is set immediately, not deferred.");
        Assert.IsTrue(componentManager.GetPackedPool<PendingWindupComponent>().Has(CasterEntityId), "Handed off to DelayedActionSystem via PendingWindupComponent.");
    }

    [TestMethod]
    public void Delayed_Activates_StartsItsOwnCooldownAlongsideTheSharedActionLock()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, DelayedWithCooldownActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(DelayedWithCooldownActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "Delayed -- effect must not fire yet.");
        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
        Assert.AreEqual((ushort)150, CooldownOf(componentManager, actionCatalog, CasterEntityId, DelayedWithCooldownActionId), "The cooldown starts at activation, the same moment as the windup lock -- not deferred to when the effect eventually resolves.");
    }

    [TestMethod]
    public void Delayed_OwnCooldownStillActive_DoesNothingEvenWithActionLockClear()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, DelayedWithCooldownActionId, 15, 60);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(DelayedWithCooldownActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.IsFalse(componentManager.GetPackedPool<PendingWindupComponent>().Has(CasterEntityId), "Gated by its own cooldown before ever setting a windup.");
        Assert.AreEqual(0u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame, "Must not set the shared lock for a rejected activation.");
    }

    private static (ActionActivationSystem System, ComponentManager ComponentManager) BuildWindupCancellingCaster(uint lockedUntilFrame, bool inWindup, ushort cooldownReadyAtFrame = 0)
    {
        var (system, componentManager, actionCatalog, _) = Build();
        componentManager.Merge(CasterEntityId, new ActionInstanceComponent(FreeCastCancellingWindupActionId, overrideDefinition: null));
        if (cooldownReadyAtFrame > 0)
        {
            ActionsOf(componentManager, actionCatalog).SetCooldown(CasterEntityId, FreeCastCancellingWindupActionId, cooldownReadyAtFrame, now: 0);
        }
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 30, unlockedAtFrame: lockedUntilFrame));
        if (inWindup)
        {
            componentManager.Merge(CasterEntityId, PendingWindupComponent.ForAction(actionCatalog.Get(DelayedActionId), TestSelections.At(TargetTile), lockedUntilFrame));
        }
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(FreeCastCancellingWindupActionId, TestSelections.At(TargetTile)));
        return (system, componentManager);
    }

    [TestMethod]
    public void CancelsWindup_DuringAWindup_CancelsTheWindupAndFreesTheCaster()
    {
        const long now = 5;
        var (system, componentManager) = BuildWindupCancellingCaster(lockedUntilFrame: 30, inWindup: true);

        system.Update(new EngineTime(default, default, false, now), 0);

        Assert.IsFalse(componentManager.GetPackedPool<PendingWindupComponent>().Has(CasterEntityId));
        Assert.IsFalse(ActionLockGate.IsBlocked(componentManager.GetPackedPool<ActionLockComponent>(), CasterEntityId, now));
    }

    [TestMethod]
    public void CancelsWindup_WithNoWindup_LeavesAnAttacksLockAlone()
    {
        const long now = 5;
        var (system, componentManager) = BuildWindupCancellingCaster(lockedUntilFrame: 30, inWindup: false);

        system.Update(new EngineTime(default, default, false, now), 0);

        Assert.IsTrue(ActionLockGate.IsBlocked(componentManager.GetPackedPool<ActionLockComponent>(), CasterEntityId, now));
    }

    [TestMethod]
    public void CancelsWindup_OnCooldown_LeavesTheWindupAndTheLockAlone()
    {
        const long now = 5;
        var (system, componentManager) = BuildWindupCancellingCaster(lockedUntilFrame: 30, inWindup: true, cooldownReadyAtFrame: 100);

        system.Update(new EngineTime(default, default, false, now), 0);

        Assert.IsTrue(componentManager.GetPackedPool<PendingWindupComponent>().Has(CasterEntityId));
        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
    }

    [TestMethod]
    public void FreeCast_OffCooldown_AppliesDamageAndStartsCooldown_WithoutTouchingSharedLock()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, FreeCastActionId, 20, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 30, unlockedAtFrame: 30));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(FreeCastActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        DamageAssert.HealthAfterDamage(startingHealth: 100, expectedNormalDamage: 20, HealthOf(componentManager, TargetEntityId), "FreeCast must fire even though the shared ActionLock is still counting down.");
        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame, "FreeCast must not touch the shared lock at all.");
        Assert.AreEqual((ushort)40, CooldownOf(componentManager, actionCatalog, CasterEntityId, FreeCastActionId));
    }

    [TestMethod]
    public void FreeCast_StillOnCooldown_DoesNothing()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, FreeCastActionId, 20, 5);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(FreeCastActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual((ushort)5, CooldownOf(componentManager, actionCatalog, CasterEntityId, FreeCastActionId), "Cooldown must be left untouched, not restarted, by a rejected activation.");
    }

    [TestMethod]
    public void Immediate_InsufficientMana_DoesNothing()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        componentManager.Merge(CasterEntityId, new ManaComponent(currentMana: 4, baseMaximumMana: 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateWithManaCostActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateWithManaCostActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "1 mana short of the cost -- blocked, no effect.");
        Assert.AreEqual(4, ManaOf(componentManager, CasterEntityId), "A blocked activation must not spend mana.");
        Assert.AreEqual(0u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame, "A blocked activation must not set the lock either.");
    }

    [TestMethod]
    public void Immediate_SufficientMana_AppliesDamageAndSpendsMana()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        componentManager.Merge(CasterEntityId, new ManaComponent(currentMana: 5, baseMaximumMana: 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateWithManaCostActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateWithManaCostActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        DamageAssert.HealthAfterDamage(startingHealth: 100, expectedNormalDamage: 15, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual(0, ManaOf(componentManager, CasterEntityId), "Exactly enough -- spent down to 0.");
        Assert.AreEqual(30u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame);
    }

    [TestMethod]
    public void Immediate_NoManaComponentAtAll_ManaCostAction_DoesNothing()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateWithManaCostActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateWithManaCostActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "An entity that never gained a ManaComponent can't afford any ManaCost > 0 action -- this is what makes an action the entity can never cast possible by design.");
    }

    [TestMethod]
    public void Immediate_ZeroManaCostAction_IgnoresManaEntirely()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        DamageAssert.HealthAfterDamage(startingHealth: 100, expectedNormalDamage: 15, HealthOf(componentManager, TargetEntityId), "ManaCost 0 (the default) -- no ManaComponent needed at all, same as Punch.");
    }

    [TestMethod]
    public void FreeCast_InsufficientMana_DoesNothing()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        componentManager.Merge(CasterEntityId, new ManaComponent(currentMana: 4, baseMaximumMana: 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, FreeCastWithManaCostActionId, 20, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(FreeCastWithManaCostActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "FreeCast bypasses the shared lock but not a mana cost it can't afford.");
        Assert.AreEqual(4, ManaOf(componentManager, CasterEntityId));
    }

    [TestMethod]
    public void Immediate_ActivationEffects_AreTakenFromTheUser_AndTheActionLands()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        componentManager.Merge(CasterEntityId, new ManaComponent(currentMana: 10, baseMaximumMana: 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateWithActivationEffectsActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateWithActivationEffectsActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        DamageAssert.HealthAfterDamage(startingHealth: 100, expectedNormalDamage: 15, HealthOf(componentManager, TargetEntityId));
        Assert.AreEqual(7, ManaOf(componentManager, CasterEntityId));
    }

    [TestMethod]
    public void Immediate_ActivationEffects_WhileActionLocked_TakeNothing()
    {
        var (system, componentManager, actionCatalog, _) = Build();
        componentManager.Merge(CasterEntityId, new ManaComponent(currentMana: 10, baseMaximumMana: 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, ImmediateWithActivationEffectsActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 50));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(ImmediateWithActivationEffectsActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(10, ManaOf(componentManager, CasterEntityId), "A use waiting on the lock doesn't go ahead, so it takes nothing.");
    }

    [TestMethod]
    public void Delayed_ActivationEffects_AreTakenWhenTheWindupStarts()
    {
        var (system, componentManager, actionCatalog, _) = Build();
        componentManager.Merge(CasterEntityId, new ManaComponent(currentMana: 10, baseMaximumMana: 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, DelayedWithActivationEffectsActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(DelayedWithActivationEffectsActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.IsTrue(componentManager.GetPackedPool<PendingWindupComponent>().Has(CasterEntityId));
        Assert.AreEqual(7, ManaOf(componentManager, CasterEntityId));
    }

    [TestMethod]
    public void UnknownActionId_DoesNothing_AndConsumesRequest()
    {
        var (system, componentManager, actionCatalog, _) = Build();
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(Guid.NewGuid(), TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(CasterEntityId));
    }

    [TestMethod]
    public void NoPendingActivation_DoesNothing()
    {
        var (system, componentManager, actionCatalog, mapQuery) = Build();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId));
    }

    /// <summary>BodyPartEffectsSystem's own hard block (every Arm/Hand simultaneously disabled) -- a GameTags.DeliveryMelee action must be refused outright, distinct from every other gate above which all use the shared ActionLock/cooldown/mana machinery.</summary>
    [TestMethod]
    public void Immediate_MeleeTaggedAction_MeleeDisabled_DoesNothingButStillConsumesRequest() =>
        AssertMeleeDisabledRefuses([GameTags.DeliveryMelee, GameTags.ActionAttack]);

    [TestMethod]
    public void Immediate_UnarmedTaggedAction_MeleeDisabled_IsRefusedToo() =>
        AssertMeleeDisabledRefuses(TestContent.Action(BuiltInActionIds.QuickAttack).Tags);

    private static void AssertMeleeDisabledRefuses(GameplayTagSet actionTags)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        TestTransforms.Set(componentManager, CasterEntityId, new TransformComponent(new Vector3Int(1, 1, 0), new Vector2Byte(1, 1)));

        var mapQuery = new FakeMapQuery();
        mapQuery.SetOccupant(TargetTile, TargetEntityId);
        var mathUtility = new MathUtility();
        var meleeActionId = new Guid("88888888-8888-8888-8888-888888888888");
        var actionCatalog = new ActionCatalog();
        actionCatalog.Register(new ActionDefinition(
            meleeActionId, "Test Punch", null, "#", default, actionTags,
            [new Effect([new DirectDamage(GameTags.DamagePhysical, 0, 0)])],
            new SpellActivator(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 10), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));

        var meleeDisabled = componentManager.GetPackedPool<Game.Modules.BodyPartEffects.Components.MeleeDisabledComponent>();
        meleeDisabled.Add(CasterEntityId, default);

        var system = TestSystems.ActionActivationSystem(
            componentManager.GetPackedPool<PendingActionActivationComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            ActionsOf(componentManager, actionCatalog),
            componentManager.GetPackedPool<PendingWindupComponent>(),
            componentManager.GetPackedPool<SimpleHealthComponent>(),
            mapQuery,
            new EventBus(),
            mathUtility,
            playerQuery: null,
            new StatusEffectApplierRegistry(),
            componentManager,
            new EntityKeys(),
            meleeDisabled: meleeDisabled);

        componentManager.Merge(TargetEntityId, new SimpleHealthComponent(100, 100));
        GrantAction(componentManager, actionCatalog, CasterEntityId, meleeActionId, 15, 0);
        componentManager.Merge(CasterEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(CasterEntityId, new PendingActionActivationComponent(meleeActionId, TestSelections.At(TargetTile)));

        system.Update(default, 0);

        Assert.AreEqual(100, HealthOf(componentManager, TargetEntityId), "Every Arm/Hand disabled -- the swing must not happen at all.");
        Assert.AreEqual(0u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(CasterEntityId).UnlockedAtFrame, "A refused activation must not lock the caster either.");
        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(CasterEntityId));
    }
}
