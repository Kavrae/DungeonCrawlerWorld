using Engine.Content;
using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Blueprints;
using Game.Modules.Core.Components;
using Game.Spawning;
using Game.Blueprints.Objects;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Tests.GameTests.Blueprints;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatusEffects;
using Game.Tags;
using Game.World;

namespace Tests.GameTests.Modules.Immunities;

/// <summary>Immunities as content: the built-in records, the blueprints that hold them, a hit's portions against them, and a record naming one no table holds.</summary>
[TestClass]
public sealed class ImmunityContentTests
{
    private const int EntityId = 0;

    private static readonly Lazy<GameBuildPassResult> Build = new(() => BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()));

    private static ImmunityDefinition Immunity(Guid id) => TestImmunities.Catalog.Get(TestImmunities.Catalog.GetId(id));

    private static ComponentManager Components() => BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));

    [TestMethod]
    public void TheBuiltInImmunities_StopWhatTheirRecordsList()
    {
        Assert.IsTrue(Immunity(BuiltInImmunityIds.Fire).StopsDamage(GameTags.DamageFire));
        Assert.IsTrue(Immunity(BuiltInImmunityIds.Fire).StopsStatus(StatusEffectType.Burning));
        Assert.IsTrue(Immunity(BuiltInImmunityIds.Poison).StopsDamage(GameTags.DamagePoison));
        Assert.IsTrue(Immunity(BuiltInImmunityIds.Poison).StopsStatus(StatusEffectType.Poison));
        Assert.IsTrue(Immunity(BuiltInImmunityIds.Physical).StopsDamage(GameTags.DamagePhysicalSlashing));
        Assert.IsFalse(Immunity(BuiltInImmunityIds.Physical).StopsStatus(StatusEffectType.Burning));
        Assert.IsTrue(Immunity(BuiltInImmunityIds.Electrical).StopsStatus(StatusEffectType.Paralysis));
        Assert.IsTrue(Immunity(BuiltInImmunityIds.Electrical).StopsDamage(GameTags.DamageLightning));
        Assert.IsFalse(Immunity(BuiltInImmunityIds.Electrical).StopsDamage(GameTags.DamageEnergy));
        Assert.IsTrue(Immunity(BuiltInImmunityIds.Energy).StopsDamage(GameTags.DamageEnergy));
        Assert.IsFalse(Immunity(BuiltInImmunityIds.Energy).StopsDamage(GameTags.DamageMagic));
    }

    [TestMethod]
    public void TheImmunitiesTable_ReadsBackWhatItWrites()
    {
        var types = TestContent.Types;
        var fire = Immunity(BuiltInImmunityIds.Fire);
        var failures = new List<ContentFailure>();

        var records = ContentTable.Read<ImmunityDefinition>(ContentTable.Header(GameContent.ImmunitiesTable) + "\n" + ContentTable.WriteLine(fire, types) + "\n", GameContent.ImmunitiesFileName, GameContent.ImmunitiesTable, types, NoContentReferences.Instance, failures).Records;

        Assert.IsEmpty(failures);
        Assert.AreEqual(fire, Assert.ContainsSingle(records).Value);
    }

    [TestMethod]
    public void AnImmunityThatStopsNothing_FailsItsRecord()
    {
        var types = TestContent.Types;
        var empty = new ImmunityDefinition(Guid.NewGuid(), "Nothing", default, []);
        var failures = new List<ContentFailure>();

        ContentTable.Read<ImmunityDefinition>(ContentTable.Header(GameContent.ImmunitiesTable) + "\n" + ContentTable.WriteLine(empty, types) + "\n", GameContent.ImmunitiesFileName, GameContent.ImmunitiesTable, types, NoContentReferences.Instance, failures);

        Assert.ContainsSingle(failures);
    }

    [TestMethod]
    public void TheHoldingBlueprints_DeclareTheirImmunities()
    {
        CollectionAssert.AreEquivalent(new[] { BuiltInImmunityIds.Physical, BuiltInImmunityIds.Fire, BuiltInImmunityIds.Poison }, Ghost.Definition.Immunities.ToArray());
        CollectionAssert.AreEquivalent(new[] { BuiltInImmunityIds.Fire, BuiltInImmunityIds.Poison, BuiltInImmunityIds.Electrical }, HealingShrine.Definition.Immunities.ToArray());
        CollectionAssert.AreEquivalent(new[] { BuiltInImmunityIds.Poison, BuiltInImmunityIds.Electrical }, Shop.Definition.Immunities.ToArray());
    }

    [TestMethod]
    public void ABuiltGhost_HoldsEachOfItsImmunitiesForGood()
    {
        var ecsContext = BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()).EcsContext;
        var ghost = ecsContext.EntityManager.CreateEntity();
        ecsContext.BuildDefinition(ghost, Ghost.Id);
        var immunities = ecsContext.ComponentManager.GetMultiPool<ImmunityComponent>();

        Assert.AreEqual(3, immunities.CountForEntity(ghost));
        Assert.IsTrue(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, TestImmunities.Catalog, ghost, GameTags.DamagePhysicalSlashing));
        Assert.IsFalse(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, TestImmunities.Catalog, ghost, GameTags.DamageMagic));
    }

    [TestMethod]
    public void AnImmunePortion_DealsNothing_AndTheOthersLandUnchanged()
    {
        var components = Components();
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Energy);

        var lands = HealthDamage.TryGetIncomingDamage(components.GetMultiPool<StatModifierComponent>(), TestImmunities.DamageImmunitiesOf(components), EntityId,
            [new DamagePortionAmount(GameTags.DamageMagic, 4), new DamagePortionAmount(GameTags.DamageEnergy, 6)], default, out var total);

        Assert.IsTrue(lands);
        Assert.AreEqual(4f, total);
    }

    [TestMethod]
    public void FireImmunity_TakesNothingFromAFireHit_OrABurningTick()
    {
        var components = Components();
        var health = components.GetPackedPool<SimpleHealthComponent>();
        health.Add(EntityId, new SimpleHealthComponent(100, 100));
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Fire);

        TestHealth.Damage(health, new EventBus(), EntityId, 30, default, null, "Fire", now: 0, portionType: GameTags.DamageFire, immunities: TestImmunities.DamageImmunitiesOf(components));

        Assert.AreEqual(100f, health.GetReadonly(EntityId).CurrentHealth);
    }

    [TestMethod]
    public void AHitEveryPortionOfWhichAnImmunityStops_IsReportedBlocked_NotAsAHitForNothing()
    {
        var components = Components();
        var health = components.GetPackedPool<SimpleHealthComponent>();
        health.Add(EntityId, new SimpleHealthComponent(100, 100));
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Energy);
        var eventBus = new EventBus();
        DamageImmunityBlockedEvent? blocked = null;
        var damagedEvents = 0;
        eventBus.Subscribe<DamageImmunityBlockedEvent>(published => blocked = published);
        eventBus.Subscribe<EntityDamagedEvent>(_ => damagedEvents++);

        TestHealth.Damage(health, eventBus, EntityId, 8, default, new TestPlayerQuery(EntityId), "Magic Missile", now: 0, portionType: GameTags.DamageEnergy, immunities: TestImmunities.DamageImmunitiesOf(components));

        Assert.AreEqual(new DamageImmunityBlockedEvent(EntityId, "Magic Missile", default), blocked);
        Assert.AreEqual(0, damagedEvents);
        Assert.AreEqual(100f, health.GetReadonly(EntityId).CurrentHealth);
    }

    [TestMethod]
    public void AHitAnImmunityStopsOnlyPartOf_IsAHit()
    {
        var components = Components();
        var statModifiers = components.GetMultiPool<StatModifierComponent>();
        var immunities = TestImmunities.DamageImmunitiesOf(components);
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Energy);

        Assert.IsTrue(HealthDamage.TryGetIncomingDamage(statModifiers, immunities, EntityId, [new DamagePortionAmount(GameTags.DamageMagic, 4), new DamagePortionAmount(GameTags.DamageEnergy, 6)], default, out _));
        Assert.IsFalse(HealthDamage.TryGetIncomingDamage(statModifiers, immunities, EntityId, [new DamagePortionAmount(GameTags.DamageMagic, 0), new DamagePortionAmount(GameTags.DamageEnergy, 6)], default, out _));
        Assert.IsTrue(HealthDamage.TryGetIncomingDamage(statModifiers, immunities, EntityId, [new DamagePortionAmount(GameTags.DamageEnergy, 0)], default, out _));
    }

    [TestMethod]
    public void AHitWithAPortionTheTargetIsntImmuneTo_LandsThatPortion_AndReportsNoBlock()
    {
        var components = Components();
        var health = components.GetPackedPool<SimpleHealthComponent>();
        health.Add(EntityId, new SimpleHealthComponent(100, 100));
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Fire);
        var eventBus = new EventBus();
        var blockedEvents = 0;
        DamageEvent? damaged = null;
        eventBus.Subscribe<DamageImmunityBlockedEvent>(_ => blockedEvents++);
        eventBus.Subscribe<EntityDamagedEvent>(published => damaged = new DamageEvent(published.Amount));

        var landed = HealthDamage.Apply(health, eventBus, EntityId, [new DamagePortionAmount(GameTags.DamageFire, 12), new DamagePortionAmount(GameTags.DamagePhysicalBlunt, 5)], default, new TestPlayerQuery(EntityId), "Flaming Club", now: 0,
            components.GetMultiPool<StatModifierComponent>(), TestImmunities.DamageImmunitiesOf(components), EmptyPools.BodyParts(), null, EmptyPools.Packed<Game.Modules.Death.Components.DeadComponent>(), EmptyPools.DamageLedger(), EmptyPools.FloatingTextFeed(), Game.Resources.ResourceLossCategory.Direct);

        Assert.IsTrue(landed);
        Assert.AreEqual(0, blockedEvents);
        Assert.AreEqual(new DamageEvent(5f), damaged);
        Assert.AreEqual(95f, health.GetReadonly(EntityId).CurrentHealth);
    }

    [TestMethod]
    public void AStoppedHit_WhoseRefusalWasAlreadyReported_PublishesNoBlock()
    {
        var components = Components();
        var health = components.GetPackedPool<SimpleHealthComponent>();
        health.Add(EntityId, new SimpleHealthComponent(100, 100));
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Fire);
        var eventBus = new EventBus();
        var blockedEvents = 0;
        eventBus.Subscribe<DamageImmunityBlockedEvent>(_ => blockedEvents++);

        var landed = HealthDamage.Apply(health, eventBus, EntityId, [new DamagePortionAmount(GameTags.DamageFire, 12)], default, new TestPlayerQuery(EntityId), "Burning", now: 0,
            components.GetMultiPool<StatModifierComponent>(), TestImmunities.DamageImmunitiesOf(components), EmptyPools.BodyParts(), null, EmptyPools.Packed<Game.Modules.Death.Components.DeadComponent>(), EmptyPools.DamageLedger(), EmptyPools.FloatingTextFeed(), Game.Resources.ResourceLossCategory.StatusEffect,
            announcesRefusal: false);

        Assert.IsFalse(landed);
        Assert.AreEqual(0, blockedEvents);
        Assert.AreEqual(100f, health.GetReadonly(EntityId).CurrentHealth);
    }

    private readonly record struct DamageEvent(float Amount);

    [TestMethod]
    public void ABuiltGhost_HasHealthForWhatItIsntImmuneTo()
    {
        var ecsContext = BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()).EcsContext;
        var ghost = ecsContext.EntityManager.CreateEntity();
        ecsContext.BuildDefinition(ghost, Ghost.Id);

        Assert.IsTrue(ecsContext.ComponentManager.GetPackedPool<SimpleHealthComponent>().Has(ghost));
    }

    [TestMethod]
    public void AnEntryNamingAnImmunityNoTableHolds_FailsItsChecks()
    {
        var context = Build.Value.Context;
        var checks = new ContentChecks(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities);
        var vial = TestContent.Item(BuiltInItemIds.ImmunityTestPotion);
        var broken = vial with { Effects = [new Effect([new ImmunityGrant(Guid.NewGuid(), 60)])] };

        Assert.IsEmpty(checks.ProblemsOf(vial));
        StringAssert.Contains(string.Join("\n", checks.ProblemsOf(broken)), "names the immunity");
    }

    [TestMethod]
    public void ABuiltGhost_CreditsEachImmunityToItself_ThroughItsRace()
    {
        var ecsContext = BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()).EcsContext;
        var ghost = ecsContext.EntityManager.CreateEntity();
        ecsContext.BuildDefinition(ghost, Ghost.Id);
        var immunities = ecsContext.ComponentManager.GetMultiPool<ImmunityComponent>();

        for (var denseIndex = immunities.GetFirstDenseIndex(ghost); denseIndex != -1; denseIndex = immunities.GetNextDenseIndex(denseIndex))
        {
            var source = immunities.GetReadonlyByDenseIndex(denseIndex).Source;
            Assert.AreEqual(ActionSourceKind.Entity, source.Kind);
            Assert.AreEqual(new SourceCause(SourceCauseKind.Race, Ghost.Name), source.Cause);
        }
    }

    [TestMethod]
    public void AnAppliedPart_CreditsItsImmunityToThatPart()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(128, 128, 3)), sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);
        var position = new Vector3Int(60, 60, (int)MapLayer.Ground);
        build.Context.ProcessingTierResolver.SetReferencePosition(position);
        var goblin = build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(Goblin.Id), position) with { Seed = 1 });
        var warded = build.Context.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Warded") { Build = static _ => { }, Immunities = [BuiltInImmunityIds.Fire] });

        build.Factory.Apply(goblin, warded);

        var immunities = build.EcsContext.ComponentManager.GetMultiPool<ImmunityComponent>();
        var fireId = build.Context.Immunities.GetId(BuiltInImmunityIds.Fire);
        var held = immunities.GetReadonlyByDenseIndex(immunities.GetFirstDenseIndex(goblin));
        Assert.AreEqual(1, immunities.CountForEntity(goblin));
        Assert.AreEqual(fireId, held.ImmunityId);
        Assert.IsTrue(held.Source.IsEntity(build.EcsContext.EntityManager.Keys.GetKey(goblin)));
        Assert.AreEqual(new SourceCause(SourceCauseKind.Trait, "Warded"), held.Source.Cause);
    }

    [TestMethod]
    public void AnImmunityHeldTwice_IsShownOnce_LastingAsLongAsItsLongestInstance()
    {
        var componentManager = Components();
        var immunities = componentManager.GetMultiPool<ImmunityComponent>();
        immunities.Add(0, TestImmunities.Component(BuiltInImmunityIds.Fire, expiresAtFrame: 100));
        immunities.Add(0, TestImmunities.Permanent(BuiltInImmunityIds.Fire));
        immunities.Add(0, TestImmunities.Component(BuiltInImmunityIds.Fire, expiresAtFrame: 200));
        immunities.Add(0, TestImmunities.Component(BuiltInImmunityIds.Poison, expiresAtFrame: 50));
        var view = new Game.Views.HealthView(componentManager, EntityBodyParts.For(componentManager, BlueprintTestContext.Definitions), TestImmunities.Catalog);
        var shown = new List<Game.Views.ActiveImmunity>();

        view.CopyImmunities(0, shown);

        Assert.HasCount(2, shown);
        Assert.AreEqual(FrameDeadline.Never, shown.Single(immunity => immunity.Immunity.Id == BuiltInImmunityIds.Fire).ExpiresAtFrame);
        Assert.AreEqual(50u, shown.Single(immunity => immunity.Immunity.Id == BuiltInImmunityIds.Poison).ExpiresAtFrame);
    }

    [TestMethod]
    public void AnImmunityHeldTwice_ListsEveryInstanceOfItAlone_LongestLastingFirst()
    {
        var componentManager = Components();
        var immunities = componentManager.GetMultiPool<ImmunityComponent>();
        immunities.Add(0, TestImmunities.Component(BuiltInImmunityIds.Fire, expiresAtFrame: 100));
        immunities.Add(0, TestImmunities.Component(BuiltInImmunityIds.Poison, expiresAtFrame: 500));
        immunities.Add(0, TestImmunities.Permanent(BuiltInImmunityIds.Fire));
        immunities.Add(0, TestImmunities.Component(BuiltInImmunityIds.Fire, expiresAtFrame: 200));
        var view = new Game.Views.HealthView(componentManager, EntityBodyParts.For(componentManager, BlueprintTestContext.Definitions), TestImmunities.Catalog);
        var instances = new List<Game.Views.ActiveImmunity>();

        view.CopyImmunityInstances(0, BuiltInImmunityIds.Fire, instances);

        CollectionAssert.AreEqual(new[] { FrameDeadline.Never, 200u, 100u }, instances.Select(instance => instance.ExpiresAtFrame).ToArray());
    }
}
