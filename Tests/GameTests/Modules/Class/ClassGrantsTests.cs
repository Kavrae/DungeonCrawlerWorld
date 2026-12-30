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
using Game.Modules.Class;
using Game.Modules.Class.Components;
using Game.Modules.Health;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Spawning;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Class;

/// <summary>Giving a live entity a class, and taking one gained since spawning back from the player, with everything it brought (ClassGrants).</summary>
[TestClass]
public sealed class ClassGrantsTests
{
    private const float RaceMaximumHealth = 100f;

    private static BlueprintDefinition Feature(string name) => new(Guid.NewGuid(), name) { ClassFeature = new ClassFeatureFacet() };

    private static BlueprintDefinition ClassOf(string name, params BlueprintDefinition[] features) =>
        new(Guid.NewGuid(), name) { Class = new ClassFacet(), Includes = [.. features.Select(static feature => feature.Id)] };

    private static BlueprintDefinition CombinationOf(string name, params Guid[] classIds) =>
        new(Guid.NewGuid(), name) { ClassCombination = new ClassCombinationFacet(classIds) };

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

        public bool Grant(int entityId, ushort classId, ClassGrantKind grantedBy = ClassGrantKind.Advancement, ushort expiresAfterFloor = ClassMembershipComponent.Permanent) =>
            Context.ClassGrants.Grant(entityId, classId, grantedBy, expiresAfterFloor);

        /// <summary>A class of one feature, by name.</summary>
        public ushort PlainClass(string name) => RegisterClass(name, Feature($"{name} Feature"));

        /// <summary>Two plain classes and a combination of them that grants what combination declares.</summary>
        public (ushort First, ushort Second) ClassesCombining(Func<BlueprintDefinition, BlueprintDefinition> combination)
        {
            var first = PlainClass("First");
            var second = PlainClass("Second");
            Register(combination(CombinationOf("Combination", GuidOf(first), GuidOf(second))));
            return (first, second);
        }

        public Guid GuidOf(ushort blueprintId) => Context.Definitions.Get(blueprintId).Id;

        public string? ClassNamesOf(int entityId) => EntityHeritage.ClassNamesOf(Components, entityId, Context.Definitions);

        public ClassMembershipComponent OnlyMembershipOf(int entityId)
        {
            var memberships = new List<ClassMembershipComponent>();
            Components.GetMultiPool<ClassMembershipComponent>().CopyAll(entityId, memberships);
            return Assert.ContainsSingle(memberships);
        }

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
    public void ThePlayer_GainsAnyNumberOfClasses_EachAMembership_NamedInTheOrderGained()
    {
        var scene = new Scene();
        string[] names = ["First", "Second", "Third", "Fourth"];
        foreach (var name in names)
        {
            Assert.IsTrue(scene.Grant(scene.Player, scene.PlainClass(name)));
        }

        Assert.AreEqual("First, Second, Third, Fourth", scene.ClassNamesOf(scene.Player));
        Assert.IsFalse(scene.Components.GetPackedPool<ClassSlotsComponent>().Has(scene.Player));
        Assert.HasCount(names.Length, scene.Context.ClassGrants.RemovableClasses(scene.Player));
    }

    [TestMethod]
    public void AnNpc_GainsClassesIntoItsSlots_AndIsRefusedAThird_WithNothingBuilt()
    {
        var scene = new Scene();
        Assert.IsTrue(scene.Grant(scene.Other, scene.PlainClass("First")));
        Assert.IsTrue(scene.Grant(scene.Other, scene.PlainClass("Second")));
        var third = scene.PlainClass("Third");
        var before = scene.ComponentsOf(scene.Other);

        Assert.AreEqual(ClassGrantRefusal.NpcClassLimit, scene.Context.ClassGrants.RefusalOf(scene.Other, third));
        Assert.IsFalse(scene.Grant(scene.Other, third));
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.Apply(scene.Other, third));

        AssertSameComponents(before, scene.ComponentsOf(scene.Other));
        Assert.AreEqual("First, Second", scene.ClassNamesOf(scene.Other));
        Assert.IsFalse(scene.Components.GetMultiPool<ClassMembershipComponent>().Has(scene.Other));
    }

    /// <summary>What a blueprint brings is gained together or not at all.</summary>
    [TestMethod]
    public void ABlueprintBringingTwoClasses_IsRefusedToAnNpcWithOne_UnlessItHoldsOneOfThem()
    {
        var scene = new Scene();
        var first = scene.PlainClass("First");
        var second = scene.PlainClass("Second");
        var third = scene.PlainClass("Third");
        var definitions = scene.Context.Definitions;
        var both = scene.Register(new BlueprintDefinition(Guid.NewGuid(), "Both") { Includes = [definitions.Get(first).Id, definitions.Get(second).Id] });
        var another = scene.Create(definitions.GetId(Human.Id));
        scene.Grant(scene.Other, third);
        scene.Grant(another, first);

        Assert.AreEqual(ClassGrantRefusal.NpcClassLimit, scene.Context.ClassGrants.RefusalOf(scene.Other, both));
        Assert.IsTrue(scene.Grant(another, both));

        Assert.AreEqual("Third", scene.ClassNamesOf(scene.Other));
        Assert.AreEqual("First, Second", scene.ClassNamesOf(another));
    }

    [TestMethod]
    public void AnNpc_IsRefusedATemporaryClass()
    {
        var scene = new Scene();
        var classId = scene.PlainClass("Test Class");

        Assert.AreEqual(ClassGrantRefusal.TemporaryForNpc, scene.Context.ClassGrants.RefusalOf(scene.Other, classId, expiresAfterFloor: 3));
        Assert.IsFalse(scene.Grant(scene.Other, classId, ClassGrantKind.TemporaryForFloor, expiresAfterFloor: 3));
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.Context.EntityFactory.Apply(scene.Other, classId, ClassGrantKind.TemporaryForFloor, classExpiresAfterFloor: 3));

        Assert.IsNull(scene.ClassNamesOf(scene.Other));
    }

    [TestMethod]
    public void ASkeleton_IsJudgedByTheClassesItWillBeBuiltWith()
    {
        var scene = new Scene();
        var definitions = scene.Context.Definitions;
        var first = scene.PlainClass("First");
        var second = scene.PlainClass("Second");
        var born = scene.Register(new BlueprintDefinition(Guid.NewGuid(), "Born With Two")
        {
            Includes = [Goblin.Id, definitions.Get(first).Id, definitions.Get(second).Id],
        });
        scene.Context.ProcessingTierResolver.SetReferencePosition(new Vector3Int(10 * Game.World.Neighborhoods.SizeTiles, 0, 0));
        var skeleton = scene.Context.EntityFactory.Spawn(new SpawnRequest(born, 0, 0) { Seed = 1 });
        Assert.IsTrue(scene.Context.EntityFactory.Skeletons.IsSkeleton(skeleton));

        Assert.AreEqual(ClassGrantRefusal.NpcClassLimit, scene.Context.ClassGrants.RefusalOf(skeleton, scene.PlainClass("Third")));
        Assert.AreEqual(ClassGrantRefusal.AlreadyHeld, scene.Context.ClassGrants.RefusalOf(skeleton, first));

        Assert.IsTrue(scene.Context.EntityFactory.Skeletons.IsSkeleton(skeleton), "Asking never builds it.");
    }

    [TestMethod]
    [DataRow((ushort)3, ClassMembershipComponent.Permanent, true, DisplayName = "Permanent beats temporary")]
    [DataRow((ushort)3, (ushort)5, true, DisplayName = "A later floor beats an earlier one")]
    [DataRow((ushort)5, (ushort)3, false, DisplayName = "An earlier floor changes nothing")]
    [DataRow((ushort)3, (ushort)3, false, DisplayName = "The same floor changes nothing")]
    [DataRow(ClassMembershipComponent.Permanent, (ushort)3, false, DisplayName = "Temporary never shortens permanent")]
    public void GainingAHeldClassAgain_KeepsTheLongerGrant_AndBuildsNothingTwice(ushort firstExpiry, ushort secondExpiry, bool isExtended)
    {
        var scene = new Scene();
        var classId = scene.RegisterClass("Test Class", Feature("Speed") with { StatModifiers = [Bonus(StatModifierTarget.HealthRegen, 0.2f)] });
        scene.Grant(scene.Player, classId, ClassGrantKind.TemporaryForFloor, firstExpiry);

        Assert.AreEqual(isExtended ? ClassGrantRefusal.None : ClassGrantRefusal.AlreadyHeld, scene.Context.ClassGrants.RefusalOf(scene.Player, classId, secondExpiry));
        Assert.AreEqual(isExtended, scene.Grant(scene.Player, classId, ClassGrantKind.Achievement, secondExpiry));

        var membership = scene.OnlyMembershipOf(scene.Player);
        Assert.AreEqual(isExtended ? secondExpiry : firstExpiry, membership.ExpiresAfterFloor);
        Assert.AreEqual(isExtended ? ClassGrantKind.Achievement : ClassGrantKind.TemporaryForFloor, membership.GrantedBy);
        Assert.AreEqual(1, scene.Components.GetMultiPool<StatModifierComponent>().CountForEntity(scene.Player));
    }

    [TestMethod]
    public void WhatBringsNoClass_IsRefused()
    {
        var scene = new Scene();
        var trait = scene.Register(new BlueprintDefinition(Guid.NewGuid(), "Trait") { Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)] });

        Assert.AreEqual(ClassGrantRefusal.NotAClass, scene.Context.ClassGrants.RefusalOf(scene.Player, trait));
        Assert.IsFalse(scene.Grant(scene.Player, trait));
        Assert.IsFalse(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
    }

    [TestMethod]
    public void ClassesChanged_IsPublishedForAGainAndALoss_WithTheChangeInPlace_AndNotForAnExtension()
    {
        var scene = new Scene();
        var classId = scene.PlainClass("Test Class");
        var seen = new List<string>();
        scene.Context.EventBus.Subscribe<ClassesChangedEvent>(changed => seen.Add($"{changed.EntityId == scene.Player}: {scene.ClassNamesOf(changed.EntityId)}"));

        scene.Grant(scene.Player, classId, ClassGrantKind.TemporaryForFloor, expiresAfterFloor: 3);
        scene.Grant(scene.Player, classId);
        scene.Grant(scene.Player, classId);
        scene.Remove(classId);
        scene.Remove(classId);

        CollectionAssert.AreEqual(new[] { "True: Test Class", "True: " }, seen);
    }

    /// <summary>One class swapped for another between two looks leaves the same number of parts, and must still read as a change.</summary>
    [TestMethod]
    public void AClassSwappedForAnother_ChangesTheHeritage()
    {
        var scene = new Scene();
        var first = scene.PlainClass("First");
        var second = scene.PlainClass("Second");
        scene.Grant(scene.Player, first);
        var before = EntityHeritage.Of(scene.Components, scene.Player);
        Assert.AreEqual(before, EntityHeritage.Of(scene.Components, scene.Player));

        scene.Remove(first);
        scene.Grant(scene.Player, second);

        Assert.AreNotEqual(before, EntityHeritage.Of(scene.Components, scene.Player));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "First, then second")]
    [DataRow(true, DisplayName = "Second, then first")]
    public void ACombination_IsHeldWhileEveryClassItNeedsIs_WhateverOrderTheyCameIn(bool isSecondFirst)
    {
        var scene = new Scene();
        var (first, second) = scene.ClassesCombining(static combination => combination with
        {
            Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)],
            StatModifiers = [Bonus(StatModifierTarget.HealthRegen, 0.2f)],
            Immunities = [BuiltInImmunityIds.Fire],
        });
        ushort[] order = isSecondFirst ? [second, first] : [first, second];

        scene.Grant(scene.Player, order[0]);
        Assert.IsFalse(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        var withOne = scene.ComponentsOf(scene.Player);

        scene.Grant(scene.Player, order[1]);
        Assert.IsTrue(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        Assert.AreEqual(1, scene.Components.GetMultiPool<StatModifierComponent>().CountForEntity(scene.Player));
        Assert.AreEqual(1, scene.Components.GetMultiPool<ImmunityComponent>().CountForEntity(scene.Player));

        scene.Remove(order[1]);
        Assert.IsFalse(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        AssertSameComponents(withOne, scene.ComponentsOf(scene.Player));

        scene.Grant(scene.Player, order[1]);
        scene.Remove(order[0]);
        Assert.IsFalse(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        Assert.AreEqual(0, scene.Components.GetMultiPool<StatModifierComponent>().CountForEntity(scene.Player));
    }

    [TestMethod]
    public void ACombination_IsInPlaceWhenClassesChangedIsPublished()
    {
        var scene = new Scene();
        var (first, second) = scene.ClassesCombining(static combination => combination with { Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)] });
        var seen = new List<bool>();
        scene.Context.EventBus.Subscribe<ClassesChangedEvent>(changed => seen.Add(scene.Actions.Has(changed.EntityId, BuiltInActionIds.ToxicStrike)));

        scene.Grant(scene.Player, first);
        scene.Grant(scene.Player, second);
        scene.Remove(first);

        CollectionAssert.AreEqual(new[] { false, true, false }, seen);
    }

    [TestMethod]
    public void LosingAClass_SwitchesOffACombinationsToggle()
    {
        var scene = new Scene();
        var stance = Stance();
        scene.Context.Actions.Register(stance);
        var (first, second) = scene.ClassesCombining(combination => combination with { Actions = [new ActionGrant(stance.Id)] });
        scene.Grant(scene.Player, first);
        scene.Grant(scene.Player, second);
        scene.Context.Toggles.TurnOn(scene.Player, ActivatableReference.Action(stance.Id), stance, now: 0);
        Assert.AreEqual(1, scene.Components.GetMultiPool<ImmunityComponent>().CountForEntity(scene.Player));

        scene.Remove(first);

        Assert.AreEqual(0, scene.Components.GetMultiPool<ActiveToggleComponent>().CountForEntity(scene.Player));
        Assert.AreEqual(0, scene.Components.GetMultiPool<ImmunityComponent>().CountForEntity(scene.Player));
    }

    [TestMethod]
    public void AClassLost_TakesOnlyTheCombinationsThatNeedIt()
    {
        var scene = new Scene();
        var (first, second) = scene.ClassesCombining(static combination => combination with { Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)] });
        var third = scene.PlainClass("Third");
        scene.Register(CombinationOf("All Three", scene.GuidOf(first), scene.GuidOf(second), scene.GuidOf(third)) with { Actions = [new ActionGrant(BuiltInActionIds.Heal)] });
        foreach (var classId in new[] { third, second, first })
        {
            scene.Grant(scene.Player, classId);
        }

        Assert.IsTrue(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        Assert.IsTrue(scene.Actions.Has(scene.Player, BuiltInActionIds.Heal));

        scene.Remove(third);

        Assert.IsTrue(scene.Actions.Has(scene.Player, BuiltInActionIds.ToxicStrike));
        Assert.IsFalse(scene.Actions.Has(scene.Player, BuiltInActionIds.Heal));
    }

    [TestMethod]
    public void AFeatureACombinationShares_StaysWithTheClassThatBringsIt_AndIsBuiltOnce()
    {
        var scene = new Scene();
        var shared = Feature("Shared") with { StatModifiers = [Bonus(StatModifierTarget.HealthRegen, 0.2f)] };
        var first = scene.RegisterClass("First", shared);
        var second = scene.PlainClass("Second");
        scene.Register(CombinationOf("Combination", scene.GuidOf(first), scene.GuidOf(second)) with { Includes = [shared.Id] });
        scene.Grant(scene.Player, first);
        scene.Grant(scene.Player, second);
        Assert.AreEqual(1, scene.Components.GetMultiPool<StatModifierComponent>().CountForEntity(scene.Player));

        scene.Remove(second);

        Assert.AreEqual(1, scene.Components.GetMultiPool<StatModifierComponent>().CountForEntity(scene.Player));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "Spawned with both")]
    [DataRow(false, DisplayName = "Spawned with one, gained the other")]
    public void AnNpcWithBothClasses_HasTheCombination(bool isSpawnedWithBoth)
    {
        var scene = new Scene();
        var (first, second) = scene.ClassesCombining(static combination => combination with
        {
            Actions = [new ActionGrant(BuiltInActionIds.ToxicStrike)],
            StatModifiers = [Bonus(StatModifierTarget.HealthRegen, 0.2f)],
        });
        Guid[] spawnedWith = isSpawnedWithBoth ? [Human.Id, scene.GuidOf(first), scene.GuidOf(second)] : [Human.Id, scene.GuidOf(first)];
        var npc = scene.Create(scene.Register(new BlueprintDefinition(Guid.NewGuid(), "Npc") { Includes = spawnedWith }));
        Assert.AreEqual(isSpawnedWithBoth, scene.Actions.Has(npc, BuiltInActionIds.ToxicStrike));

        scene.Grant(npc, second);

        Assert.IsTrue(scene.Actions.Has(npc, BuiltInActionIds.ToxicStrike));
        var modifiers = new List<StatModifierComponent>();
        scene.Components.GetMultiPool<StatModifierComponent>().CopyAll(npc, modifiers);
        Assert.ContainsSingle(modifiers.Where(static modifier => modifier.Source.Cause == new SourceCause(SourceCauseKind.Class, "Combination")));
    }

    [TestMethod]
    public void WhatABlueprintDeclaresAfterItsClasses_WinsOverTheirCombination()
    {
        var scene = new Scene();
        var stance = Stance();
        var own = stance with { Name = "Own" };
        var (first, second) = scene.ClassesCombining(combination => combination with { Actions = [new ActionGrant(stance.Id, stance)] });

        var blueprintId = scene.Register(new BlueprintDefinition(Guid.NewGuid(), "Npc") { Includes = [Human.Id, scene.GuidOf(first), scene.GuidOf(second)], Actions = [new ActionGrant(stance.Id, own)] });

        Assert.IsTrue(scene.Context.Definitions.Resolve(blueprintId).TryGetAction(stance.Id, out var grant));
        Assert.AreSame(own, grant.Override);
    }

    [TestMethod]
    public void ACombinationThatBreaksARule_FailsToResolve()
    {
        var first = ClassOf("First");
        var second = ClassOf("Second");
        var valid = CombinationOf("Valid", first.Id, second.Id);
        (BlueprintDefinition Definition, string Problem)[] refused =
        [
            (CombinationOf("Alone", first.Id), "two or more classes"),
            (CombinationOf("Twice", first.Id, first.Id), "two or more classes"),
            (CombinationOf("Unknown", first.Id, Guid.NewGuid()), "not a registered class"),
            (CombinationOf("Sized", first.Id, second.Id) with { Size = new Vector2Byte(2, 2) }, "a size"),
            (CombinationOf("Classy", first.Id, second.Id) with { Class = new ClassFacet() }, "both a class and a class combination"),
            (new BlueprintDefinition(Guid.NewGuid(), "Includer") { Includes = [valid.Id] }, "comes only with the classes it needs"),
        ];

        foreach (var (definition, problem) in refused)
        {
            var registry = new BlueprintRegistry();
            foreach (var registered in new[] { first, second, valid, definition })
            {
                registry.Register(registered);
            }

            var failure = Assert.ThrowsExactly<InvalidOperationException>(registry.ResolveAll);

            Assert.Contains($"'{definition.Name}'", failure.Message);
            Assert.Contains(problem, failure.Message);
        }
    }

    [TestMethod]
    public void ACombinationWhoseBuildAddsAModifier_IsRefusedByValidation()
    {
        var scene = new Scene();
        scene.ClassesCombining(static combination => combination with
        {
            Build = static context => StatModifierEffects.Apply(context.ComponentManager, context.EntityId, StatModifierTarget.HealthRegen, StatModifierOperation.Multiplicative,
                StatModifierPolarity.Buff, canModify: true, magnitude: 0.1f, Engine.ECS.Systems.FrameDeadline.Never, context.PartSource()),
        });

        var failure = Assert.ThrowsExactly<InvalidOperationException>(() => ClassRemovalValidation.EnsureEveryClassCanBeTakenBack(scene.ModuleBuild, checksOnlyModClasses: true));

        Assert.Contains("Class combination 'Combination'", failure.Message);
    }

    [TestMethod]
    public void ABlueprintOfThreeClasses_FailsToResolve()
    {
        var registry = new BlueprintRegistry();
        BlueprintDefinition[] classes = [ClassOf("First"), ClassOf("Second"), ClassOf("Third")];
        foreach (var definition in classes)
        {
            registry.Register(definition);
        }

        registry.Register(new BlueprintDefinition(Guid.NewGuid(), "Overqualified") { Includes = [.. classes.Select(static definition => definition.Id)] });

        var failure = Assert.ThrowsExactly<InvalidOperationException>(registry.ResolveAll);

        Assert.Contains("'Overqualified' has 3 classes", failure.Message);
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
