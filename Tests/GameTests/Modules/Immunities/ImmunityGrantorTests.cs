using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.ComponentProperties;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.Immunities;

/// <summary>What counts as one source of an immunity: the definition granting it, whoever used it, a race's being its blueprint and a toggle's its key.</summary>
[TestClass]
public sealed class ImmunityGrantorTests
{
    private const int Ground = (int)MapLayer.Ground;

    private static readonly Effect Ward = new([new ImmunityGrant(BuiltInImmunityIds.Fire, DurationFrames: 600)]);

    private sealed record Session(GameBuildPassResult Build, int TargetId, int CasterId, int OtherCasterId)
    {
        public MultiComponentPool<ImmunityComponent> Pool => Build.EcsContext.ComponentManager.GetMultiPool<ImmunityComponent>();

        public void Use(ActivatableDefinition definition, int? casterId = null, long now = 0, uint? heldGrantKey = null) =>
            EffectSequence.Apply(definition.Effects, EffectContext.FromEntity(Build.Context.EffectServices, casterId ?? CasterId, TargetId, definition, now) with { HeldGrantKey = heldGrantKey });

        public List<ImmunityComponent> Held() => HeldBy(Pool, TargetId);
    }

    private static List<ImmunityComponent> HeldBy(MultiComponentPool<ImmunityComponent> pool, int entityId)
    {
        var held = new List<ImmunityComponent>();
        for (var denseIndex = pool.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            held.Add(pool.GetReadonlyByDenseIndex(denseIndex));
        }

        return held;
    }

    private static Session BuildSession()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(20, 20, 3)), sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(new Vector3Int(5, 5, Ground));
        int Spawn(int x) => build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(Goblin.Id), new Vector3Int(x, 5, Ground)) with { Seed = 1 });
        return new Session(build, Spawn(5), Spawn(7), Spawn(9));
    }

    private static ItemDefinition Potion() => TestContent.Item(BuiltInItemIds.HealthPotion) with { Id = Guid.NewGuid(), Name = "Test Ward", Effects = [Ward] };

    [TestMethod]
    public void TwoCastersOfOneAction_HoldOneInstance_CreditedToTheLater()
    {
        var session = BuildSession();
        var action = TestActivatables.Action() with { Effects = [Ward] };

        session.Use(action, session.CasterId);
        session.Use(action, session.OtherCasterId);

        var held = Assert.ContainsSingle(session.Held());
        Assert.AreEqual(action.Id, held.GrantorId);
        Assert.IsTrue(held.Source.IsEntity(session.Build.Context.EntityKeys.GetKey(session.OtherCasterId)));
    }

    [TestMethod]
    public void TwoPotionsWithOneName_HoldTwo_EachWithItsOwnTime_AndOneDrunkAgainRenewsItsOwn()
    {
        var session = BuildSession();
        var first = Potion();
        var second = Potion();

        session.Use(first);
        session.Use(second, now: 100);
        session.Use(first, now: 200);

        var held = session.Held();
        Assert.HasCount(2, held);
        Assert.AreEqual(held.Single(immunity => immunity.GrantorId == second.Id).ExpiresAtFrame + 100, held.Single(immunity => immunity.GrantorId == first.Id).ExpiresAtFrame);
    }

    [TestMethod]
    public void ASpellAScrollAndAWandOfIt_HoldOneInstance()
    {
        var session = BuildSession();
        var spell = TestActivatables.Spell(new TargetingSpec(TargetShape.Self, MaximumRange: 0, Anchor: TargetAnchor.Caster), effects: [Ward]);
        var scroll = TestContent.Item(BuiltInItemIds.ScrollOfHealing) with { Id = Guid.NewGuid(), Activator = TestActivatables.Scroll(spell) };
        var wand = TestContent.Item(BuiltInItemIds.WandOfFireball) with { Id = Guid.NewGuid(), Activator = TestActivatables.Wand(spell) };

        session.Use(scroll);
        session.Use(wand);
        session.Use(spell);

        Assert.AreEqual(spell.Id, Assert.ContainsSingle(session.Held()).GrantorId);
    }

    [TestMethod]
    public void ABlueprintsPermanentImmunity_StaysBesideAPotions()
    {
        var session = BuildSession();
        var wardedId = Guid.NewGuid();
        var warded = session.Build.Context.Definitions.Register(new BlueprintDefinition(wardedId, "Warded") { Build = static _ => { }, Immunities = [BuiltInImmunityIds.Fire] });
        session.Build.Factory.Apply(session.TargetId, warded);
        var potion = Potion();

        session.Use(potion);

        var held = session.Held();
        CollectionAssert.AreEquivalent(new[] { wardedId, potion.Id }, held.Select(immunity => immunity.GrantorId).ToArray());
        Assert.AreEqual(FrameDeadline.Never, held.Single(immunity => immunity.GrantorId == wardedId).ExpiresAtFrame);
    }

    /// <summary>One definition granting an immunity while on and by an ordinary use: the use never touches what the toggle holds.</summary>
    [TestMethod]
    public void AToggleHeldImmunity_IsUntouchedByAGrantOfTheSameDefinition()
    {
        const uint ToggleKey = 7;
        var session = BuildSession();
        var action = TestActivatables.Action() with { Effects = [new Effect([new ImmunityGrant(BuiltInImmunityIds.Fire)])] };

        session.Use(action, heldGrantKey: ToggleKey);
        session.Use(action with { Effects = [Ward] });

        var held = session.Held();
        Assert.HasCount(2, held);
        Assert.AreEqual(FrameDeadline.Never, held.Single(immunity => immunity.HeldGrantKey == ToggleKey).ExpiresAtFrame);
    }

    [TestMethod]
    public void ASnapshot_KeepsTheGrantor_SoAGrantAfterRestoringRenews()
    {
        var session = BuildSession();
        var action = TestActivatables.Action() with
        {
            Effects = [Ward, new Effect([new StatModifierGrant(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, CanModify: true, -0.5f, DurationFrames: null)])],
        };
        session.Use(action);
        var captured = new GameEntitySnapshots(session.Build.Context, session.Build.World).Capture([session.TargetId]);
        Assert.IsEmpty(captured.Problems, string.Join(" | ", captured.Problems));

        var target = BuiltInTestModules.Build(new Map(new Vector3Int(20, 20, 3)), sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 100);
        target.Context.ProcessingTierResolver.SetReferencePosition(new Vector3Int(5, 5, Ground));
        var restored = new GameEntitySnapshots(target.Context, target.World).Restore(captured.Json!);
        Assert.IsEmpty(restored.Problems, string.Join(" | ", restored.Problems));
        var restoredId = Assert.ContainsSingle(restored.EntityIds);
        EffectSequence.Apply(action.Effects, EffectContext.FromEntity(target.Context.EffectServices, restoredId, restoredId, action, now: 0));

        Assert.AreEqual(action.Id, Assert.ContainsSingle(HeldBy(target.EcsContext.ComponentManager.GetMultiPool<ImmunityComponent>(), restoredId)).GrantorId);
        Assert.AreEqual(1, target.EcsContext.ComponentManager.GetMultiPool<StatModifierComponent>().CountMatching(restoredId, new GrantedByMatcher(action.Id)));
    }

    private readonly struct GrantedByMatcher(Guid grantorId) : IComponentMatcher<StatModifierComponent>
    {
        public bool Matches(in StatModifierComponent modifier) => modifier.GrantorId == grantorId;
    }
}
