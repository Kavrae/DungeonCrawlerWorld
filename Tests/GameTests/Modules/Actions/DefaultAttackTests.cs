using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Blueprints.Composites;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Inventory;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

/// <summary>The DefaultAttack slot: what a race puts in it for the player, and what it refuses to hold.</summary>
[TestClass]
public sealed class DefaultAttackTests
{
    private static GameSession Build() =>
        GameBootstrapper.Build(ValidatedMods.None, new Map(new MapBounds(0, 0, 32, 32, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);

    private static int Spawn(GameSession session, Guid blueprintId) =>
        session.Internals.Factory.Spawn(SpawnRequest.At(session.Catalogs.Definitions.GetId(blueprintId), new Vector3Int(5, 5, 0)));

    private static Guid SpawnedWithKit(GameSession session, params Guid[] races)
    {
        var id = session.Catalogs.Definitions.Compose([.. races, PlayerKit.Id]);
        var entityId = session.Internals.Factory.Spawn(SpawnRequest.At(id, new Vector3Int(5, 5, 0)));
        return session.Views.HotkeyBindingView.TryGetBoundAction(entityId, HotkeySlot.DefaultAttack, out var actionId) ? actionId : Guid.Empty;
    }

    [TestMethod]
    public void EveryBuiltInRace_NamesADefaultAttackTheSlotCanHold()
    {
        foreach (var race in new[] { Human.Definition, Goblin.Definition, Fairy.Definition, Ghost.Definition, Rat.Definition })
        {
            Assert.IsNotNull(race.Race!.DefaultAttack, race.Name);
            var action = TestContent.Action(race.Race.DefaultAttack.Value);
            Assert.IsTrue(DefaultAttacks.CanBe(action), race.Name);
            Assert.AreEqual(ActionTimingCategory.Immediate, action.Activator.Timing.Category, race.Name);
            Assert.IsEmpty(action.ActivationEffects, $"{race.Name}'s costs nothing.");
            Assert.IsFalse(race.Actions.Any(grant => grant.ActionId == action.Id), $"{race.Name}: only the player is given it.");
        }
    }

    [TestMethod]
    public void TheMeleeDefaultAttacks_ReachOneAdjacentTile_AndNeverTheirUsersOwn()
    {
        foreach (var actionId in new[] { BuiltInActionIds.Punch, BuiltInActionIds.Claw, BuiltInActionIds.ChillingTouch })
        {
            var targeting = TestContent.Action(actionId).Activator.Targeting;
            Assert.AreEqual(TargetShape.SingleTarget, targeting.Shape);
            Assert.AreEqual(1, targeting.MinimumRange);
            Assert.AreEqual(1, targeting.MaximumRange);
        }
    }

    [TestMethod]
    public void ThePlayer_SpawnsWithTheirRacesAttack_GrantedAndBound_AndDodgeStillOnF()
    {
        var session = Build();

        var playerId = Spawn(session, Player.Id);

        var bindings = session.Views.HotkeyBindingView;
        Assert.IsTrue(bindings.TryGetBoundAction(playerId, HotkeySlot.DefaultAttack, out var bound));
        Assert.AreEqual(BuiltInActionIds.Punch, bound);
        Assert.IsTrue(session.Views.EntityActions.Has(playerId, BuiltInActionIds.Punch));
        Assert.IsTrue(bindings.TryGetBoundAction(playerId, HotkeySlot.Utility1, out var utility));
        Assert.AreEqual(BuiltInActionIds.Dodge, utility);
    }

    [TestMethod]
    public void AHybridPlayer_GetsTheirFirstRacesAttack() =>
        Assert.AreEqual(BuiltInActionIds.ChillingTouch, SpawnedWithKit(Build(), Ghost.Id, Human.Id));

    [TestMethod]
    public void APlayerOfARaceNamingNoAttack_StartsWithTheSlotEmpty()
    {
        var session = Build();
        session.Catalogs.Definitions.Register(Human.Definition with { Race = Human.Definition.Race! with { DefaultAttack = null } });

        Assert.AreEqual(Guid.Empty, SpawnedWithKit(session, Human.Id));
    }

    [TestMethod]
    public void ACreature_IsNotGivenItsRacesDefaultAttack()
    {
        var session = Build();

        var goblinId = Spawn(session, Goblin.Id);
        session.Internals.Factory.Skeletons.EnsureBuilt(goblinId);

        Assert.IsTrue(session.Views.EntityActions.Has(goblinId, BuiltInActionIds.QuickAttack));
        Assert.IsFalse(session.Views.EntityActions.Has(goblinId, BuiltInActionIds.Claw));
    }

    [TestMethod]
    public void TheSlot_TakesAnyActionAimedAtSomeoneElse()
    {
        var session = Build();
        var playerId = Spawn(session, Player.Id);

        foreach (var actionId in new[] { BuiltInActionIds.MagicMissile, BuiltInActionIds.Fireball, BuiltInActionIds.QuickAttack })
        {
            Assert.IsTrue(session.Commands.HotkeyBindingCommands.TryBindAction(playerId, HotkeySlot.DefaultAttack, actionId));
            Assert.IsTrue(session.Views.HotkeyBindingView.TryGetBoundAction(playerId, HotkeySlot.DefaultAttack, out var bound));
            Assert.AreEqual(actionId, bound);
        }
    }

    [TestMethod]
    public void TheSlot_RefusesTogglesDodgesSelfOnlyActionsItemsAndMenuCommands_AndKeepsItsBinding()
    {
        var session = Build();
        var playerId = Spawn(session, Player.Id);
        var commands = session.Commands.HotkeyBindingCommands;
        Assert.IsTrue(session.Views.HotkeyBindingView.TryGetBoundItem(playerId, HotkeySlot.Slot1, out var potionStackId));

        foreach (var actionId in new[] { BuiltInActionIds.ToxicAura, BuiltInActionIds.Lantern, BuiltInActionIds.Dodge, BuiltInActionIds.Heal, BuiltInActionIds.BattleFury, Guid.NewGuid() })
        {
            Assert.IsFalse(commands.TryBindAction(playerId, HotkeySlot.DefaultAttack, actionId), actionId.ToString());
        }

        Assert.IsFalse(commands.TryBindItem(playerId, HotkeySlot.DefaultAttack, potionStackId));
        Assert.IsFalse(commands.TryBindMenuCommand(playerId, HotkeySlot.DefaultAttack, BuiltInMenuCommandIds.Inventory));

        Assert.IsTrue(session.Views.HotkeyBindingView.TryGetBoundAction(playerId, HotkeySlot.DefaultAttack, out var bound));
        Assert.AreEqual(BuiltInActionIds.Punch, bound);
        Assert.IsTrue(commands.TryBindAction(playerId, HotkeySlot.Slot4, BuiltInActionIds.Heal), "Every other slot still takes them.");
    }
}
