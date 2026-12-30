using Engine.Math;
using Engine.Tiles;
using Game.Admin;
using Game.Blueprints;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Spawning;

/// <summary>An entity that gained a second race, through the real factory: one body, that can be hurt in any part.</summary>
[TestClass]
public sealed class HybridBodyTests
{
    private static GameSession Build() =>
        GameBootstrapper.Build(ValidatedMods.None, new Map(new MapBounds(0, 0, 32, 32, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);

    /// <summary>Spawns a creature of races, in order, named so that even a Human -- which has no name of its own -- can be spawned.</summary>
    private static int Spawn(GameSession session, int x, params Guid[] races)
    {
        var blueprintId = session.Catalogs.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Test creature")
        {
            Includes = races,
            Appearance = new AppearanceFacet { Name = "Test creature" },
        });
        return session.Internals.Factory.Spawn(SpawnRequest.At(blueprintId, new Vector3Int(x, 5, (int)MapLayer.Ground)));
    }

    private static int SpawnThenApply(GameSession session, Guid firstRace, Guid secondRace)
    {
        var entityId = Spawn(session, x: 5, firstRace);
        session.Internals.Factory.Apply(entityId, session.Catalogs.Definitions.GetId(secondRace));
        return entityId;
    }

    private static IEnumerable<object[]> Pairs =>
    [
        [Goblin.Id, Human.Id, 11],
        [Human.Id, Goblin.Id, 11],
        [Human.Id, Rat.Id, 15],
        [Rat.Id, Human.Id, 15],
        [Goblin.Id, Rat.Id, 15],
    ];

    [TestMethod]
    [DynamicData(nameof(Pairs))]
    public void AnUnhurtHybrid_HitInEveryPart_KeepsEachPartsOwnHealth(Guid firstRace, Guid secondRace, int expectedCount)
    {
        var session = Build();
        var entityId = SpawnThenApply(session, firstRace, secondRace);
        var bodyParts = session.Views.EntityBodyParts;
        Assert.AreEqual(expectedCount, bodyParts.Count(entityId));

        for (var partId = 0; partId < expectedCount; partId++)
        {
            Assert.IsTrue(bodyParts.TryGet(entityId, partId, out var before));
            Assert.AreEqual(before.BaseMaximumHealth, before.CurrentHealth, $"{before.Name} is unhurt until it is hit.");

            bodyParts.Damage(entityId, partId, amount: 0.5f, EmptyPools.Multi<Game.Modules.StatModifiers.Components.StatModifierComponent>(), now: 0, lockoutFrames: 0, out _);

            Assert.IsTrue(bodyParts.TryGet(entityId, partId, out var after));
            Assert.AreEqual(before.BaseMaximumHealth - 0.5f, after.CurrentHealth, 0.001f, before.Name);
        }
    }

    [TestMethod]
    public void AHybridSpawnedAsOne_HasTheSameBodyAsOneThatGainedTheRace()
    {
        var session = Build();
        var composed = Spawn(session, x: 9, Human.Id, Rat.Id);
        var gained = SpawnThenApply(session, Human.Id, Rat.Id);

        Assert.AreNotEqual(EntityFactory.NoEntity, composed);
        CollectionAssert.AreEqual(NamesOf(session, composed), NamesOf(session, gained));
    }

    [TestMethod]
    public void APartIdPastTheBody_ChangesNothing_EvenOnAHurtEntity()
    {
        var session = Build();
        var entityId = Spawn(session, x: 5, Goblin.Id);
        var bodyParts = session.Views.EntityBodyParts;
        bodyParts.Damage(entityId, partId: 0, amount: 1, EmptyPools.Multi<Game.Modules.StatModifiers.Components.StatModifierComponent>(), now: 0, lockoutFrames: 0, out _);

        bodyParts.SetCurrentHealth(entityId, partId: 11, value: 7);

        Assert.AreEqual(0f, session.EcsContext.ComponentManager.GetPackedPool<BodyPartStateComponent>().GetReadonly(entityId).CurrentHealthOf(11));
    }

    [TestMethod]
    public void AdminApply_OffersEveryRace()
    {
        var session = Build();
        var definitions = session.Catalogs.Definitions;
        var offered = new BlueprintAdminCommands(session.Internals.Factory, definitions, session.Internals.ClassGrants, session.Internals.ClassAdvancement, session.World).Applicable().Select(choice => choice.BlueprintId).ToHashSet();

        foreach (var race in new[] { Human.Id, Goblin.Id, Fairy.Id, Ghost.Id, Rat.Id })
        {
            Assert.Contains(definitions.GetId(race), offered, definitions.Get(definitions.GetId(race)).Name);
        }
    }

    private static List<string> NamesOf(GameSession session, int entityId)
    {
        var names = new List<string>();
        foreach (var part in session.Views.EntityBodyParts.Parts(entityId))
        {
            names.Add(part.Name);
        }

        return names;
    }
}
