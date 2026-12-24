using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tags;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.AbilityScores;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Movement.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Spawning;
using Game.Tags;
using Game.Views;
using Game.World;

namespace Tests.GameTests.Effects;

/// <summary>A hit's portions are worked out one by one -- the source's modifiers, the target's, resistances multiplying -- and land as one hit.</summary>
[TestClass]
public sealed class DamagePortionTests
{
    private const int Ground = (int)MapLayer.Ground;
    private const int PlainTargetId = 50;

    private sealed record Session(GameBuildPassResult Build, int SourceId, int ComplexTargetId)
    {
        public ComponentManager Components => Build.EcsContext.ComponentManager;

        public EffectServices Services => Build.Context.EffectServices;

        public PackedHealth Health => new(Components.GetPackedPool<SimpleHealthComponent>());

        public void Modify(int entityId, StatModifierTarget target, StatModifierOperation operation, float magnitude, GameplayTag conditionTag = default) =>
            StatModifierEffects.Apply(Components, entityId, target, operation, magnitude >= 0 ? StatModifierPolarity.Buff : StatModifierPolarity.Debuff, canModify: true, magnitude, FrameDeadline.Never, ActionSource.Admin, conditionTag);

        public void NeverCrit() => Modify(SourceId, StatModifierTarget.CritChance, StatModifierOperation.Additive, -1f);

        public EffectContext Context(GameplayTagSet tags = default, int targetId = PlainTargetId) =>
            EffectContext.FromEntity(Services, SourceId, targetId, TestActivatables.Action(tags: tags), Build.Context.SimulationClock.CurrentFrame);

        public EffectContext SourcelessContext(int targetId = PlainTargetId) =>
            new(Services, ActionSource.Admin, GrantorId: Guid.Empty, SourceEntityId: null, targetId, "Test", default, Build.Context.SimulationClock.CurrentFrame);

        public float TotalHealthOf(int entityId) =>
            HealthQueries.TryGetTotals(Services.Health, Services.BodyParts, Services.StatModifiers, entityId, out var current, out _) ? current : 0f;

        public float[] PartHealthOf(int entityId)
        {
            var count = Services.BodyParts.Count(entityId);
            var parts = new float[count];
            for (var partId = 0; partId < count; partId++)
            {
                Services.BodyParts.TryGet(entityId, partId, out var part);
                parts[partId] = part.CurrentHealth;
            }

            return parts;
        }

        public float StrengthBonus() =>
            AbilityScoreTagBonus.Compute(SourceId, [GameTags.StatsAbilityScoreStrength], Services.AbilityScores);
    }

    private readonly record struct PackedHealth(Engine.ECS.Components.Stores.PackedComponentPool<SimpleHealthComponent> Pool)
    {
        public void Give(int entityId, float health) => Pool.Add(entityId, new SimpleHealthComponent(health, health));

        public float Of(int entityId) => Pool.GetReadonly(entityId).CurrentHealth;
    }

    private static Session BuildSession()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(20, 20, 3)), sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(new Vector3Int(5, 5, Ground));
        int Spawn(Vector3Int position)
        {
            var entityId = build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(Goblin.Id), position) with { Seed = 1 });
            build.EcsContext.ComponentManager.GetPackedPool<MovementComponent>().Remove(entityId);
            return entityId;
        }

        var session = new Session(build, Spawn(new Vector3Int(5, 5, Ground)), Spawn(new Vector3Int(7, 5, Ground)));
        session.Health.Give(PlainTargetId, 1000);
        return session;
    }

    /// <summary>The session with the complex target's own modifiers (a goblin's racial toughness) taken away.</summary>
    private static Session BuildSessionWithAnUnmodifiedComplexTarget()
    {
        var session = BuildSession();
        session.Components.GetMultiPool<StatModifierComponent>().Remove(session.ComplexTargetId);
        return session;
    }

    private static DirectDamage Hit(params DamagePortion[] portions) => new(portions);

    private static DamagePortion Portion(GameplayTag type, short amount) => new(type, amount, amount);

    [TestMethod]
    public void AMagicResistance_ReducesOnlyTheMagicShareOfAHit()
    {
        var session = BuildSession();
        session.Modify(PlainTargetId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.2f, GameTags.DamageMagic);

        Hit(Portion(GameTags.DamageMagic, 3), Portion(GameTags.DamageEnergy, 2)).Apply(session.SourcelessContext());

        Assert.AreEqual(1000f - 4.4f, session.Health.Of(PlainTargetId), 0.0001f, "3 x 0.8 + 2.");
    }

    [TestMethod]
    public void ABuffReachesOnlyThePortionsItMatches_AndThePreviewIsWhatLands()
    {
        var session = BuildSession();
        session.NeverCrit();
        session.Modify(session.SourceId, StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, 1f, GameTags.DamageFire);
        session.Modify(session.SourceId, StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, 1f);
        var hit = Hit(Portion(GameTags.DamageLightning, 10), Portion(GameTags.DamageFire, 10));
        var action = TestActivatables.Action() with { Effects = [new Effect([hit])] };

        var preview = new ActivationPreviews(session.Services, session.Build.Context.SimulationClock).Preview(session.SourceId, action).Of(hit)!;
        hit.Apply(session.Context());

        Assert.IsTrue(preview.TryGet(EffectAmount.DamageMaximum, out var lightning, portion: 0));
        Assert.IsTrue(preview.TryGet(EffectAmount.DamageMaximum, out var fire, portion: 1));
        Assert.AreEqual(20f, lightning.Value, 0.0001f, "10 x (1 + 1).");
        Assert.AreEqual(30f, fire.Value, 0.0001f, "10 x (1 + 1 + 1).");
        Assert.AreEqual(50f, preview.ValueOr(EffectAmount.DamageMaximum, 0f), 0.0001f);
        Assert.AreEqual(1000f - 50f, session.Health.Of(PlainTargetId), 0.0001f);
    }

    [TestMethod]
    public void TwoResistancesMatchingAPortion_Multiply_WhileAVulnerabilityStillAdds()
    {
        var session = BuildSession();
        session.Modify(PlainTargetId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.5f, GameTags.DamagePhysical);
        session.Modify(PlainTargetId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.5f, GameTags.DamagePhysicalSlashing);

        Hit(Portion(GameTags.DamagePhysicalSlashing, 100)).Apply(session.SourcelessContext());
        Assert.AreEqual(1000f - 25f, session.Health.Of(PlainTargetId), 0.0001f, "Half of a half, never nothing.");

        Hit(Portion(GameTags.DamagePhysicalBlunt, 100)).Apply(session.SourcelessContext());
        Assert.AreEqual(1000f - 25f - 50f, session.Health.Of(PlainTargetId), 0.0001f, "Blunt matches only the Physical resistance.");

        session.Modify(PlainTargetId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, 0.25f);
        session.Modify(PlainTargetId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, 0.25f);
        Hit(Portion(GameTags.DamagePhysicalSlashing, 100)).Apply(session.SourcelessContext());
        Assert.AreEqual(1000f - 75f - 37.5f, session.Health.Of(PlainTargetId), 0.0001f, "100 x (1 + 0.25 + 0.25) x 0.5 x 0.5.");
    }

    [TestMethod]
    public void AMagicConditionedResistance_ReducesEveryPortionOfASpell_AndNoneOfASword()
    {
        var session = BuildSession();
        session.NeverCrit();
        session.Modify(PlainTargetId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.5f, GameTags.Magic);
        var hit = Hit(Portion(GameTags.DamageMagic, 10), Portion(GameTags.DamageEnergy, 10));

        hit.Apply(session.Context([GameTags.Magic, GameTags.Spell]));
        Assert.AreEqual(1000f - 10f, session.Health.Of(PlainTargetId), 0.0001f, "Both halves of the spell halved.");

        hit.Apply(session.Context([GameTags.DeliveryMelee]));
        Assert.AreEqual(1000f - 10f - 20f, session.Health.Of(PlainTargetId), 0.0001f, "A sword's is untouched.");
    }

    [TestMethod]
    public void AHitIsCriticalOrNot_AsAWhole()
    {
        var session = BuildSession();
        session.Modify(session.SourceId, StatModifierTarget.CritChance, StatModifierOperation.Additive, 0.45f);
        var hit = Hit(Portion(GameTags.DamageFire, 5), Portion(GameTags.DamagePhysical, 5));
        var seen = new HashSet<float>();

        for (var attempt = 0; attempt < 30; attempt++)
        {
            var before = session.Health.Of(PlainTargetId);
            hit.Apply(session.Context());
            seen.Add(MathF.Round(before - session.Health.Of(PlainTargetId), 3));
        }

        CollectionAssert.AreEquivalent(new[] { 10f, 30f }, seen.ToArray(), "Every portion critical, or none: never 20.");
    }

    [TestMethod]
    public void AHitOfSeveralPortions_LandsOnOneBodyPart()
    {
        var session = BuildSessionWithAnUnmodifiedComplexTarget();
        var before = session.PartHealthOf(session.ComplexTargetId);

        Hit(Portion(GameTags.DamageFire, 2), Portion(GameTags.DamageToxic, 1)).Apply(session.SourcelessContext(session.ComplexTargetId));

        var after = session.PartHealthOf(session.ComplexTargetId);
        var changed = Enumerable.Range(0, before.Length).Where(partId => before[partId] != after[partId]).ToArray();
        Assert.HasCount(1, changed);
        Assert.AreEqual(3f, before[changed[0]] - after[changed[0]], 0.0001f);
    }

    [TestMethod]
    public void TheAbilityBonus_IsAddedOnce_AndSharedByEachPortionsShareOfTheBase()
    {
        var session = BuildSession();
        session.NeverCrit();
        var strength = session.StrengthBonus();
        Assert.IsGreaterThan(0f, strength);
        session.Modify(session.SourceId, StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, 1f, GameTags.DamageFire);

        Hit(Portion(GameTags.DamageFire, 10), Portion(GameTags.DamagePhysical, 20)).Apply(session.Context([GameTags.StatsAbilityScoreStrength]));

        var fire = (10f + strength / 3f) * 2f;
        var physical = 20f + strength * 2f / 3f;
        Assert.AreEqual(1000f - fire - physical, session.Health.Of(PlainTargetId), 0.001f);
    }

    [TestMethod]
    public void TheSharedBonus_AddsUpToExactlyTheBonus()
    {
        var session = BuildSession();
        session.NeverCrit();
        var strength = session.StrengthBonus();

        Hit(Portion(GameTags.DamageFire, 1), Portion(GameTags.DamagePhysical, 2)).Apply(session.Context([GameTags.StatsAbilityScoreStrength]));

        Assert.AreEqual(1000f - (3f + strength), session.Health.Of(PlainTargetId), 0f);
    }

    [TestMethod]
    public void TwoPortionsCutBelowAPoint_TakeTheirSum()
    {
        var session = BuildSession();
        session.Modify(PlainTargetId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, -0.6f);

        Hit(Portion(GameTags.DamageFire, 1), Portion(GameTags.DamagePhysical, 1)).Apply(session.SourcelessContext());

        Assert.AreEqual(1000f - 0.8f, session.Health.Of(PlainTargetId), 0.0001f, "0.4 + 0.4.");
    }

    [TestMethod]
    public void AHitOnEveryPart_LosesNothing()
    {
        var session = BuildSessionWithAnUnmodifiedComplexTarget();
        var before = session.TotalHealthOf(session.ComplexTargetId);

        new DirectDamage([Portion(GameTags.DamageFire, 2), Portion(GameTags.DamagePhysical, 1)], BodyPartTargetMode: BodyPartTargetMode.All)
            .Apply(session.SourcelessContext(session.ComplexTargetId));

        Assert.AreEqual(3f, before - session.TotalHealthOf(session.ComplexTargetId), 0.0001f);
    }

    [TestMethod]
    public void AFlatReduction_TakesFromEachPortion()
    {
        var session = BuildSession();
        var before = session.TotalHealthOf(session.ComplexTargetId);

        Hit(Portion(GameTags.DamageFire, 2), Portion(GameTags.DamagePhysical, 3)).Apply(session.SourcelessContext(session.ComplexTargetId));

        Assert.AreEqual(3f, before - session.TotalHealthOf(session.ComplexTargetId), 0.0001f, "A goblin's racial -1 on each of the two portions: 1 + 2.");
    }
}
