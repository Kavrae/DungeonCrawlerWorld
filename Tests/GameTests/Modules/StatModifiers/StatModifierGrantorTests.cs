using Engine.Math;
using Engine.Tiles;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Modules.StatModifiers;

/// <summary>What counts as one source of a stat modifier: the definition whose effect it is, a scroll's being its spell, whoever used it.</summary>
[TestClass]
public sealed class StatModifierGrantorTests
{
    private const int Ground = (int)MapLayer.Ground;
    private const int BuffFrames = 600;

    private sealed record Session(GameBuildPassResult Build, int TargetId, int CasterId, int OtherCasterId)
    {
        public Engine.ECS.Components.Stores.MultiComponentPool<StatModifierComponent> Pool => Build.EcsContext.ComponentManager.GetMultiPool<StatModifierComponent>();

        public EffectContext Use(ActivatableDefinition definition, int? casterId = null, long now = 0) =>
            EffectContext.FromEntity(Build.Context.EffectServices, casterId ?? CasterId, TargetId, definition, now);

        public List<StatModifierComponent> Granted()
        {
            var granted = new List<StatModifierComponent>();
            for (var denseIndex = Pool.GetFirstDenseIndex(TargetId); denseIndex != -1; denseIndex = Pool.GetNextDenseIndex(denseIndex))
            {
                var modifier = Pool.GetReadonlyByDenseIndex(denseIndex);
                if (modifier.GrantorId != Guid.Empty)
                {
                    granted.Add(modifier);
                }
            }

            return granted;
        }
    }

    private static Session BuildSession()
    {
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(20, 20, 3)), sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 100);
        build.Context.ProcessingTierResolver.SetReferencePosition(new Vector3Int(5, 5, Ground));
        int Spawn(int x) => build.Factory.Spawn(SpawnRequest.At(build.Context.Definitions.GetId(Goblin.Id), new Vector3Int(x, 5, Ground)) with { Seed = 1 });
        return new Session(build, Spawn(5), Spawn(7), Spawn(9));
    }

    private static readonly Effect Buff = new([new StatModifierGrant(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, CanModify: true, -0.5f, BuffFrames, FixedDuration: true)]);

    private static readonly TargetingSpec SelfTargeting = new(TargetShape.Self, MaximumRange: 0, Anchor: TargetAnchor.Caster);

    private static ItemDefinition Potion() => TestContent.Item(BuiltInItemIds.HealthPotion) with { Id = Guid.NewGuid(), Name = "Test Draught", Effects = [Buff] };

    private static void Apply(Session session, ActivatableDefinition definition, int? casterId = null, long now = 0) =>
        EffectSequence.Apply(definition.Effects, session.Use(definition, casterId, now));

    [TestMethod]
    public void TheSamePotionTwice_HoldsOneModifier_UntilTheSecondsExpiry()
    {
        var session = BuildSession();
        var potion = Potion();

        Apply(session, potion);
        Apply(session, potion, now: 100);

        Assert.AreEqual(100u + BuffFrames, Assert.ContainsSingle(session.Granted()).ExpiresAtFrame);
    }

    [TestMethod]
    public void TwoPotionsWithOneNameAndEffect_HoldTwo()
    {
        var session = BuildSession();

        Apply(session, Potion());
        Apply(session, Potion());

        Assert.HasCount(2, session.Granted());
    }

    [TestMethod]
    public void TwoCastersOfOneAction_HoldOne_CreditedToTheLater()
    {
        var session = BuildSession();
        var action = TestActivatables.Action() with { Effects = [Buff] };

        Apply(session, action, session.CasterId);
        Apply(session, action, session.OtherCasterId);

        var held = Assert.ContainsSingle(session.Granted());
        Assert.IsTrue(held.Source.IsEntity(session.Build.Context.EntityKeys.GetKey(session.OtherCasterId)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ASpellAndAScrollOfIt_HoldOne_InEitherOrder(bool spellFirst)
    {
        var session = BuildSession();
        var spell = TestActivatables.Spell(SelfTargeting, effects: [Buff]);
        var scroll = TestContent.Item(BuiltInItemIds.ScrollOfHealing) with { Id = Guid.NewGuid(), Activator = TestActivatables.Scroll(spell) };

        Apply(session, spellFirst ? spell : scroll);
        Apply(session, spellFirst ? scroll : spell);

        Assert.AreEqual(spell.Id, Assert.ContainsSingle(session.Granted()).GrantorId);
    }

    [TestMethod]
    public void AScrollsOwnActivationEffects_AreGrantedByTheScroll()
    {
        var session = BuildSession();
        var spell = TestActivatables.Spell(SelfTargeting, effects: [Buff]);
        var scroll = TestContent.Item(BuiltInItemIds.ScrollOfHealing) with { Id = Guid.NewGuid(), Activator = TestActivatables.Scroll(spell), ActivationEffects = [Buff] };

        ActivationEffectsApplier.Apply(session.Build.Context.EffectServices, session.TargetId, scroll, now: 0);
        Apply(session, scroll);

        CollectionAssert.AreEquivalent(new[] { scroll.Id, spell.Id }, session.Granted().Select(modifier => modifier.GrantorId).ToArray());
    }

    [TestMethod]
    public void AChainedEffect_KeepsTheGrantorOfWhatTriggeredIt()
    {
        var session = BuildSession();
        var action = TestActivatables.Action() with { Effects = [new Effect([new ChainedEffect(1f, [Buff])])] };

        Apply(session, action);
        Apply(session, action);

        Assert.AreEqual(action.Id, Assert.ContainsSingle(session.Granted()).GrantorId);
    }

    /// <summary>Two idols reaching one creature: each tick credits whichever is stronger there.</summary>
    [TestMethod]
    public void DreadFromTwoIdols_HoldsOneModifier()
    {
        var session = BuildSession();
        var dread = TestContent.Auras.Single(aura => aura.Name == "Dread");

        foreach (var idolId in new[] { session.CasterId, session.OtherCasterId })
        {
            var source = ActionSource.FromEntity(session.Build.EcsContext.ComponentManager, session.Build.Context.EntityKeys, idolId, session.Build.Context.EntityNaming);
            EffectSequence.Apply(dread.Effects, new EffectContext(session.Build.Context.EffectServices, source, dread.Id, SourceEntityId: null, session.TargetId, dread.EffectName, dread.Tags, Now: 0));
        }

        Assert.ContainsSingle(session.Granted());
    }

    /// <summary>Every shipped action and item, so a record added later is covered: a second use holds no more modifiers than the first.</summary>
    [TestMethod]
    public void EveryBuiltInActionAndItem_UsedTwice_HoldsNoMoreModifiersThanUsedOnce()
    {
        var session = BuildSession();
        var granting = 0;
        foreach (var definition in TestContent.Actions.Cast<ActivatableDefinition>().Concat(TestContent.Items))
        {
            var heldBefore = session.Granted().Count;
            ApplyStatModifierGrants(session, definition);
            var heldAfterOne = session.Granted().Count;
            ApplyStatModifierGrants(session, definition);

            Assert.HasCount(heldAfterOne, session.Granted(), $"{definition.Name} stacked with itself.");
            granting += heldAfterOne > heldBefore ? 1 : 0;
        }

        Assert.IsGreaterThan(5, granting, "The shipped content grants stat modifiers.");
    }

    private static void ApplyStatModifierGrants(Session session, ActivatableDefinition definition) =>
        EffectEntries.ForEach(definition, entry =>
        {
            if (entry is StatModifierGrant)
            {
                entry.Apply(session.Use(definition));
            }
        });
}
