using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.ComponentProperties;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Health;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Spawning;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Class;

/// <summary>Taking a class gained since spawning back from the player, with everything it brought (ClassGrants).</summary>
[TestClass]
public sealed class ClassGrantsTests
{
    private const float RaceMaximumHealth = 100f;

    private static BlueprintDefinition Feature(string name) => new(Guid.NewGuid(), name) { ClassFeature = new ClassFeatureFacet() };

    private static BlueprintDefinition ClassOf(string name, params BlueprintDefinition[] features) =>
        new(Guid.NewGuid(), name) { Class = new ClassFacet(), Includes = [.. features.Select(static feature => feature.Id)] };

    private static BlueprintStatModifier Bonus(StatModifierTarget target, float magnitude) =>
        new(target, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, magnitude);

    /// <summary>A whole build whose player is a one-part test race, unplaced.</summary>
    private sealed class Scene
    {
        private readonly GameBuildPassResult _build = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 3)));

        public Scene()
        {
            var race = Register(new BlueprintDefinition(Guid.NewGuid(), "Test Race") { Race = TestRaces.OnePart(RaceMaximumHealth) });
            Player = Create(race);
            Other = Create(race);
            _build.World.PlayerEntityId = Player;
        }

        public int Player { get; }

        /// <summary>An entity of the same race that isn't the player.</summary>
        public int Other { get; }

        public GameModuleContext Context => _build.Context;

        public ComponentManager Components => Context.ComponentManager;

        public MultiComponentPool<AppliedBlueprintComponent> AppliedParts => Components.GetMultiPool<AppliedBlueprintComponent>();

        public EntityActions Actions => EntityActions.For(Components, Context.Actions, Context.Definitions);

        public ushort Register(BlueprintDefinition definition) => Context.Definitions.Register(definition);

        /// <summary>Registers features, then a class of them, and returns the class.</summary>
        public ushort RegisterClass(string name, params BlueprintDefinition[] features)
        {
            foreach (var feature in features)
            {
                Register(feature);
            }

            return Register(ClassOf(name, features));
        }

        public int Create(ushort blueprintId)
        {
            var entityId = Context.EntityManager.CreateEntity();
            Context.EntityFactory.BuildSkeleton(Components, entityId, blueprintId, seed: 1);
            Context.EntityFactory.BuildComplete(Components, entityId, blueprintId, seed: 1, now: 0);
            return entityId;
        }

        public void Apply(int entityId, ushort blueprintId) => Context.EntityFactory.Apply(entityId, blueprintId);

        public void MakePlayer(int entityId) => _build.World.PlayerEntityId = entityId;

        public bool Remove(ushort classId) => Context.ClassGrants.Remove(Player, classId);

        public Dictionary<string, string> ComponentsOf(int entityId) => ClassRemovalValidation.ComponentsOf(new GameEntitySnapshots(Context, _build.World), entityId);

        public GameModuleBuild ModuleBuild => new(_build.EcsContext, _build.World, _build.Context, _build.Modules, _build.Declarations);
    }

    private static void AssertSameComponents(Dictionary<string, string> expected, Dictionary<string, string> actual)
    {
        var different = expected.Keys.Union(actual.Keys).Where(component => expected.GetValueOrDefault(component) != actual.GetValueOrDefault(component)).Select(component => $"{component}: {expected.GetValueOrDefault(component)} -> {actual.GetValueOrDefault(component)}");
        Assert.IsEmpty(different, string.Join("\n", different));
    }

    /// <summary>Writes an undamaged body's health out, which reads the same as none stored: any change of maximum health does it.</summary>
    private static void StoreFullHealth(Scene scene, int entityId)
    {
        var bodyParts = EntityBodyParts.For(scene.Components, scene.Context.Definitions);
        foreach (var part in bodyParts.Parts(entityId))
        {
            bodyParts.SetCurrentHealth(entityId, part.PartId, part.CurrentHealth);
        }
    }

    [TestMethod]
    public void EveryRegisteredClass_GainedAndLost_LeavesThePlayerAsItWas()
    {
        var scene = new Scene();
        var definitions = scene.Context.Definitions;
        var classIds = Enumerable.Range(1, definitions.Count).Select(static id => (ushort)id).Where(id => definitions.Classes.TryGet(id, out _)).ToList();
        Assert.IsNotEmpty(classIds);

        foreach (var classId in classIds)
        {
            var player = scene.Create(definitions.GetId(Human.Id));
            scene.MakePlayer(player);
            StoreFullHealth(scene, player);
            var before = scene.ComponentsOf(player);

            scene.Apply(player, classId);
            CollectionAssert.AreNotEquivalent(before.ToArray(), scene.ComponentsOf(player).ToArray());
            Assert.IsTrue(scene.Context.ClassGrants.Remove(player, classId));

            AssertSameComponents(before, scene.ComponentsOf(player));
        }
    }

    [TestMethod]
    public void Remove_TakesBackTheActionsModifiersAndImmunitiesOfEveryFeature()
    {
        var scene = new Scene();
        var before = scene.ComponentsOf(scene.Player);
        var classId = scene.RegisterClass(
            "Test Class",
            Feature("Strike") with { Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)] },
            Feature("Speed") with { StatModifiers = [Bonus(StatModifierTarget.ActionLockFrames, -0.1f), Bonus(StatModifierTarget.HealthRegen, 0.2f)] },
            Feature("Cold Blood") with { Immunities = [BuiltInImmunityIds.Fire] });

        scene.Apply(scene.Player, classId);
        Assert.IsTrue(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        Assert.AreEqual(2, scene.Components.GetMultiPool<StatModifierComponent>().CountForEntity(scene.Player));
        Assert.AreEqual(1, scene.Components.GetMultiPool<ImmunityComponent>().CountForEntity(scene.Player));

        Assert.IsTrue(scene.Remove(classId));

        Assert.IsFalse(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        AssertSameComponents(before, scene.ComponentsOf(scene.Player));
    }

    [TestMethod]
    public void Remove_AMaximumHealthClass_FromAHurtPlayer_KeepsTheHealthItIsMissing()
    {
        var scene = new Scene();
        var classId = scene.RegisterClass("Test Class", Feature("Tough") with { StatModifiers = [Bonus(StatModifierTarget.MaximumHealth, 0.5f)] });
        var bodyParts = EntityBodyParts.For(scene.Components, scene.Context.Definitions);
        scene.Apply(scene.Player, classId);
        var partId = CurrentPart().PartId;
        Assert.AreEqual(150f, CurrentPart().CurrentHealth, 0.01f);
        bodyParts.SetCurrentHealth(scene.Player, partId, 120f);

        scene.Remove(classId);

        Assert.AreEqual(70f, CurrentPart().CurrentHealth, 0.01f, "30 short of 150 is 30 short of 100.");

        BodyPartView CurrentPart()
        {
            foreach (var part in bodyParts.Parts(scene.Player))
            {
                return part;
            }

            throw new AssertFailedException("No body part.");
        }
    }

    [TestMethod]
    public void Remove_KeepsAFeatureAnotherClassBrings_UntilThatClassGoesToo()
    {
        var scene = new Scene();
        var shared = Feature("Shared") with { Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)], StatModifiers = [Bonus(StatModifierTarget.HealthRegen, 0.2f)] };
        var first = scene.RegisterClass("First", shared);
        var second = scene.Register(ClassOf("Second", shared));
        scene.Apply(scene.Player, first);
        scene.Apply(scene.Player, second);

        scene.Remove(first);

        Assert.IsTrue(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        Assert.AreEqual(1, scene.Components.GetMultiPool<StatModifierComponent>().CountForEntity(scene.Player));

        scene.Remove(second);

        Assert.IsFalse(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        Assert.AreEqual(0, scene.Components.GetMultiPool<StatModifierComponent>().CountForEntity(scene.Player));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "Applied before the class")]
    [DataRow(false, DisplayName = "Applied after the class")]
    public void Remove_KeepsAFeatureAlsoAppliedOnItsOwn(bool isFeatureFirst)
    {
        var scene = new Scene();
        var feature = Feature("Strike") with { Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)] };
        var classId = scene.RegisterClass("Test Class", feature);
        var featureId = scene.Context.Definitions.GetId(feature.Id);
        foreach (var applied in isFeatureFirst ? new[] { featureId, classId } : [classId, featureId])
        {
            scene.Apply(scene.Player, applied);
        }

        Assert.IsTrue(scene.Remove(classId));

        Assert.IsTrue(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        Assert.AreEqual(featureId, Assert.ContainsSingle(AppliedBlueprints.InOrder(scene.AppliedParts, scene.Player)).BlueprintId);
    }

    [TestMethod]
    public void PartsAppliedAfterOneWasRemoved_NeverShareAnOrder()
    {
        var scene = new Scene();
        var first = scene.RegisterClass("First", Feature("First Feature"));
        var second = scene.RegisterClass("Second", Feature("Second Feature"));
        var third = scene.RegisterClass("Third", Feature("Third Feature"));
        scene.Apply(scene.Player, first);
        scene.Apply(scene.Player, second);

        scene.Remove(first);
        scene.Apply(scene.Player, third);

        var orders = AppliedBlueprints.InOrder(scene.AppliedParts, scene.Player).Select(static part => part.Order).ToList();
        CollectionAssert.AllItemsAreUnique(orders);
        CollectionAssert.AreEqual(new[] { second, third }, scene.Context.ClassGrants.RemovableClasses(scene.Player).ToArray());
    }

    /// <summary>A toggle action that holds an immunity while it is on.</summary>
    private static ActionDefinition Stance() =>
        new(Guid.NewGuid(), "Stance", null, "?", Color.White, [],
            Effects: [new Effect([new ImmunityGrant(BuiltInImmunityIds.Fire)])],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Self, MaximumRange: 0), new ActionTiming(ActionTimingCategory.FreeCast)),
            Toggle: ToggleSpec.HoldsEffectsOnly);

    [TestMethod]
    [DataRow(false, DisplayName = "The toggle's action goes")]
    [DataRow(true, DisplayName = "The race's own version of the action comes back")]
    public void Remove_SwitchesOffAToggleWhoseActionGoesOrChanges_TakingBackWhatItHeld(bool isAlsoHeldWithoutTheClass)
    {
        var scene = new Scene();
        var stance = Stance();
        scene.Context.Actions.Register(stance);
        if (isAlsoHeldWithoutTheClass)
        {
            scene.Apply(scene.Player, scene.Register(new BlueprintDefinition(Guid.NewGuid(), "Trait") { Actions = [new ActionGrant(stance.Id, stance with { Effects = [] })] }));
        }

        var classId = scene.RegisterClass("Test Class", Feature("Stance") with { Actions = [new ActionGrant(stance.Id, stance)] });
        scene.Apply(scene.Player, classId);
        scene.Context.Toggles.TurnOn(scene.Player, ActivatableReference.Action(stance.Id), stance, now: 0);
        Assert.AreEqual(1, scene.Components.GetMultiPool<ImmunityComponent>().CountForEntity(scene.Player));

        scene.Remove(classId);

        Assert.AreEqual(0, scene.Components.GetMultiPool<ActiveToggleComponent>().CountForEntity(scene.Player));
        Assert.AreEqual(0, scene.Components.GetMultiPool<ImmunityComponent>().CountForEntity(scene.Player));
        Assert.AreEqual(isAlsoHeldWithoutTheClass, scene.Actions.Has(scene.Player, stance.Id));
    }

    [TestMethod]
    public void Remove_LeavesOnAToggleThePlayerHoldsOnItsOwn()
    {
        var scene = new Scene();
        var stance = Stance();
        scene.Context.Actions.Register(stance);
        scene.Components.GetMultiPool<ActionInstanceComponent>().Add(scene.Player, new ActionInstanceComponent(stance.Id, overrideDefinition: null));
        var classId = scene.RegisterClass("Test Class", Feature("Stance") with { Actions = [new ActionGrant(stance.Id)] });
        scene.Apply(scene.Player, classId);
        scene.Context.Toggles.TurnOn(scene.Player, ActivatableReference.Action(stance.Id), stance, now: 0);

        scene.Remove(classId);

        Assert.AreEqual(1, scene.Components.GetMultiPool<ActiveToggleComponent>().CountForEntity(scene.Player));
    }

    [TestMethod]
    public void Remove_CancelsTheWindupOfALostToggle()
    {
        var scene = new Scene();
        var stance = Stance();
        scene.Context.Actions.Register(stance);
        var classId = scene.RegisterClass("Test Class", Feature("Stance") with { Actions = [new ActionGrant(stance.Id)] });
        scene.Apply(scene.Player, classId);
        scene.Components.Merge(scene.Player, PendingWindupComponent.ForAction(stance, default, readyAtFrame: 30));

        scene.Remove(classId);

        Assert.IsFalse(scene.Components.GetPackedPool<PendingWindupComponent>().Has(scene.Player));
    }

    [TestMethod]
    public void OnlyThePlayerLosesAClass_AndOnlyOneGainedSinceSpawning()
    {
        var scene = new Scene();
        var classId = scene.RegisterClass("Test Class", Feature("Feature"));
        scene.Apply(scene.Other, classId);
        Assert.IsEmpty(scene.Context.ClassGrants.RemovableClasses(scene.Other));
        Assert.IsFalse(scene.Context.ClassGrants.Remove(scene.Other, classId));
        Assert.IsFalse(scene.Remove(classId), "The player doesn't hold it.");

        var bornWithIt = scene.Create(classId);
        scene.MakePlayer(bornWithIt);

        Assert.IsEmpty(scene.Context.ClassGrants.RemovableClasses(bornWithIt));
        Assert.IsFalse(scene.Context.ClassGrants.Remove(bornWithIt, classId));
    }

    [TestMethod]
    public void WhatAFeatureGrants_IsCreditedToItsClass()
    {
        var scene = new Scene();
        var classId = scene.RegisterClass("Test Class", Feature("Speed") with { StatModifiers = [Bonus(StatModifierTarget.HealthRegen, 0.2f)] });

        scene.Apply(scene.Player, classId);

        var modifiers = new List<StatModifierComponent>();
        scene.Components.GetMultiPool<StatModifierComponent>().CopyAll(scene.Player, modifiers);
        Assert.AreEqual(new SourceCause(SourceCauseKind.Class, "Test Class"), Assert.ContainsSingle(modifiers).Source.Cause);
    }

    [TestMethod]
    public void AClassWhoseBuildAddsAModifier_IsRefusedByValidation()
    {
        var scene = new Scene();
        scene.Register(new BlueprintDefinition(Guid.NewGuid(), "Leaky")
        {
            Class = new ClassFacet(),
            Build = static context => StatModifierEffects.Apply(context.ComponentManager, context.EntityId, StatModifierTarget.HealthRegen, StatModifierOperation.Multiplicative,
                StatModifierPolarity.Buff, canModify: true, magnitude: 0.1f, Engine.ECS.Systems.FrameDeadline.Never, context.PartSource()),
        });

        var failure = Assert.ThrowsExactly<InvalidOperationException>(() => ClassRemovalValidation.EnsureEveryClassCanBeTakenBack(scene.ModuleBuild, checksOnlyModClasses: true));

        Assert.Contains("'Leaky'", failure.Message);
        Assert.Contains(nameof(StatModifierComponent), failure.Message);
    }

    /// <summary>A bonus whose sums don't add back up exactly is still the same health to anyone reading it.</summary>
    [TestMethod]
    public void AClassWhoseBonusLeavesARoundingError_PassesValidation()
    {
        var scene = new Scene();
        scene.RegisterClass("Uneven", Feature("Uneven Toughness") with { StatModifiers = [Bonus(StatModifierTarget.MaximumHealth, 0.0733f), Bonus(StatModifierTarget.MaximumHealth, 0.1191f)] });

        ClassRemovalValidation.EnsureEveryClassCanBeTakenBack(scene.ModuleBuild, checksOnlyModClasses: true);
    }

    [TestMethod]
    public void EveryRegisteredClass_PassesValidation() =>
        ClassRemovalValidation.EnsureEveryClassCanBeTakenBack(new Scene().ModuleBuild);

    [TestMethod]
    public void AClassOrFeatureThatCantBeTakenBack_FailsToResolve()
    {
        var trait = new BlueprintDefinition(Guid.NewGuid(), "Trait");
        (BlueprintDefinition Definition, string Problem)[] refused =
        [
            (ClassOf("Racial Class") with { Race = TestRaces.OnePart() }, "a race"),
            (Feature("Growth") with { Size = new Vector2Byte(2, 2) }, "a size"),
            (ClassOf("Direct Class") with { Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)] }, "declares actions itself"),
            (ClassOf("Trait Class", trait), "isn't a class feature"),
            (ClassOf("Both") with { ClassFeature = new ClassFeatureFacet() }, "both a class and a class feature"),
        ];

        foreach (var (definition, problem) in refused)
        {
            var registry = new BlueprintRegistry();
            registry.Register(trait);
            registry.Register(definition);

            var failure = Assert.ThrowsExactly<InvalidOperationException>(registry.ResolveAll);

            Assert.Contains($"'{definition.Name}'", failure.Message);
            Assert.Contains(problem, failure.Message);
        }
    }
}
