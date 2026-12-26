using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tags;
using Engine.Tiles;
using Game.Blueprints;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.BodyPartEffects.Components;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Spawning;
using Game.Tags;
using Game.World;

namespace Tests.GameTests.Spawning;

/// <summary>The two races that once had simple health: a Fairy's wings and a Ghost's Binding, and what they become beside a Goblin.</summary>
[TestClass]
public sealed class FairyAndGhostBodyTests
{
    private const float Tolerance = 0.01f;

    private static readonly Vector3Int CreaturePosition = new(5, 5, (int)MapLayer.Ground);

    private static GameBuildPassResult Build()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(20, 20, 3)), sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(CreaturePosition);
        return build;
    }

    private static int Spawn(GameBuildPassResult build, params Guid[] races)
    {
        var blueprintId = build.Context.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Test creature")
        {
            Includes = races,
            Appearance = new AppearanceFacet { Name = "Test creature" },
        });
        return build.Factory.Spawn(SpawnRequest.At(blueprintId, CreaturePosition));
    }

    private static Dictionary<string, BodyPartView> PartsOf(GameBuildPassResult build, int entityId)
    {
        var parts = new Dictionary<string, BodyPartView>();
        foreach (var part in build.Context.EffectServices.BodyParts.Parts(entityId))
        {
            parts.Add(part.Name, part);
        }

        return parts;
    }

    private static void Hit(GameBuildPassResult build, int entityId, BodyPartType partType, GameplayTag damageType, short amount)
    {
        var context = new EffectContext(build.Context.EffectServices, ActionSource.Admin, GrantorId: Guid.Empty, SourceEntityId: null, entityId, "Test", default, build.Context.SimulationClock.CurrentFrame);
        new DirectDamage(damageType, amount, amount) { BodyPart = BodyPartTargeting.Of(partType) }.Apply(in context);
    }

    private static bool IsDead(GameBuildPassResult build, int entityId) => build.Context.EffectServices.DeadEntities.Has(entityId);

    private static void Simulate(GameBuildPassResult build, int frames)
    {
        var start = build.Context.SimulationClock.CurrentFrame;
        for (var frame = start + 1; frame <= start + frames; frame++)
        {
            build.EcsContext.Update(new EngineTime(TimeSpan.FromSeconds(frame / 60d), TimeSpan.FromSeconds(1 / 60d), false, frame));
        }
    }

    [TestMethod]
    public void AGhost_LivesWithEveryOtherPartDestroyed_AndDiesWithItsBinding()
    {
        var build = Build();
        var ghost = Spawn(build, Ghost.Id);

        foreach (var partType in (BodyPartType[])[BodyPartType.Head, BodyPartType.Torso, BodyPartType.Arm, BodyPartType.Arm, BodyPartType.Hand, BodyPartType.Hand])
        {
            Hit(build, ghost, partType, GameTags.DamageMagic, 40);
        }

        Simulate(build, frames: 2);
        Assert.IsTrue(PartsOf(build, ghost).Values.All(part => part.IsDisabled != (part.Name == "Binding")));
        Assert.IsFalse(IsDead(build, ghost));

        Hit(build, ghost, BodyPartType.Binding, GameTags.DamageMagic, 40);
        Simulate(build, frames: 2);
        Assert.IsTrue(IsDead(build, ghost));
    }

    [TestMethod]
    public void AGhostsParts_AreUntouchedByWhatItIsImmuneTo()
    {
        var build = Build();
        var ghost = Spawn(build, Ghost.Id);

        Hit(build, ghost, BodyPartType.Binding, GameTags.DamagePhysicalSlashing, 40);

        Assert.AreEqual(10f, PartsOf(build, ghost)["Binding"].CurrentHealth);
    }

    [TestMethod]
    public void AFairyWithNoWorkingLegs_IsSlowedOnlyOnceBothWingsAreGone()
    {
        var build = Build();
        var fairy = Spawn(build, Fairy.Id);
        var movementDisabled = build.EcsContext.ComponentManager.GetPackedPool<MovementDisabledComponent>();
        foreach (var partType in (BodyPartType[])[BodyPartType.Leg, BodyPartType.Leg, BodyPartType.Foot, BodyPartType.Foot, BodyPartType.Wing])
        {
            Hit(build, fairy, partType, GameTags.DamageMagic, 40);
        }

        Simulate(build, frames: 61);
        Assert.IsFalse(movementDisabled.Has(fairy), "One wing still works.");

        Hit(build, fairy, BodyPartType.Wing, GameTags.DamageMagic, 40);
        Simulate(build, frames: 61);
        Assert.IsTrue(movementDisabled.Has(fairy));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "Goblin first")]
    [DataRow(false, DisplayName = "Fairy first")]
    public void AGoblinFairy_AveragesTheSharedParts_AndKeepsTheWings(bool isGoblinFirst)
    {
        var build = Build();

        var parts = PartsOf(build, isGoblinFirst ? Spawn(build, Goblin.Id, Fairy.Id) : Spawn(build, Fairy.Id, Goblin.Id));

        Assert.HasCount(13, parts);
        Assert.AreEqual(255f, parts.Values.Sum(part => part.BaseMaximumHealth), Tolerance);
        Assert.AreEqual(52f, parts["Head"].BaseMaximumHealth, Tolerance);
        Assert.AreEqual(10f, parts["Left Wing"].BaseMaximumHealth, Tolerance);
    }

    [TestMethod]
    public void AGoblinGhost_GainsTheBindingBesideTheGoblinsVitalParts()
    {
        var build = Build();

        var parts = PartsOf(build, Spawn(build, Goblin.Id, Ghost.Id));

        Assert.HasCount(12, parts);
        Assert.AreEqual(305f, parts.Values.Sum(part => part.BaseMaximumHealth), Tolerance);
        CollectionAssert.AreEquivalent(new[] { "Head", "Torso", "Internal", "Binding" }, parts.Values.Where(part => part.IsVital).Select(part => part.Name).ToArray());
    }
}
