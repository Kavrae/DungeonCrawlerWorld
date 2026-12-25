using Engine.ECS.Components;
using Engine.Math;
using Game.Blueprints.Composites;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Effects;
using Game.Modules.Actions.Components;
using Game.Modules.Actions.Effects;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Spawning;
using Game.Views;
using Game.World;

namespace Tests.GameTests.Modules.Inventory;

/// <summary>A hotkey expansion unlocks hotkey slots for the player alone; anything else with an inventory holds more stacks instead, unless that inventory is unlimited.</summary>
[TestClass]
public sealed class InventoryStackExpansionTests
{
    private static readonly Vector3Int CreaturePosition = new(5, 5, (int)MapLayer.Ground);

    private sealed record Session(GameBuildPassResult Build, int GoblinId)
    {
        public ComponentManager Components => Build.EcsContext.ComponentManager;

        public EffectOutcome Expand(int targetEntityId, byte slots) =>
            new HotkeyExpansionGrant(slots).Apply(EffectContext.FromEntity(Build.Context.EffectServices, GoblinId, targetEntityId, TestActivatables.Action(), Build.Context.SimulationClock.CurrentFrame));

        public bool HasRoomFor(int entityId, int stackCount) =>
            InventoryCapacity.HasRoomForNewStacks(Components, entityId, Build.Context.PlayerQuery, stackCount);
    }

    private static Session BuildSession()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(40, 40, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(CreaturePosition);
        var goblinId = build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(Goblin.Id), CreaturePosition) with { Seed = 1 });
        build.EcsContext.ComponentManager.GetPackedPool<InventoryComponent>().Merge(goblinId, new InventoryComponent());
        return new Session(build, goblinId);
    }

    [TestMethod]
    public void OnACreatureWithAnInventory_RaisesItsStackCapacityBySlots_EachTime()
    {
        var session = BuildSession();

        Assert.AreEqual(EffectOutcome.Applied, session.Expand(session.GoblinId, 5));
        Assert.AreEqual(EffectOutcome.Applied, session.Expand(session.GoblinId, 5));

        var heldStackCount = session.Components.GetMultiPool<InventoryItemStackComponent>().CountForEntity(session.GoblinId);
        Assert.AreEqual(10, session.Components.GetPackedPool<InventoryStackCapacityBonusComponent>().GetReadonly(session.GoblinId).ExtraStackCount);
        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount + 10, new InventoryView(session.Components, session.Build.Context.Items, session.Build.World).StackCapacityOf(session.GoblinId));
        Assert.IsTrue(session.HasRoomFor(session.GoblinId, InventoryCapacity.MaxNonPlayerStackCount + 10 - heldStackCount));
        Assert.IsFalse(session.HasRoomFor(session.GoblinId, InventoryCapacity.MaxNonPlayerStackCount + 11 - heldStackCount));
    }

    [TestMethod]
    public void OnAnUnlimitedInventory_GainsNothing()
    {
        var session = BuildSession();
        session.Components.GetPackedPool<UnlimitedStackCountComponent>().Add(session.GoblinId, new UnlimitedStackCountComponent());

        Assert.AreEqual(EffectOutcome.NoEffect, session.Expand(session.GoblinId, 5));

        Assert.IsFalse(session.Components.GetPackedPool<InventoryStackCapacityBonusComponent>().Has(session.GoblinId));
    }

    [TestMethod]
    public void OnACreatureWithNoInventory_GainsNothing()
    {
        var session = BuildSession();
        session.Components.RemoveComponent<InventoryComponent>(session.GoblinId);

        Assert.AreEqual(EffectOutcome.NoEffect, session.Expand(session.GoblinId, 5));

        Assert.IsFalse(session.Components.GetPackedPool<InventoryStackCapacityBonusComponent>().Has(session.GoblinId));
    }

    [TestMethod]
    public void OnACreatureThatIsNotThePlayer_GrowsItsInventory_EvenWithHotkeys()
    {
        var session = BuildSession();
        session.Components.GetPackedPool<HotkeyExpansionUnlockComponent>().Add(session.GoblinId, new HotkeyExpansionUnlockComponent(0));

        Assert.AreEqual(EffectOutcome.Applied, session.Expand(session.GoblinId, 5));

        Assert.AreEqual(0, session.Components.GetPackedPool<HotkeyExpansionUnlockComponent>().GetReadonly(session.GoblinId).UnlockedSlotCount);
        Assert.AreEqual(5, session.Components.GetPackedPool<InventoryStackCapacityBonusComponent>().GetReadonly(session.GoblinId).ExtraStackCount);
    }

    [TestMethod]
    public void OnThePlayer_UnlocksSlots_AndLeavesItsInventoryAlone()
    {
        var session = BuildSession();
        var playerId = session.Build.Factory.Spawn(SpawnRequest.At(session.Build.Context.Definitions.GetId(Player.Id), CreaturePosition + new Vector3Int(3, 0, 0)) with { Seed = 1 });
        session.Build.World.PlayerEntityId = playerId;
        var unlockedBefore = session.Components.GetPackedPool<HotkeyExpansionUnlockComponent>().GetReadonly(playerId).UnlockedSlotCount;

        Assert.AreEqual(EffectOutcome.Applied, session.Expand(playerId, 5));

        Assert.AreEqual(unlockedBefore + 5, session.Components.GetPackedPool<HotkeyExpansionUnlockComponent>().GetReadonly(playerId).UnlockedSlotCount);
        Assert.IsFalse(session.Components.GetPackedPool<InventoryStackCapacityBonusComponent>().Has(playerId));
    }
}
