using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Blueprints.Classes;
using Game.Blueprints.Composites;
using Game.Blueprints.Objects;
using Game.Blueprints.Parts;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Spawning;
using Game.Tags;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Spawning;

/// <summary>A race with body parts and one with simple health on the same entity: one body, scaled by both, and never both kinds of health.</summary>
[TestClass]
public sealed class SimpleHealthRaceTests
{
    private const float Tolerance = 0.01f;
    private const float GoblinTotal = 390f;
    private const float FairyMaximum = 100f;
    private const float GhostMaximum = 50f;

    private static GameBuildPassResult Build()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(20, 20, 3)), sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(new Vector3Int(5, 5, (int)MapLayer.Ground));
        return build;
    }

    private int _nextColumn = 5;

    private int Spawn(GameBuildPassResult build, params Guid[] includes)
    {
        var blueprintId = build.Context.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Test creature")
        {
            Includes = includes,
            Appearance = new AppearanceFacet { Name = "Test creature", Description = "A test.", Glyph = "c", GlyphColor = Color.White, SpriteId = AppearanceFacet.NoSprite },
        });
        return build.Factory.Spawn(SpawnRequest.At(blueprintId, new Vector3Int(_nextColumn++, 5, (int)MapLayer.Ground)));
    }

    private static void Apply(GameBuildPassResult build, int entityId, Guid blueprintId) =>
        build.Factory.Apply(entityId, build.Context.Definitions.GetId(blueprintId));

    private static EntityBodyParts BodyParts(GameBuildPassResult build) => build.Context.EffectServices.BodyParts;

    private static List<BodyPartView> PartsOf(GameBuildPassResult build, int entityId)
    {
        var parts = new List<BodyPartView>();
        foreach (var part in BodyParts(build).Parts(entityId))
        {
            parts.Add(part);
        }

        return parts;
    }

    private static bool HasSimpleHealth(GameBuildPassResult build, int entityId) => build.Context.EffectServices.Health.Has(entityId);

    private static SimpleHealthComponent SimpleHealthOf(GameBuildPassResult build, int entityId) => build.Context.EffectServices.Health.GetReadonly(entityId);

    private static void SetSimpleHealth(GameBuildPassResult build, int entityId, float currentHealth)
    {
        using var health = build.Context.EffectServices.Health.Write(entityId);
        health.Value.CurrentHealth = currentHealth;
    }

    /// <summary>Asserts entityId has a goblin's eleven parts, their maximums adding up to baseTotal in a goblin's proportions, each at fraction of its maximum times modifier, and no simple health.</summary>
    private static void AssertGoblinBody(GameBuildPassResult build, int entityId, float baseTotal, float fraction = 1f, float modifier = 1f)
    {
        var parts = PartsOf(build, entityId);
        Assert.IsFalse(HasSimpleHealth(build, entityId), "Both kinds of health at once.");
        Assert.HasCount(11, parts);
        foreach (var part in parts)
        {
            var expectedMaximum = Goblin.BodyParts[part.PartId].BaseMaximumHealth * baseTotal / GoblinTotal;
            Assert.AreEqual(expectedMaximum, part.BaseMaximumHealth, Tolerance, part.Name);
            Assert.AreEqual(expectedMaximum * modifier * fraction, part.CurrentHealth, Tolerance, part.Name);
        }
    }

    private static EffectContext ContextFor(GameBuildPassResult build, int entityId) =>
        new(build.Context.EffectServices, ActionSource.Admin, GrantorId: Guid.Empty, SourceEntityId: null, entityId, "Test", default, build.Context.SimulationClock.CurrentFrame);

    private static void Simulate(GameBuildPassResult build, int frames)
    {
        var start = build.Context.SimulationClock.CurrentFrame;
        for (var frame = start + 1; frame <= start + frames; frame++)
        {
            build.EcsContext.Update(new EngineTime(TimeSpan.FromSeconds(frame / 60d), TimeSpan.FromSeconds(1 / 60d), false, frame));
        }
    }

    private static float CurrentTotal(GameBuildPassResult build, int entityId) => PartsOf(build, entityId).Sum(part => part.CurrentHealth);

    [TestMethod]
    [DataRow(true, DisplayName = "Goblin first")]
    [DataRow(false, DisplayName = "Fairy first")]
    public void AGoblinFairy_HasAGoblinsPartsAtTheAverageTotal_HoweverItCameToBe(bool isGoblinFirst)
    {
        var build = Build();
        var (first, second) = isGoblinFirst ? (Goblin.Id, Fairy.Id) : (Fairy.Id, Goblin.Id);

        var spawned = Spawn(build, first, second);
        var gained = Spawn(build, first);
        Apply(build, gained, second);

        AssertGoblinBody(build, spawned, (GoblinTotal + FairyMaximum) / 2f);
        AssertGoblinBody(build, gained, (GoblinTotal + FairyMaximum) / 2f);
        Assert.IsFalse(build.EcsContext.ComponentManager.GetPackedPool<BodyPartStateComponent>().Has(gained), "Unhurt, so it needs no state of its own.");
    }

    [TestMethod]
    public void TheBuiltInGoblinFairy_HasBodyPartsOnly()
    {
        var build = Build();

        var entityId = build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(GoblinFairy.Id), new Vector3Int(5, 5, (int)MapLayer.Ground)));

        AssertGoblinBody(build, entityId, 245f);
    }

    [TestMethod]
    public void AHalfDeadFairyThatGainsGoblin_HasEveryPartAtHalf()
    {
        var build = Build();
        var entityId = Spawn(build, Fairy.Id);
        SetSimpleHealth(build, entityId, 50f);

        Apply(build, entityId, Goblin.Id);

        AssertGoblinBody(build, entityId, 245f, fraction: 0.5f);
        Assert.IsFalse(PartsOf(build, entityId).Any(part => part.IsDisabled));
    }

    [TestMethod]
    public void AHalfDeadFairyBossThatGainsGoblin_IsAtHalfOfItsDoubledMaximums()
    {
        var build = Build();
        var entityId = Spawn(build, Fairy.Id, Boss.Id);
        Assert.AreEqual(2f * FairyMaximum, SimpleHealthOf(build, entityId).CurrentHealth);
        SetSimpleHealth(build, entityId, FairyMaximum);

        Apply(build, entityId, Goblin.Id);

        AssertGoblinBody(build, entityId, 245f, fraction: 0.5f, modifier: 2f);
    }

    [TestMethod]
    public void AHurtGoblinThatGainsFairy_KeepsWhatEachPartIsMissing()
    {
        var build = Build();
        var entityId = Spawn(build, Goblin.Id);
        BodyParts(build).Damage(entityId, partId: 1, amount: 30, EmptyPools.Multi<Game.Modules.StatModifiers.Components.StatModifierComponent>(), now: 0, lockoutFrames: 0, out _);

        Apply(build, entityId, Fairy.Id);

        Assert.IsFalse(HasSimpleHealth(build, entityId));
        foreach (var part in PartsOf(build, entityId))
        {
            Assert.AreEqual(part.BaseMaximumHealth - (part.PartId == 1 ? 30f : 0f), part.CurrentHealth, Tolerance, part.Name);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TwoRacesWithoutBodyParts_AverageTheirSimpleHealth(bool isSpawnedAsBoth)
    {
        var build = Build();
        var entityId = isSpawnedAsBoth ? Spawn(build, Fairy.Id, Ghost.Id) : Spawn(build, Fairy.Id);
        if (!isSpawnedAsBoth)
        {
            Apply(build, entityId, Ghost.Id);
        }

        var health = SimpleHealthOf(build, entityId);

        Assert.IsEmpty(PartsOf(build, entityId));
        Assert.AreEqual((FairyMaximum + GhostMaximum) / 2f, health.BaseMaximumHealth, Tolerance);
        Assert.AreEqual(health.BaseMaximumHealth, health.CurrentHealth, Tolerance);
    }

    [TestMethod]
    public void AThirdRaceWithoutBodyParts_ChangesNoHealth()
    {
        var build = Build();
        var hybrid = Spawn(build, Goblin.Id, Human.Id);
        var before = PartsOf(build, hybrid);
        var simple = Spawn(build, Fairy.Id, Ghost.Id);

        Apply(build, hybrid, Fairy.Id);
        Apply(build, simple, Goblin.Id);

        CollectionAssert.AreEqual(before, PartsOf(build, hybrid));
        Assert.IsFalse(HasSimpleHealth(build, hybrid));
        Assert.AreEqual(75f, SimpleHealthOf(build, simple).BaseMaximumHealth, Tolerance);
    }

    [TestMethod]
    public void AChestThatGainsARace_AveragesItsOwnHealthIn()
    {
        var build = Build();
        var entityId = build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(TreasureChest.Id), new Vector3Int(5, 5, (int)MapLayer.Ground)));
        var chestMaximum = SimpleHealthOf(build, entityId).BaseMaximumHealth;
        Assert.AreNotEqual(GoblinTotal, chestMaximum);
        SetSimpleHealth(build, entityId, chestMaximum / 4f);

        Apply(build, entityId, Goblin.Id);

        AssertGoblinBody(build, entityId, (GoblinTotal + chestMaximum) / 2f, fraction: 0.25f);
    }

    [TestMethod]
    public void ATankBuiltBeforeItsRace_AveragesItsBaselineIn_AndOneBuiltAfterAddsNone()
    {
        var build = Build();

        var tankAlone = Spawn(build, Tank.Id);
        var tankFirst = Spawn(build, Tank.Id, Goblin.Id);
        var goblinFirst = Spawn(build, Goblin.Id, Tank.Id);

        Assert.AreEqual(100f, SimpleHealthOf(build, tankAlone).BaseMaximumHealth);
        AssertGoblinBody(build, tankFirst, (GoblinTotal + 100f) / 2f, modifier: 1.1f);
        AssertGoblinBody(build, goblinFirst, GoblinTotal, modifier: 1.1f);
    }

    [TestMethod]
    public void SomethingWithSimpleHealthAppliedToABody_AddsNone()
    {
        var build = Build();
        var entityId = Spawn(build, Goblin.Id);

        MaximumHealthShift.MergeBaseMaximum(build.EcsContext.ComponentManager, build.Context.Definitions, entityId, 500f);

        AssertGoblinBody(build, entityId, GoblinTotal);
    }

    [TestMethod]
    public void ACorpse_GainsNoHealth_FromEitherKindOfRace()
    {
        var build = Build();
        var fairyToGoblin = Spawn(build, Fairy.Id);
        var ghostToFairy = Spawn(build, Ghost.Id);
        foreach (var entityId in (int[])[fairyToGoblin, ghostToFairy])
        {
            SetSimpleHealth(build, entityId, 0f);
            build.Context.EffectServices.DeadEntities.Add(entityId, new DeadComponent(ActionSource.Admin, DiedAtFrame: 0));
        }

        Apply(build, fairyToGoblin, Goblin.Id);
        Apply(build, ghostToFairy, Fairy.Id);

        Assert.IsFalse(HasSimpleHealth(build, fairyToGoblin));
        Assert.IsTrue(PartsOf(build, fairyToGoblin).All(part => part.CurrentHealth == 0f && part.IsDisabled));
        Assert.AreEqual(0f, SimpleHealthOf(build, ghostToFairy).CurrentHealth);
    }

    [TestMethod]
    public void AConvertedCreature_TakesDamageHealsAndPays_ThroughItsBody()
    {
        var build = Build();
        var entityId = Spawn(build, Fairy.Id);
        SetSimpleHealth(build, entityId, 50f);
        Apply(build, entityId, Goblin.Id);
        var context = ContextFor(build, entityId);
        var total = CurrentTotal(build, entityId);

        new DirectDamage(GameTags.DamagePhysical, 2, 2).Apply(in context);
        Assert.AreEqual(total - 1f, CurrentTotal(build, entityId), Tolerance, "A goblin takes 1 less from every hit.");

        new HealthDrain(11).Apply(in context);
        Assert.AreEqual(total - 12f, CurrentTotal(build, entityId), Tolerance);

        new DirectHeal(PercentOfMaxHealth: 100f).Apply(in context);
        AssertGoblinBody(build, entityId, 245f);
    }

    [TestMethod]
    public void AConvertedCreature_IsPoisonedAndRegenerates_ThroughItsBody()
    {
        var build = Build();
        var poisoned = Spawn(build, Fairy.Id);
        Apply(build, poisoned, Goblin.Id);
        var regenerating = Spawn(build, Fairy.Id);
        SetSimpleHealth(build, regenerating, 50f);
        Apply(build, regenerating, Goblin.Id);
        var poisonedBefore = CurrentTotal(build, poisoned);
        var regeneratingBefore = CurrentTotal(build, regenerating);

        new StatusEffectGrant(StatusEffectType.Poison, StackCount: 5).Apply(ContextFor(build, poisoned));
        Simulate(build, frames: 90);

        Assert.IsLessThan(poisonedBefore, CurrentTotal(build, poisoned));
        Assert.IsGreaterThan(regeneratingBefore, CurrentTotal(build, regenerating));
    }
}
