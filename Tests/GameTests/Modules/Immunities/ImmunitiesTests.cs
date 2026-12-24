using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Tags;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.StatusEffects;
using Game.Tags;
using Game.World;

namespace Tests.GameTests.Modules.Immunities;

/// <summary>What a named immunity stops: the status effects and damage types its definition lists, damage parent-aware, and the held and timed instances it is granted as.</summary>
[TestClass]
public sealed class ImmunitiesTests
{
    private const int EntityId = 0;

    private static ImmunityCatalog Catalog => TestImmunities.Catalog;

    private static (ComponentManager Components, MultiComponentPool<ImmunityComponent> Immunities) Build()
    {
        var components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));
        return (components, components.GetMultiPool<ImmunityComponent>());
    }

    private static bool IsImmuneToPoison(ComponentManager components) =>
        Game.Modules.Immunity.Immunities.IsImmuneToStatus(components, EntityId, StatusEffectType.Poison, default, new EventBus(), TestPlayerQuery.NoPlayer);

    [TestMethod]
    public void FireImmunity_StopsBurningAndFireDamage_NotPoison()
    {
        var (components, immunities) = Build();
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Fire);

        Assert.IsTrue(Game.Modules.Immunity.Immunities.HasStatusImmunity(components, EntityId, StatusEffectType.Burning));
        Assert.IsFalse(Game.Modules.Immunity.Immunities.HasStatusImmunity(components, EntityId, StatusEffectType.Poison));
        Assert.IsTrue(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, Catalog, EntityId, GameTags.DamageFire));
        Assert.IsFalse(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, Catalog, EntityId, GameTags.DamageToxic));
    }

    [TestMethod]
    public void FindStoppedDamage_StopsEachPortionAsIsImmuneToDamageDoes_InOneWalk()
    {
        var (components, immunities) = Build();
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Fire);
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Physical);
        GameplayTag[] damageTypes = [GameTags.DamageFire, GameTags.DamagePhysicalSlashing, GameTags.DamageLightning, GameTags.DamageToxic];
        var stopped = new bool[damageTypes.Length];

        var anyStopped = Game.Modules.Immunity.Immunities.FindStoppedDamage(immunities, Catalog, EntityId, damageTypes, stopped);

        Assert.IsTrue(anyStopped);
        for (var portion = 0; portion < damageTypes.Length; portion++)
        {
            Assert.AreEqual(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, Catalog, EntityId, damageTypes[portion]), stopped[portion], damageTypes[portion].ToString());
        }
    }

    [TestMethod]
    public void FindStoppedDamage_StopsNothing_WhenNoImmunityCoversAnyPortion()
    {
        var (components, immunities) = Build();
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Fire);
        var stopped = new[] { true, true };

        var anyStopped = Game.Modules.Immunity.Immunities.FindStoppedDamage(immunities, Catalog, EntityId, [GameTags.DamageLightning, GameTags.DamageToxic], stopped);

        Assert.IsFalse(anyStopped);
        CollectionAssert.AreEqual(new[] { false, false }, stopped);
    }

    [TestMethod]
    public void PhysicalImmunity_StopsEveryPhysicalSubtype()
    {
        var (components, immunities) = Build();
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Physical);

        Assert.IsTrue(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, Catalog, EntityId, GameTags.DamagePhysical));
        Assert.IsTrue(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, Catalog, EntityId, GameTags.DamagePhysicalSlashing));
        Assert.IsFalse(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, Catalog, EntityId, GameTags.DamageMagic));
    }

    [TestMethod]
    public void ElectricalImmunity_StopsParalysisAndLightningDamageOnly()
    {
        var (components, immunities) = Build();
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Electrical);

        Assert.IsTrue(Game.Modules.Immunity.Immunities.HasStatusImmunity(components, EntityId, StatusEffectType.Paralysis));
        Assert.IsTrue(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, Catalog, EntityId, GameTags.DamageLightning));
        Assert.IsFalse(Game.Modules.Immunity.Immunities.IsImmuneToDamage(immunities, Catalog, EntityId, GameTags.DamageEnergy));
    }

    [TestMethod]
    public void IsImmuneToStatus_BlockedAndPlayerIsTarget_PublishesImmunityBlockedEvent()
    {
        var (components, _) = Build();
        TestImmunities.GrantPermanent(components, EntityId, BuiltInImmunityIds.Fire);
        var eventBus = new EventBus();
        ImmunityBlockedEvent? published = null;
        eventBus.Subscribe<ImmunityBlockedEvent>(blocked => published = blocked);

        var immune = Game.Modules.Immunity.Immunities.IsImmuneToStatus(components, EntityId, StatusEffectType.Burning, ActionSource.Admin, eventBus, new TestPlayerQuery(EntityId));

        Assert.IsTrue(immune);
        Assert.IsNotNull(published);
        Assert.AreEqual(StatusEffectType.Burning, published.Value.EffectType);
    }

    [TestMethod]
    public void IsImmuneToStatus_BlockedButPlayerNotInvolved_PublishesNothing()
    {
        var (components, _) = Build();
        TestImmunities.GrantPermanent(components, 1, BuiltInImmunityIds.Fire);
        var eventBus = new EventBus();
        var published = false;
        eventBus.Subscribe<ImmunityBlockedEvent>(_ => published = true);

        Game.Modules.Immunity.Immunities.IsImmuneToStatus(components, 1, StatusEffectType.Burning, TestSources.Entity(2), eventBus, new TestPlayerQuery(EntityId));

        Assert.IsFalse(published);
    }

    [TestMethod]
    public void HeldImmunity_LastsUntilRevokedUnderItsKey()
    {
        var (components, immunities) = Build();
        var poison = Catalog.GetId(BuiltInImmunityIds.Toxic);

        Game.Modules.Immunity.Immunities.GrantHeld(immunities, Catalog, EntityId, poison, heldGrantKey: 7, ActionSource.Admin);
        Assert.IsTrue(IsImmuneToPoison(components));

        Game.Modules.Immunity.Immunities.RevokeHeld(immunities, EntityId, poison, heldGrantKey: 8);
        Assert.IsTrue(IsImmuneToPoison(components), "Another key ends nothing.");

        Game.Modules.Immunity.Immunities.RevokeHeld(immunities, EntityId, poison, heldGrantKey: 7);
        Assert.IsFalse(IsImmuneToPoison(components));
    }

    [TestMethod]
    public void RevokingAHeldImmunity_LeavesATimedOneOfTheSameImmunity()
    {
        var (components, immunities) = Build();
        var poison = Catalog.GetId(BuiltInImmunityIds.Toxic);
        Game.Modules.Immunity.Immunities.Grant(immunities, Catalog, EntityId, poison, FrameDeadline.After(0, 600), ActionSource.Admin, TestImmunities.GrantorId);
        Game.Modules.Immunity.Immunities.GrantHeld(immunities, Catalog, EntityId, poison, heldGrantKey: 7, ActionSource.Admin);

        Game.Modules.Immunity.Immunities.RevokeHeld(immunities, EntityId, poison, heldGrantKey: 7);

        Assert.AreEqual(1, immunities.CountForEntity(EntityId));
        Assert.IsTrue(IsImmuneToPoison(components));
    }

    [TestMethod]
    public void TimedGrant_IsAnInstanceBesideAHeldOne()
    {
        var (_, immunities) = Build();
        var poison = Catalog.GetId(BuiltInImmunityIds.Toxic);
        Game.Modules.Immunity.Immunities.GrantHeld(immunities, Catalog, EntityId, poison, heldGrantKey: 7, ActionSource.Admin);

        Game.Modules.Immunity.Immunities.Grant(immunities, Catalog, EntityId, poison, FrameDeadline.After(0, 600), ActionSource.Admin, TestImmunities.GrantorId);

        Assert.AreEqual(2, immunities.CountForEntity(EntityId));
    }

    [TestMethod]
    public void Catalog_FollowsADisabledImmunitysRedirect()
    {
        var replacement = new ImmunityDefinition(Guid.NewGuid(), "Replacement", GameplayTagSet.Create([GameTags.DamageFire]), []);
        var disabled = Guid.NewGuid();
        var catalog = new ImmunityCatalog(() => [replacement], () => new Dictionary<Guid, Guid> { [disabled] = replacement.Id });

        Assert.AreSame(replacement, catalog.Get(catalog.GetId(disabled)));
    }

    [TestMethod]
    public void Catalog_TwoDefinitionsSharingAGuid_Throws()
    {
        var id = Guid.NewGuid();
        var catalog = new ImmunityCatalog([new ImmunityDefinition(id, "One", default, [StatusEffectType.Poison]), new ImmunityDefinition(id, "Two", default, [StatusEffectType.Burning])]);

        Assert.ThrowsExactly<InvalidOperationException>(() => catalog.Count);
    }

    [TestMethod]
    [DataRow(100u, 300u, 300u)]
    [DataRow(300u, 100u, 300u)]
    [DataRow(FrameDeadline.Never, 300u, FrameDeadline.Never)]
    public void GrantingAgainByOneDefinition_KeepsItsOneInstanceToTheLaterExpiry_CreditedToTheLatestSource(uint firstExpiry, uint secondExpiry, uint expected)
    {
        var (_, immunities) = Build();
        var fireId = Catalog.GetId(BuiltInImmunityIds.Fire);

        Game.Modules.Immunity.Immunities.Grant(immunities, Catalog, EntityId, fireId, firstExpiry, TestSources.Entity(1), TestImmunities.GrantorId);
        Game.Modules.Immunity.Immunities.Grant(immunities, Catalog, EntityId, fireId, secondExpiry, TestSources.Entity(2), TestImmunities.GrantorId);

        Assert.AreEqual(1, immunities.CountForEntity(EntityId));
        var held = immunities.GetReadonlyByDenseIndex(immunities.GetFirstDenseIndex(EntityId));
        Assert.AreEqual(expected, held.ExpiresAtFrame);
        Assert.AreEqual(TestSources.Entity(2), held.Source);
        Assert.AreEqual(TestImmunities.GrantorId, held.GrantorId);
    }

    /// <summary>One source credited for both: what tells them apart is the definition.</summary>
    [TestMethod]
    public void GrantingByAnotherDefinition_AddsAnInstanceOfItsOwn_ThatExpiresAlone()
    {
        var (_, immunities) = Build();
        var fireId = Catalog.GetId(BuiltInImmunityIds.Fire);
        var expiry = new Game.Modules.Immunity.Systems.ImmunityExpirySystem(immunities, SimulationScope.Unscoped);

        Game.Modules.Immunity.Immunities.GrantPermanent(immunities, Catalog, EntityId, fireId, ActionSource.Admin, TestImmunities.GrantorId);
        Game.Modules.Immunity.Immunities.Grant(immunities, Catalog, EntityId, fireId, expiresAtFrame: 5, ActionSource.Admin, Guid.NewGuid());

        Assert.AreEqual(2, immunities.CountForEntity(EntityId));

        for (var frame = 0; frame <= 5; frame++)
        {
            expiry.Update(new EngineTime(default, default, false, frame), 0);
        }

        Assert.AreEqual(1, immunities.CountForEntity(EntityId));
        var remaining = immunities.GetReadonlyByDenseIndex(immunities.GetFirstDenseIndex(EntityId));
        Assert.AreEqual(TestImmunities.GrantorId, remaining.GrantorId);
        Assert.AreEqual(FrameDeadline.Never, remaining.ExpiresAtFrame);
    }

    [TestMethod]
    public void GrantingWithNoGrantor_AlwaysAddsAnInstance()
    {
        var (_, immunities) = Build();
        var fireId = Catalog.GetId(BuiltInImmunityIds.Fire);

        Game.Modules.Immunity.Immunities.Grant(immunities, Catalog, EntityId, fireId, expiresAtFrame: 100, ActionSource.Admin, Guid.Empty);
        Game.Modules.Immunity.Immunities.Grant(immunities, Catalog, EntityId, fireId, expiresAtFrame: 300, ActionSource.Admin, Guid.Empty);

        Assert.AreEqual(2, immunities.CountForEntity(EntityId));
    }
}
