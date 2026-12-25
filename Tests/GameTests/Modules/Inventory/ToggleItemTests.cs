using Engine.ECS.Components;
using Engine.Tags;
using Game.Tags;
using Engine.ECS.Context;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Blueprints.Composites;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Inventory;

/// <summary>Toggle items in a real session: the flip, the holder's side of each lit unit, and how an activation is timed.</summary>
[TestClass]
public sealed class ToggleItemTests
{
    private const byte IdolStrength = 16;

    private static readonly Vector3Int PlayerPosition = new(10, 10, (int)MapLayer.Ground);
    private static readonly Vector3Int OtherPosition = new(30, 30, (int)MapLayer.Ground);

    private readonly struct HeldSourceMatcher : IComponentMatcher<AuraSourceComponent>
    {
        public bool Matches(in AuraSourceComponent source) => source.HeldGrantKey != AuraSourceComponent.NoHeldGrantKey;
    }

    private sealed class Harness
    {
        public required GameSession Session { get; init; }
        public required int PlayerEntityId { get; init; }

        /// <summary>The tile the player's auras radiate from: its footprint's center (AuraSystem.SourceTileOf).</summary>
        public Vector3Int PlayerAuraTile => Game.Modules.Auras.Systems.AuraSystem.SourceTileOf(Components.GetDirectPool<Game.Modules.Core.Components.TransformComponent>().GetReadonly(PlayerEntityId));

        private long _frame;

        public EcsContext Ecs => Session.EcsContext;
        public ComponentManager Components => Session.EcsContext.ComponentManager;
        public ItemCatalog Items => Session.Catalogs.ItemCatalog;
        public long CurrentFrame => _frame;

        public List<InventoryItemStackComponent> StacksOf(int entityId)
        {
            var stacks = new List<InventoryItemStackComponent>();
            InventoryQueries.CopyStacksForEntity(Components.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
            return stacks.Where(stack => stack.ItemDefinitionId == BuiltInItemIds.ToxicIdol).ToList();
        }

        public uint PlainIdolStackId(int entityId) => StacksOf(entityId).Single(stack => !IsLit(stack)).StackInstanceId;

        public InventoryItemStackComponent LitIdolStack(int entityId) => StacksOf(entityId).Single(IsLit);

        public static bool IsLit(InventoryItemStackComponent stack) => stack.Override?.Activator is ToggleItemActivator { IsToggledOn: true };

        public int IdolCount(int entityId) => StacksOf(entityId).Sum(stack => stack.Quantity);

        public int ActiveToggleCount(int entityId) => Components.GetMultiPool<ActiveToggleComponent>().CountForEntity(entityId);

        public int HeldSourceCount(int entityId) =>
            Components.GetMultiPool<AuraSourceComponent>().CountMatching(entityId, new HeldSourceMatcher());

        public int PoisonStrengthAt(Vector3Int position)
        {
            Assert.IsTrue(Session.Catalogs.Auras.TryGetId(TestContent.Aura(BuiltInAuraIds.ToxicIdolPoison).Id, out var auraId));
            return Session.Views.AuraView.PowerAt(position.X, position.Y, position.Z, auraId);
        }

        public uint Light(int entityId)
        {
            Assert.IsTrue(ToggleItemActions.TryToggle(Components, Items, entityId, PlainIdolStackId(entityId), out var litStackId));
            return litStackId;
        }

        public int CreatePlacedEntity(Vector3Int position)
        {
            var entityId = Session.Internals.ProcessingTierResolver.CreateEntityAt(Ecs.EntityManager, position);
            Components.Merge(entityId, new TransformComponent(TransformComponent.UnplacedOn(MapLayer.Ground), new Vector2Byte(1, 1)));
            TestTransforms.PlaceOnMap(Session.World, Components, entityId, position);
            return entityId;
        }

        public void Frame()
        {
            _frame++;
            Ecs.Update(new EngineTime(TimeSpan.Zero, TimeSpan.Zero, IsRunningSlowly: false, FrameCount: _frame));
        }

        public void QueueActivation(uint stackInstanceId) =>
            Components.Merge(PlayerEntityId, new PendingItemActivationComponent(stackInstanceId, TestSelections.TargetModeAt(PlayerPosition)));

        public void LockPlayerUntil(uint frame) =>
            Components.GetPackedPool<ActionLockComponent>().TrySet(PlayerEntityId, Components.GetPackedPool<ActionLockComponent>().GetReadonly(PlayerEntityId) with { UnlockedAtFrame = frame });

        public bool IsPlayerLocked => ActionLockGate.IsBlocked(Components.GetPackedPool<ActionLockComponent>(), PlayerEntityId, _frame);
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

        return new Harness { Session = session, PlayerEntityId = playerEntityId };
    }

    private static Harness BuildWithIdols(ushort idolCount)
    {
        var harness = Build();
        InventoryActions.AddItem(harness.Components, harness.PlayerEntityId, BuiltInItemIds.ToxicIdol, (ushort)(idolCount - 1));
        return harness;
    }

    [TestMethod]
    public void TryToggle_PeelsOneUnitIntoALitStack_AndMergesItBackWhenPutOut()
    {
        var harness = BuildWithIdols(3);
        var player = harness.PlayerEntityId;

        var litStackId = harness.Light(player);

        Assert.AreEqual(1, harness.LitIdolStack(player).Quantity);
        Assert.AreEqual(2, harness.StacksOf(player).Single(stack => !Harness.IsLit(stack)).Quantity);

        Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, litStackId, out var plainStackId));

        var stacks = harness.StacksOf(player);
        Assert.HasCount(1, stacks);
        Assert.AreEqual(3, stacks[0].Quantity);
        Assert.IsNull(stacks[0].Override);
        Assert.AreEqual(stacks[0].StackInstanceId, plainStackId);
    }

    [TestMethod]
    public void TryToggle_TwoLitUnits_ShareOneStack_AndPuttingOneOutLeavesOneLit()
    {
        var harness = BuildWithIdols(3);
        var player = harness.PlayerEntityId;

        var firstLitStackId = harness.Light(player);
        var secondLitStackId = harness.Light(player);

        Assert.AreEqual(firstLitStackId, secondLitStackId);
        Assert.AreEqual(2, harness.LitIdolStack(player).Quantity);

        Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, firstLitStackId, out _));

        Assert.AreEqual(1, harness.LitIdolStack(player).Quantity);
        Assert.AreEqual(3, harness.IdolCount(player));
    }

    [TestMethod]
    public void TryToggle_TheHotkeyBindingFollowsTheToggledUnitBothWays()
    {
        var harness = BuildWithIdols(3);
        var player = harness.PlayerEntityId;
        var bindings = harness.Components.GetMultiPool<ItemHotkeyBindingComponent>();

        Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, harness.PlainIdolStackId(player), out var litStackId, HotkeySlot.Slot6));

        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(bindings, player, HotkeySlot.Slot6, out var boundAfterLighting));
        Assert.AreEqual(litStackId, boundAfterLighting);

        Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, litStackId, out var plainStackId, HotkeySlot.Slot6));

        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(bindings, player, HotkeySlot.Slot6, out var boundAfterPuttingOut));
        Assert.AreEqual(plainStackId, boundAfterPuttingOut);
    }

    /// <summary>Two slots bound to one stack of two idols: each slot switches one idol on and off, whichever order they are pressed in.</summary>
    [TestMethod]
    public void TwoSlotsBoundToOneStack_EachSlotTogglesItsOwnUnit()
    {
        var harness = BuildWithIdols(2);
        var player = harness.PlayerEntityId;
        var bindings = harness.Components.GetMultiPool<ItemHotkeyBindingComponent>();
        harness.Components.Merge(player, new ItemHotkeyBindingComponent(HotkeySlot.Slot7, harness.PlainIdolStackId(player)));

        void Press(HotkeySlot slot)
        {
            Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(bindings, player, slot, out var boundStackId));
            Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, boundStackId, out _, slot));
        }

        int LitCount() => harness.StacksOf(player).Where(Harness.IsLit).Sum(stack => stack.Quantity);

        Press(HotkeySlot.Slot6);
        Assert.AreEqual(1, LitCount());

        Press(HotkeySlot.Slot6);
        Assert.AreEqual(0, LitCount(), "The same slot puts out the unit it lit rather than lighting the other.");

        Press(HotkeySlot.Slot7);
        Press(HotkeySlot.Slot6);
        Assert.AreEqual(2, LitCount());

        Press(HotkeySlot.Slot7);
        Assert.AreEqual(1, LitCount());

        Press(HotkeySlot.Slot7);
        Assert.AreEqual(2, LitCount());

        Press(HotkeySlot.Slot6);
        Press(HotkeySlot.Slot7);
        Assert.AreEqual(0, LitCount());
    }

    /// <summary>A unit toggled with no slot named moves no binding while its old stack remains, and every binding once that stack is gone.</summary>
    [TestMethod]
    public void TryToggle_WithNoSlot_LeavesBindingsOnAStackThatRemains_AndMovesThemOffOneThatIsGone()
    {
        var harness = BuildWithIdols(2);
        var player = harness.PlayerEntityId;
        var bindings = harness.Components.GetMultiPool<ItemHotkeyBindingComponent>();
        var plainStackId = harness.PlainIdolStackId(player);

        harness.Light(player);

        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(bindings, player, HotkeySlot.Slot6, out var boundWhileStackRemains));
        Assert.AreEqual(plainStackId, boundWhileStackRemains);

        var litStackId = harness.Light(player);

        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(bindings, player, HotkeySlot.Slot6, out var boundOnceStackIsGone));
        Assert.AreEqual(litStackId, boundOnceStackIsGone);
    }

    [TestMethod]
    public void TryToggle_NonToggleItemOrMissingStack_IsRefusedAndChangesNothing()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var stacks = harness.Components.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, player, BuiltInItemIds.HealthPotion, out var potionStack));
        var versionBefore = stacks.GetEntityVersion(player);

        Assert.IsFalse(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, potionStack.StackInstanceId, out _));
        Assert.IsFalse(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, stackInstanceId: uint.MaxValue, out _));

        Assert.AreEqual(versionBefore, stacks.GetEntityVersion(player));
    }

    [TestMethod]
    public void LitUnit_GivesItsHolderOneActiveToggleAndOneSource_AndPuttingItOutTakesBothBack()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;

        var litStackId = harness.Light(player);

        Assert.AreEqual(1, harness.ActiveToggleCount(player));
        Assert.AreEqual(1, harness.HeldSourceCount(player));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(harness.PlayerAuraTile));

        Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, litStackId, out _));

        Assert.AreEqual(0, harness.ActiveToggleCount(player));
        Assert.AreEqual(0, harness.HeldSourceCount(player));
        Assert.AreEqual(0, harness.PoisonStrengthAt(harness.PlayerAuraTile));
    }

    [TestMethod]
    public void TwoLitUnitsInOneStack_AreTwoToggles_AsStrongAsOne_AndEachEndsOnlyItsOwn()
    {
        var harness = BuildWithIdols(2);
        var player = harness.PlayerEntityId;

        harness.Light(player);
        var litStackId = harness.Light(player);

        Assert.AreEqual(2, harness.ActiveToggleCount(player));
        Assert.AreEqual(2, harness.HeldSourceCount(player));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(harness.PlayerAuraTile), "Two sources of one aura are as strong as one.");

        Assert.IsTrue(ToggleItemActions.TryToggle(harness.Components, harness.Items, player, litStackId, out _));

        Assert.AreEqual(1, harness.ActiveToggleCount(player));
        Assert.AreEqual(1, harness.HeldSourceCount(player));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(harness.PlayerAuraTile));
    }

    [TestMethod]
    public void SplittingALitStack_AndCombiningItAgain_KeepsOneToggleAndOneSourcePerLitUnit_AndAnUnlitOneNeverJoins()
    {
        var harness = BuildWithIdols(3);
        var player = harness.PlayerEntityId;
        var inventory = harness.Session.Commands.InventoryCommands;
        harness.Light(player);
        var litStackId = harness.Light(player);

        var splitStackId = inventory.SplitStack(player, litStackId, TransferAmount.Exactly(1));
        Assert.AreEqual((2, 2), (harness.ActiveToggleCount(player), harness.HeldSourceCount(player)));
        Assert.AreEqual(0, inventory.CombineStacks(player, harness.PlainIdolStackId(player), litStackId, TransferAmount.Whole));

        Assert.AreEqual(1, inventory.CombineStacks(player, splitStackId, litStackId, TransferAmount.Whole));
        Assert.AreEqual((2, 2), (harness.ActiveToggleCount(player), harness.HeldSourceCount(player)));
        Assert.AreEqual(2, harness.LitIdolStack(player).Quantity);
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(harness.PlayerAuraTile));
    }

    [TestMethod]
    public void TransferringALitStack_MovesItsToggleAndSourceToTheReceiver_AndItStaysLit()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var receiver = harness.CreatePlacedEntity(OtherPosition);
        var litStackId = harness.Light(player);

        Assert.IsGreaterThan(0, harness.Session.Commands.InventoryCommands.MoveUnits(player, receiver, litStackId, TransferAmount.Whole));

        Assert.AreEqual(0, harness.ActiveToggleCount(player));
        Assert.AreEqual(0, harness.PoisonStrengthAt(harness.PlayerAuraTile));
        Assert.AreEqual(1, harness.ActiveToggleCount(receiver));
        Assert.AreEqual(1, harness.HeldSourceCount(receiver));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(OtherPosition));
        Assert.AreEqual(1, harness.LitIdolStack(receiver).Quantity);

        Assert.IsGreaterThan(0, harness.Session.Commands.InventoryCommands.MoveUnits(receiver, player, litStackId, TransferAmount.Whole));

        Assert.AreEqual(0, harness.ActiveToggleCount(receiver));
        Assert.AreEqual(0, harness.PoisonStrengthAt(OtherPosition));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(harness.PlayerAuraTile));
        Assert.AreEqual(1, harness.LitIdolStack(player).Quantity);
    }

    [TestMethod]
    public void GivingALitStackToTheHolderOfAnother_JoinsThem_AndKeepsOneToggleAndOneSourcePerLitUnit()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var giver = harness.CreatePlacedEntity(OtherPosition);
        InventoryActions.AddItem(harness.Components, giver, BuiltInItemIds.ToxicIdol, quantity: 1);
        var givenLitStackId = harness.Light(giver);
        harness.Light(player);
        Assert.IsGreaterThan(0, harness.Session.Commands.InventoryCommands.MoveUnits(giver, player, givenLitStackId, TransferAmount.Whole));

        Assert.AreEqual(2, harness.LitIdolStack(player).Quantity);
        Assert.AreEqual(2, harness.ActiveToggleCount(player));
        Assert.AreEqual(2, harness.HeldSourceCount(player));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(harness.PlayerAuraTile), "Two sources of one aura are as strong as one.");
    }

    [TestMethod]
    public void LitStackGivenToADeadHolder_RadiatesFromTheCorpse()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var corpse = harness.CreatePlacedEntity(OtherPosition);
        harness.Components.Merge(corpse, new DeadComponent(TestSources.Entity(player), DiedAtFrame: 0));
        var litStackId = harness.Light(player);

        Assert.IsGreaterThan(0, harness.Session.Commands.InventoryCommands.MoveUnits(player, corpse, litStackId, TransferAmount.Whole));

        Assert.AreEqual(1, harness.ActiveToggleCount(corpse));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(OtherPosition));
    }

    [TestMethod]
    public void LitStackHeldOffTheMap_KeepsItsToggleAndReachesNothing_AndRadiatesAgainOnceBackOnAHolderOnTheMap()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var offMapHolder = harness.Ecs.EntityManager.CreateEntity();
        var litStackId = harness.Light(player);

        Assert.IsGreaterThan(0, harness.Session.Commands.InventoryCommands.MoveUnits(player, offMapHolder, litStackId, TransferAmount.Whole));

        Assert.AreEqual(1, harness.ActiveToggleCount(offMapHolder));
        Assert.AreEqual(0, harness.PoisonStrengthAt(harness.PlayerAuraTile));
        Assert.AreEqual(1, harness.LitIdolStack(offMapHolder).Quantity);

        Assert.IsGreaterThan(0, harness.Session.Commands.InventoryCommands.MoveUnits(offMapHolder, player, litStackId, TransferAmount.Whole));

        Assert.AreEqual(0, harness.ActiveToggleCount(offMapHolder));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(harness.PlayerAuraTile));
    }

    [TestMethod]
    public void HolderDies_ALitUnitWithNoPeriodicEffects_KeepsItsToggleAndItsSource()
    {
        var harness = Build();
        var holder = harness.CreatePlacedEntity(OtherPosition);
        InventoryActions.AddItem(harness.Components, holder, BuiltInItemIds.ToxicIdol, quantity: 1);
        harness.Light(holder);
        harness.Components.GetMultiPool<AuraSourceComponent>().Add(holder, new AuraSourceComponent(harness.Session.Catalogs.Auras.Register(TestAuras.Light), power: 4, size: 2));

        harness.Ecs.EventBus.Publish(new EntityDiedEvent(holder, TestSources.Entity(harness.PlayerEntityId)));
        harness.Frame();

        Assert.IsTrue(harness.Components.GetPackedPool<DeadComponent>().Has(holder));
        Assert.AreEqual(1, harness.ActiveToggleCount(holder));
        Assert.AreEqual(1, harness.Components.GetMultiPool<AuraSourceComponent>().CountForEntity(holder), "The unkeyed source ends with its entity; the lit idol's stays.");
        Assert.AreEqual(1, harness.HeldSourceCount(holder));
        Assert.AreEqual(IdolStrength, harness.PoisonStrengthAt(OtherPosition));
    }

    [TestMethod]
    public void DestroyingAHolderWithLitStacks_AddsNoSourceWhileDestroying_AndLeavesNothingOnTheId()
    {
        var harness = Build();
        var holder = harness.CreatePlacedEntity(OtherPosition);
        InventoryActions.AddItem(harness.Components, holder, BuiltInItemIds.ToxicIdol, quantity: 2);
        harness.Light(holder);
        harness.Light(holder);
        var sources = harness.Components.GetMultiPool<AuraSourceComponent>();
        var sourcesAddedWhileDestroying = 0;
        sources.ComponentChanged += (entityId, _) => sourcesAddedWhileDestroying += entityId == holder ? 1 : 0;

        harness.Ecs.EntityManager.DestroyEntity(holder);

        Assert.AreEqual(0, sourcesAddedWhileDestroying);
        Assert.IsFalse(sources.Has(holder));
        Assert.AreEqual(0, harness.ActiveToggleCount(holder));
        Assert.AreEqual(0, harness.PoisonStrengthAt(OtherPosition));
    }

    [TestMethod]
    public void FreeCastToggleItem_FlipsWhileActionLocked_SetsNoLock_AndConsumesNothing()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var freeCastStackId = AddFreeCastIdol(harness, player);
        harness.LockPlayerUntil(1000);

        harness.QueueActivation(freeCastStackId);
        harness.Frame();

        Assert.AreEqual(1, harness.LitIdolStack(player).Quantity);
        Assert.AreEqual(2, harness.IdolCount(player));

        harness.LockPlayerUntil(0);
        harness.QueueActivation(harness.LitIdolStack(player).StackInstanceId);
        harness.Frame();

        Assert.IsFalse(harness.StacksOf(player).Any(Harness.IsLit));
        Assert.AreEqual(2, harness.IdolCount(player));
        Assert.IsFalse(harness.IsPlayerLocked);
    }

    /// <summary>A unit of a Toxic Idol that is switched FreeCast rather than Delayed, added unlit.</summary>
    private static uint AddFreeCastIdol(Harness harness, int entityId) =>
        InventoryActions.AddItemWithOverride(harness.Components, entityId, TestContent.Item(BuiltInItemIds.ToxicIdol) with { Activator = new ToggleItemActivator(new ActionTiming(ActionTimingCategory.FreeCast)) }, quantity: 1);

    [TestMethod]
    public void ImmediateToggleItem_IsRefusedWhileActionLocked_AndSetsTheLockWhenItFlips()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var immediateIdol = TestContent.Item(BuiltInItemIds.ToxicIdol) with { Activator = new ToggleItemActivator(new ActionTiming(ActionTimingCategory.Immediate)) };
        var immediateStackId = InventoryActions.AddItemWithOverride(harness.Components, player, immediateIdol, quantity: 1);
        harness.LockPlayerUntil(1000);

        harness.QueueActivation(immediateStackId);
        harness.Frame();

        Assert.IsFalse(harness.StacksOf(player).Any(Harness.IsLit));

        harness.LockPlayerUntil(0);
        harness.QueueActivation(immediateStackId);
        harness.Frame();

        Assert.AreEqual(1, harness.LitIdolStack(player).Quantity);
        Assert.AreEqual(2, harness.IdolCount(player));
        Assert.IsTrue(harness.IsPlayerLocked);
    }

    [TestMethod]
    public void DisabledStatus_EndsAMatchingWindupAndLitToggle_RefusesNewUses_AndLiftsWhenItExpires()
    {
        var harness = BuildWithIdols(2);
        var player = harness.PlayerEntityId;
        harness.Light(player);
        harness.LockPlayerUntil(0);
        harness.QueueActivation(harness.PlainIdolStackId(player));
        harness.Frame();
        Assert.IsTrue(harness.Components.GetPackedPool<PendingWindupComponent>().Has(player), "The Toxic Idol is Delayed: lighting the second winds up.");
        Assert.AreEqual(1, harness.ActiveToggleCount(player));

        var rules = harness.Components.GetMultiPool<DisabledActivationComponent>();
        DisabledActivations.Grant(rules, player, GameplayTagQuery.Any([GameTags.ItemToggle]), FrameDeadline.After(harness.CurrentFrame, 30));

        Assert.IsFalse(harness.Components.GetPackedPool<PendingWindupComponent>().Has(player), "A matching windup is cancelled the moment the rule lands.");
        Assert.AreEqual(0, harness.ActiveToggleCount(player), "A matching lit toggle is switched off.");
        Assert.IsFalse(harness.StacksOf(player).Any(Harness.IsLit));

        harness.LockPlayerUntil(0);
        harness.QueueActivation(harness.PlainIdolStackId(player));
        harness.Frame();
        Assert.IsFalse(harness.Components.GetPackedPool<PendingWindupComponent>().Has(player), "While Disabled, lighting one is refused.");

        for (var frame = 0; frame < 31; frame++)
        {
            harness.Frame();
        }

        Assert.AreEqual(0, rules.CountForEntity(player), "The rule ends when it expires.");
        harness.LockPlayerUntil(0);
        harness.QueueActivation(harness.PlainIdolStackId(player));
        harness.Frame();
        Assert.IsTrue(harness.Components.GetPackedPool<PendingWindupComponent>().Has(player));
    }

    [TestMethod]
    public void ToggleItemWithACooldown_EachUnitCoolsOnItsOwn_RefusesUntilItEnds_AndMergesBackAfter()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var coolingIdol = TestContent.Item(BuiltInItemIds.ToxicIdol) with { Activator = new ToggleItemActivator(new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 1, CooldownFrames: 60)) };
        var readyStackId = InventoryActions.AddItemWithOverride(harness.Components, player, coolingIdol, quantity: 2);
        harness.LockPlayerUntil(0);
        List<InventoryItemStackComponent> CoolingStacks() => harness.StacksOf(player).Where(stack => stack.CooldownReadyAtFrame != FrameDeadline.Never).ToList();

        harness.QueueActivation(readyStackId);
        harness.Frame();

        var firstCooling = CoolingStacks().Single();
        Assert.IsTrue(Harness.IsLit(firstCooling));
        Assert.AreEqual(1, harness.StacksOf(player).Single(stack => stack.StackInstanceId == readyStackId).Quantity, "The ready unit stays in its own stack, still usable.");

        harness.Frame();
        harness.QueueActivation(readyStackId);
        harness.Frame();

        Assert.AreEqual(2, CoolingStacks().Count(Harness.IsLit), "The second unit lights at once: the first unit's cooldown is its own.");

        harness.Frame();
        harness.QueueActivation(firstCooling.StackInstanceId);
        harness.Frame();

        Assert.AreEqual(2, CoolingStacks().Count(Harness.IsLit), "A cooling unit can't be put out until its cooldown ends.");

        for (var frame = 0; frame < 60; frame++)
        {
            harness.Frame();
        }

        Assert.IsEmpty(CoolingStacks());
        var litStacks = harness.StacksOf(player).Where(stack => Harness.IsLit(stack) && stack.Override?.Activator?.Timing.CooldownFrames == 60).ToList();
        Assert.HasCount(1, litStacks, "Once cooled, the two lit units are interchangeable again and share a stack.");
        Assert.AreEqual(2, litStacks[0].Quantity);
    }

    [TestMethod]
    public void DelayedToggleItem_WhoseCooldownEndsBeforeItsWindup_StillLightsAUnit()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var slowIdol = TestContent.Item(BuiltInItemIds.ToxicIdol) with { Activator = new ToggleItemActivator(new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 30, CooldownFrames: 10)) };
        var readyStackId = InventoryActions.AddItemWithOverride(harness.Components, player, slowIdol, quantity: 2);
        harness.LockPlayerUntil(0);

        harness.QueueActivation(readyStackId);
        harness.Frame();
        Assert.IsTrue(harness.Components.GetPackedPool<PendingWindupComponent>().Has(player));

        for (var frame = 0; frame < 31; frame++)
        {
            harness.Frame();
        }

        Assert.IsFalse(harness.Components.GetPackedPool<PendingWindupComponent>().Has(player));
        Assert.AreEqual(1, harness.StacksOf(player).Where(Harness.IsLit).Sum(stack => stack.Quantity), "The cooling stack merged back mid-windup, and the windup followed its unit.");
    }

    [TestMethod]
    public void ImmediateToggleItem_PuttingItOut_WaitsForTheActionLock_AndSetsIt()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        var immediateIdol = TestContent.Item(BuiltInItemIds.ToxicIdol) with { Activator = new ToggleItemActivator(new ActionTiming(ActionTimingCategory.Immediate)) };
        InventoryActions.AddItemWithOverride(harness.Components, player, immediateIdol, quantity: 1);
        var litStackId = InventoryActions.AddItemWithOverride(harness.Components, player, immediateIdol with { Activator = new ToggleItemActivator(new ActionTiming(ActionTimingCategory.Immediate), IsToggledOn: true) }, quantity: 1);
        harness.LockPlayerUntil(1000);

        harness.QueueActivation(litStackId);
        harness.Frame();

        Assert.AreEqual(1, harness.LitIdolStack(player).Quantity, "Putting an Immediate toggle out waits for the lock, as an action's does.");

        harness.LockPlayerUntil(0);
        harness.QueueActivation(litStackId);
        harness.Frame();

        Assert.IsFalse(harness.StacksOf(player).Any(Harness.IsLit));
        Assert.IsTrue(harness.IsPlayerLocked);
    }

    [TestMethod]
    public void CanQueueItemActivation_AFreeCastItemIsNotHeldByTheActionLock_AndAPotionIs()
    {
        var harness = Build();
        var player = harness.PlayerEntityId;
        harness.LockPlayerUntil(1000);
        var stacks = harness.Components.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, player, BuiltInItemIds.HealthPotion, out var potionStack));
        var playerCommands = harness.Session.Commands.PlayerCommands;
        var plainIdolStackId = harness.PlainIdolStackId(player);
        var freeCastStackId = AddFreeCastIdol(harness, player);
        Assert.IsFalse(playerCommands.CanQueueItemActivation(plainIdolStackId), "The Toxic Idol itself is Delayed, so it waits for the lock.");

        Assert.IsTrue(playerCommands.CanQueueItemActivation(freeCastStackId));
        Assert.IsFalse(playerCommands.CanQueueItemActivation(potionStack.StackInstanceId));

        Assert.IsTrue(playerCommands.QueueItemActivation(freeCastStackId, TestSelections.At(PlayerPosition)));
        Assert.IsTrue(harness.Components.GetPackedPool<PendingItemActivationComponent>().Has(player), "A FreeCast item is written at once, lock or no lock.");
    }
}
