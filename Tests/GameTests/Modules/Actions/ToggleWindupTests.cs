using Engine.ECS.Components;
using Engine.ECS.Context;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints.Composites;
using Game.Bootstrap;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Mana.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

/// <summary>Delayed toggles share the action windup: they go on only when it resolves, and every way a windup ends early turns nothing on.</summary>
[TestClass]
public sealed class ToggleWindupTests
{
    private static readonly Vector3Int PlayerPosition = new(10, 10, (int)MapLayer.Ground);
    private static readonly Vector3Int OtherPosition = new(30, 30, (int)MapLayer.Ground);

    private sealed class Harness
    {
        public required GameSession Session { get; init; }
        public required int PlayerEntityId { get; init; }

        public long CurrentFrame { get; private set; }

        public EcsContext Ecs => Session.EcsContext;
        public ComponentManager Components => Session.EcsContext.ComponentManager;
        public Engine.ECS.Components.Stores.PackedComponentPool<PendingWindupComponent> Windups => Components.GetPackedPool<PendingWindupComponent>();

        public void Frame(int count = 1)
        {
            for (var index = 0; index < count; index++)
            {
                CurrentFrame++;
                Ecs.Update(new EngineTime(TimeSpan.Zero, TimeSpan.Zero, IsRunningSlowly: false, FrameCount: CurrentFrame));
            }
        }

        public void FrameUntil(Func<bool> condition, int maximumFrames = 300)
        {
            for (var index = 0; index < maximumFrames && !condition(); index++)
            {
                Frame();
            }

            Assert.IsTrue(condition(), $"Not reached within {maximumFrames} frames.");
        }

        public bool IsPlayerLocked => ActionLockGate.IsBlocked(Components.GetPackedPool<ActionLockComponent>(), PlayerEntityId, CurrentFrame);

        public void WaitUntilFree() => FrameUntil(() => !IsPlayerLocked);

        public List<InventoryItemStackComponent> IdolStacks(int entityId)
        {
            var stacks = new List<InventoryItemStackComponent>();
            InventoryQueries.CopyStacksForEntity(Components.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
            return stacks.Where(stack => stack.ItemDefinitionId == BuiltInItemIds.ToxicIdol).ToList();
        }

        public int LitCount(int entityId) =>
            IdolStacks(entityId).Where(stack => stack.Override?.Activator is ToggleItemActivator { IsToggledOn: true }).Sum(stack => stack.Quantity);

        public uint IdolStackId => IdolStacks(PlayerEntityId).Single().StackInstanceId;

        public void QueueItem(uint stackInstanceId) =>
            Components.Merge(PlayerEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.TargetModeAt(PlayerPosition)));

        public void QueueItemInGroundMode(uint stackInstanceId, Vector3Int? aimedTile = null) =>
            Components.Merge(PlayerEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.At(aimedTile ?? PlayerPosition)));

        /// <summary>The item pile on the player's tile, if any.</summary>
        public int? PileAtPlayer() =>
            Session.World.GetOccupantEntityIdSpanAt(PlayerPosition).ToArray().Where(Components.GetPackedPool<Game.Modules.ItemPiles.Components.ItemPileComponent>().Has).Cast<int?>().FirstOrDefault();

        public void QueueAction(Guid actionId) =>
            Components.Merge(PlayerEntityId, new PendingActionActivationComponent(actionId, TestSelections.At(PlayerPosition)));

        public void RunPastAWindup() => Frame(StandardActionLockFrames.MaximumLockFrames + 5);

        public float Mana => Components.GetPackedPool<ManaComponent>().GetReadonly(PlayerEntityId).CurrentMana;

        public bool IsToggleActionOn(Guid actionId) => Session.Views.ActionStateView.IsActionToggledOn(PlayerEntityId, actionId);
    }

    private static Harness Build()
    {
        var map = new Map(new Vector3Int(40, 40, 3));
        var session = GameBootstrapper.Build(ValidatedMods.None, map, TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 50);
        session.Internals.ProcessingTierResolver.SetReferencePosition(PlayerPosition);

        var playerEntityId = session.EcsContext.EntityManager.CreateEntity();
        session.Internals.ProcessingTierResolver.PinLocalAndNotify(playerEntityId);
        session.Internals.Factory.Spawn(SpawnRequest.At(session.Catalogs.Definitions.GetId(Player.Id), PlayerPosition) with { Seed = 1, ReservedEntityId = playerEntityId });
        session.World.PlayerEntityId = playerEntityId;

        var harness = new Harness { Session = session, PlayerEntityId = playerEntityId };
        harness.WaitUntilFree();
        return harness;
    }

    [TestMethod]
    public void DelayedIdol_WindsUpAsAnItemWindup_AndIsLitWhenItResolves()
    {
        var harness = Build();
        var stackId = harness.IdolStackId;

        harness.QueueItem(stackId);
        harness.Frame();

        Assert.AreEqual(0, harness.LitCount(harness.PlayerEntityId));
        Assert.IsTrue(harness.IsPlayerLocked);
        var windup = harness.Windups.GetReadonly(harness.PlayerEntityId);
        Assert.AreEqual(ActivatableReference.ItemStack(stackId), windup.Activatable);

        harness.FrameUntil(() => harness.LitCount(harness.PlayerEntityId) == 1);

        Assert.IsFalse(harness.Windups.Has(harness.PlayerEntityId));
        Assert.IsFalse(harness.IsPlayerLocked);
    }

    [TestMethod]
    public void DelayedIdolInGroundMode_IsLitAndPutDownOnThePlayersTile_WhenItsWindupResolves()
    {
        var harness = Build();

        harness.QueueItemInGroundMode(harness.IdolStackId);
        harness.Frame();
        Assert.IsNull(harness.PileAtPlayer(), "Nothing is put down while it winds up.");

        harness.FrameUntil(() => harness.PileAtPlayer() is not null);

        Assert.IsEmpty(harness.IdolStacks(harness.PlayerEntityId), "The lit idol left the player.");
        var pileEntityId = harness.PileAtPlayer()!.Value;
        Assert.AreEqual(1, harness.LitCount(pileEntityId), "It lies in the pile, still lit.");
        Assert.IsTrue(harness.Components.GetMultiPool<ActiveToggleComponent>().Has(pileEntityId), "The pile holds its toggle, so the cloud comes from where it lies.");
    }

    [TestMethod]
    public void DelayedIdolInGroundMode_AimedWhereTheDropRuleRefuses_IsLitAndStaysCarried()
    {
        var harness = Build();
        var outOfReach = PlayerPosition + new Vector3Int(5, 0, 0);

        harness.QueueItemInGroundMode(harness.IdolStackId, outOfReach);
        harness.FrameUntil(() => harness.LitCount(harness.PlayerEntityId) == 1);

        Assert.IsNull(harness.PileAtPlayer());
        Assert.AreEqual(0, harness.Session.World.GetOccupantEntityIdSpanAt(outOfReach).Length, "Nothing was put down where a Drop would be refused.");
    }

    [TestMethod]
    public void DelayedIdol_IsTurnedOffAtOnce()
    {
        var harness = Build();
        harness.QueueItem(harness.IdolStackId);
        harness.FrameUntil(() => harness.LitCount(harness.PlayerEntityId) == 1);
        var litStackId = harness.IdolStacks(harness.PlayerEntityId).Single().StackInstanceId;

        harness.QueueItem(litStackId);
        harness.Frame();

        Assert.AreEqual(0, harness.LitCount(harness.PlayerEntityId));
        Assert.IsFalse(harness.Windups.Has(harness.PlayerEntityId));
    }

    [TestMethod]
    public void DelayedIdol_ItsWindupShowsTheChargeTelegraph()
    {
        var harness = Build();
        var mapView = harness.Session.Views.MapView;

        harness.QueueItem(harness.IdolStackId);
        harness.Frame(5);

        Assert.IsTrue(mapView.TryGetChargingAction(harness.PlayerEntityId, out var charging));
        Assert.AreEqual(TestContent.Item(BuiltInItemIds.ToxicIdol).Glyph, charging.Glyph);
        Assert.IsGreaterThan(0f, mapView.GetChargeFraction(harness.PlayerEntityId));
    }

    [TestMethod]
    public void CancellingTheWindup_LightsNothing_AndGivesTheTimeBack()
    {
        var harness = Build();
        harness.QueueItem(harness.IdolStackId);
        harness.Frame(3);

        Assert.IsTrue(harness.Session.Commands.PlayerCommands.TryCancelWindup(harness.CurrentFrame));
        Assert.IsFalse(harness.IsPlayerLocked);

        harness.RunPastAWindup();
        Assert.AreEqual(0, harness.LitCount(harness.PlayerEntityId));
    }

    [TestMethod]
    public void DyingMidWindup_LightsNothing()
    {
        var harness = Build();
        harness.QueueItem(harness.IdolStackId);
        harness.Frame(3);

        harness.Ecs.EventBus.Publish(new EntityDiedEvent(harness.PlayerEntityId, TestSources.Entity(harness.PlayerEntityId)));
        harness.RunPastAWindup();

        Assert.IsTrue(harness.Components.GetPackedPool<DeadComponent>().Has(harness.PlayerEntityId));
        Assert.AreEqual(0, harness.LitCount(harness.PlayerEntityId));
    }

    [TestMethod]
    public void TheIdolCantBeTradedAwayMidWindup_AndLightsWhereItIs()
    {
        var harness = Build();
        var receiver = harness.Session.Internals.ProcessingTierResolver.CreateEntityAt(harness.Ecs.EntityManager, OtherPosition);
        var stackId = harness.IdolStackId;
        harness.QueueItem(stackId);
        harness.Frame(3);

        Assert.AreEqual(0, harness.Session.Commands.InventoryCommands.MoveUnits(harness.PlayerEntityId, receiver, stackId, TransferAmount.Whole));
        harness.RunPastAWindup();

        Assert.AreEqual(1, harness.LitCount(harness.PlayerEntityId));
        Assert.IsEmpty(harness.IdolStacks(receiver));
    }

    [TestMethod]
    public void AnIdolGoneMidWindup_LightsNothing()
    {
        var harness = Build();
        harness.QueueItem(harness.IdolStackId);
        harness.Frame(3);

        InventoryActions.RemoveOneUnit(harness.Components, harness.PlayerEntityId, harness.IdolStackId);
        harness.RunPastAWindup();

        Assert.AreEqual(0, harness.LitCount(harness.PlayerEntityId));
    }

    [TestMethod]
    public void DodgingDuringTheWindup_CancelsIt_AndLightsNothing()
    {
        var harness = Build();
        harness.QueueItem(harness.IdolStackId);
        harness.Frame(3);

        harness.QueueAction(BuiltInActionIds.Dodge);
        harness.Frame();

        Assert.IsFalse(harness.Windups.Has(harness.PlayerEntityId));
        Assert.IsFalse(harness.IsPlayerLocked);

        harness.RunPastAWindup();
        Assert.AreEqual(0, harness.LitCount(harness.PlayerEntityId));
    }

    [TestMethod]
    public void DelayedToggleAction_GoesOnOnlyWhenItsWindupResolves_AndPaysItsActivationEffectsWhenTheWindupStarts()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var delayedAura = TestContent.Action(BuiltInActionIds.ToxicAura) with
        {
            Activator = new DirectAction(new TargetingSpec(TargetShape.Self, MaximumRange: 0, Anchor: TargetAnchor.Caster), new ActionTiming(ActionTimingCategory.Delayed)),
            Toggle = ToggleSpec.HoldsEffectsOnly,
            ActivationEffects = [new Effect([new ManaDrain(2)])],
        };
        ActionGrantEffects.Grant(harness.Components, harness.Session.Catalogs.ActionCatalog, player, BuiltInActionIds.ToxicAura, overrideDefinition: delayedAura);
        harness.Components.GetPackedPool<ManaComponent>().TrySet(player, harness.Components.GetPackedPool<ManaComponent>().GetReadonly(player) with { BaseMaximumMana = 100, CurrentMana = 50 });

        harness.QueueAction(BuiltInActionIds.ToxicAura);
        harness.Frame();
        var manaAtWindupStart = harness.Mana;

        Assert.IsFalse(harness.IsToggleActionOn(BuiltInActionIds.ToxicAura));
        Assert.AreEqual(ActivatableReference.Action(BuiltInActionIds.ToxicAura), harness.Windups.GetReadonly(player).Activatable);
        Assert.IsLessThan(49f, manaAtWindupStart, "Paid when the windup starts.");

        harness.FrameUntil(() => harness.IsToggleActionOn(BuiltInActionIds.ToxicAura));
        Assert.IsGreaterThanOrEqualTo(manaAtWindupStart, harness.Mana, "Nothing more is taken when it goes on.");

        harness.Frame(60);
        harness.QueueAction(BuiltInActionIds.ToxicAura);
        harness.Frame();
        Assert.IsFalse(harness.IsToggleActionOn(BuiltInActionIds.ToxicAura), "Turning off is at once.");
        Assert.IsFalse(harness.Windups.Has(player));
    }

    [TestMethod]
    public void DelayedToggleAction_CancelledMidWindup_StaysOff_AndKeepsWhatItPaid()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var delayedAura = TestContent.Action(BuiltInActionIds.ToxicAura) with
        {
            Activator = new DirectAction(new TargetingSpec(TargetShape.Self, MaximumRange: 0, Anchor: TargetAnchor.Caster), new ActionTiming(ActionTimingCategory.Delayed)),
            Toggle = ToggleSpec.HoldsEffectsOnly,
            ActivationEffects = [new Effect([new ManaDrain(10)])],
        };
        ActionGrantEffects.Grant(harness.Components, harness.Session.Catalogs.ActionCatalog, player, BuiltInActionIds.ToxicAura, overrideDefinition: delayedAura);
        harness.Components.GetPackedPool<ManaComponent>().TrySet(player, harness.Components.GetPackedPool<ManaComponent>().GetReadonly(player) with { BaseMaximumMana = 100, CurrentMana = 50 });

        harness.QueueAction(BuiltInActionIds.ToxicAura);
        harness.Frame();
        Assert.IsTrue(harness.Session.Commands.PlayerCommands.TryCancelWindup(harness.CurrentFrame));
        var manaAfterCancel = harness.Mana;

        harness.RunPastAWindup();

        Assert.IsFalse(harness.IsToggleActionOn(BuiltInActionIds.ToxicAura));
        Assert.IsLessThan(41f, manaAfterCancel, "The activation effects are not given back.");
    }
}
