using Engine.ECS.Components;
using Engine.Math;
using Engine.Tiles;
using Game.Admin;
using Game.Blueprints;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.ComponentProperties;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules;
using Game.Modules.Achievements.Components;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Class;
using Game.Modules.Class.Components;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Notifications;
using Game.Spawning;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Class;

/// <summary>The classes the player is offered, and gains, by reaching floors (ClassAdvancement).</summary>
[TestClass]
public sealed class ClassAdvancementTests
{
    private const int First = ClassAdvancementRule.FirstClassFloor;
    private const int Sub = ClassAdvancementRule.SubclassFloor;

    /// <summary>A whole build whose only starting classes are the test's own: four elements that offer each other, one with a subclass, and a plain class with one.</summary>
    private sealed class Scene
    {
        private readonly GameBuildPassResult _build = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 3)));

        private readonly List<string> _notifications = [];

        public Scene()
        {
            Context.EventBus.Subscribe<NotificationRequestedEvent>(requested => _notifications.Add($"{requested.Title} | {requested.Text}"));
            var definitions = Context.Definitions;
            foreach (var builtIn in Enumerable.Range(1, definitions.Count).Select(id => definitions.Get((ushort)id)).Where(static definition => definition.Class is { IsStartingClass: true }).ToList())
            {
                definitions.Register(builtIn with { Class = new ClassFacet() });
            }

            Guid[] elements = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
            var iceSubclass = Register("Ice Subclass", Guid.NewGuid(), new ClassFacet());
            Register("Plain Subclass", Guid.NewGuid(), new ClassFacet());
            ClassAdvancementRule[] rules =
            [
                new(12) { Group = elements, RequiredGroupHeld = 3, IsAutomatic = true },
                new(6) { Group = elements, OffersSubclasses = true },
                new(9) { Group = elements, RequiredGroupHeld = 2 },
            ];
            Register("Ice", elements[0], new ClassFacet { IsStartingClass = true, Advancement = rules, Subclasses = [iceSubclass] });
            foreach (var (name, id) in new[] { "Fire", "Earth", "Wind" }.Zip(elements[1..]))
            {
                Register(name, id, new ClassFacet { IsStartingClass = true, Advancement = rules });
            }

            Register("Plain", Guid.NewGuid(), new ClassFacet { IsStartingClass = true, Subclasses = [definitions.Get(IdOf("Plain Subclass")).Id] });

            Player = Context.EntityManager.CreateEntity();
            Context.EntityFactory.BuildSkeleton(Components, Player, definitions.GetId(Human.Id), seed: 1);
            Context.EntityFactory.BuildComplete(Components, Player, definitions.GetId(Human.Id), seed: 1, now: 0);
            _build.World.PlayerEntityId = Player;
        }

        public int Player { get; }

        public GameModuleContext Context => _build.Context;

        public ComponentManager Components => Context.ComponentManager;

        public ushort IdOf(string name) =>
            (ushort)Enumerable.Range(1, Context.Definitions.Count).Single(id => Context.Definitions.Get((ushort)id).Name == name);

        /// <summary>Registers a starting class that offers another for each floor from 3, and takes it on floor 2.</summary>
        public void TakeActress(float featureKeepChance)
        {
            Register("Actress", Guid.NewGuid(), new ClassFacet
            {
                IsStartingClass = true,
                Advancement = [new(3) { IsForEachFloor = true, OffersStartingClasses = true, FeatureKeepChance = featureKeepChance }],
            });
            ReachFloor(First);
            Assert.IsTrue(Take(First, "Actress"));
        }

        /// <summary>Registers a starting class of features.</summary>
        public void RegisterFeatured(string name, params BlueprintDefinition[] features)
        {
            foreach (var feature in features)
            {
                Context.Definitions.Register(feature);
            }

            Context.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), name)
            {
                Class = new ClassFacet { IsStartingClass = true },
                Includes = [.. features.Select(static feature => feature.Id)],
            });
        }

        /// <summary>The notifications asked for since the last call, as "title | text".</summary>
        public List<string> Notifications()
        {
            Context.EventBus.DispatchBuffered<NotificationRequestedEvent>();
            var shown = _notifications.ToList();
            _notifications.Clear();
            return shown;
        }

        /// <summary>The stat modifiers the player has from classes, held or kept from, and not from their race.</summary>
        public List<StatModifierComponent> Modifiers()
        {
            var modifiers = new List<StatModifierComponent>();
            Components.GetMultiPool<StatModifierComponent>().CopyAll(Player, modifiers);
            return [.. modifiers.Where(static modifier => modifier.Source.Cause.Kind == SourceCauseKind.Class)];
        }

        public Dictionary<string, string> ComponentsOfPlayer() => ClassRemovalValidation.ComponentsOf(new GameEntitySnapshots(Context, _build.World), Player);

        private Guid Register(string name, Guid id, ClassFacet facet)
        {
            Context.Definitions.Register(new BlueprintDefinition(id, name) { Class = facet });
            return id;
        }

        public void ReachFloor(int floor)
        {
            if (Context.FloorProgress.CurrentFloor == 0)
            {
                Context.FloorProgress.Enter(1);
            }

            while (Context.FloorProgress.CurrentFloor < floor)
            {
                Context.FloorProgress.Complete();
            }
        }

        public bool Take(int floor, string name) => Context.ClassAdvancement.Take(floor, IdOf(name));

        /// <summary>Every open offer, as "floor: class, class".</summary>
        public string Offers() => string.Join("; ", Context.ClassAdvancement.Offers().Select(offer => $"{offer.Floor}: {string.Join(", ", offer.ClassIds.Select(id => Context.Definitions.Get(id).Name))}"));

        public string? Classes() => EntityHeritage.ClassNamesOf(Components, Player, Context.Definitions);
    }

    [TestMethod]
    public void NoClassIsOfferedBeforeFloorTwo_ThenEveryStartingClassIs()
    {
        var scene = new Scene();

        scene.ReachFloor(First - 1);
        Assert.AreEqual("", scene.Offers());
        Assert.IsFalse(scene.Take(First, "Ice"));

        scene.ReachFloor(First);
        Assert.AreEqual("2: Ice, Fire, Earth, Wind, Plain", scene.Offers());
        Assert.IsNull(scene.Classes());
    }

    [TestMethod]
    public void AClassWithNoRules_OffersItsSubclassOnFloorSix()
    {
        var scene = new Scene();
        scene.ReachFloor(First);
        Assert.IsTrue(scene.Take(First, "Plain"));

        scene.ReachFloor(Sub - 1);
        Assert.AreEqual("", scene.Offers());

        scene.ReachFloor(Sub);
        Assert.AreEqual("6: Plain Subclass", scene.Offers());
        Assert.IsTrue(scene.Take(Sub, "Plain Subclass"));

        scene.ReachFloor(12);
        Assert.AreEqual("", scene.Offers());
        Assert.AreEqual("Plain, Plain Subclass", scene.Classes());
    }

    [TestMethod]
    public void AnElement_OffersASecondAndAThird_ThenGivesTheLast()
    {
        var scene = new Scene();
        scene.ReachFloor(First);
        scene.Take(First, "Ice");
        scene.ReachFloor(6);
        Assert.AreEqual("6: Ice Subclass, Fire, Earth, Wind", scene.Offers());
        scene.Take(6, "Earth");
        Assert.AreEqual("", scene.Offers());

        scene.ReachFloor(9);
        Assert.AreEqual("9: Fire, Wind", scene.Offers());
        scene.Take(9, "Wind");

        scene.ReachFloor(11);
        Assert.AreEqual("Ice, Earth, Wind", scene.Classes());
        scene.ReachFloor(12);
        Assert.AreEqual("Ice, Earth, Wind, Fire", scene.Classes());
        Assert.AreEqual("", scene.Offers());
    }

    [TestMethod]
    public void AnElementThatTookItsSubclass_IsOfferedNoMoreElements()
    {
        var scene = new Scene();
        scene.ReachFloor(First);
        scene.Take(First, "Ice");
        scene.ReachFloor(6);
        scene.Take(6, "Ice Subclass");

        scene.ReachFloor(12);

        Assert.AreEqual("", scene.Offers());
        Assert.AreEqual("Ice, Ice Subclass", scene.Classes());
    }

    [TestMethod]
    public void OffersLeftAlone_WaitAcrossFloors_AndOpenOneAfterAnother()
    {
        var scene = new Scene();
        scene.ReachFloor(12);
        Assert.AreEqual("2: Ice, Fire, Earth, Wind, Plain", scene.Offers());

        scene.Take(First, "Ice");
        Assert.AreEqual("6: Ice Subclass, Fire, Earth, Wind", scene.Offers());
        scene.Take(6, "Fire");
        Assert.AreEqual("9: Earth, Wind", scene.Offers());
        scene.Take(9, "Earth");

        Assert.AreEqual("", scene.Offers());
        Assert.AreEqual("Ice, Fire, Earth, Wind", scene.Classes(), "The third makes the last automatic at once.");
    }

    [TestMethod]
    public void AClassGainedAnotherWay_IsNoFirstClass_AndIsNotOffered()
    {
        var scene = new Scene();
        scene.Context.ClassGrants.Grant(scene.Player, scene.IdOf("Fire"), ClassGrantKind.Achievement);
        scene.ReachFloor(First);
        Assert.AreEqual("2: Ice, Earth, Wind, Plain", scene.Offers());

        scene.Take(First, "Plain");
        scene.ReachFloor(12);

        Assert.AreEqual("6: Plain Subclass", scene.Offers(), "The path is the chosen class's, not the earlier one's.");
        Assert.AreEqual("Fire, Plain", scene.Classes());
    }

    [TestMethod]
    public void AClassHeldForATime_IsStillOffered_AndTakingItMakesItForGood()
    {
        var scene = new Scene();
        scene.ReachFloor(First);
        scene.Take(First, "Ice");
        scene.Context.ClassGrants.Grant(scene.Player, scene.IdOf("Fire"), ClassGrantKind.TemporaryForFloor, expiresAfterFloor: 6);
        scene.ReachFloor(6);
        Assert.AreEqual("6: Ice Subclass, Fire, Earth, Wind", scene.Offers());

        Assert.IsTrue(scene.Take(6, "Fire"));

        Assert.AreEqual("", scene.Offers());
        var memberships = new List<ClassMembershipComponent>();
        scene.Components.GetMultiPool<ClassMembershipComponent>().CopyAll(scene.Player, memberships);
        var fire = memberships.Single(membership => membership.ClassId == scene.IdOf("Fire"));
        Assert.IsTrue(fire.IsPermanent);
        Assert.AreEqual((ushort)6, fire.AdvancementFloor);
    }

    [TestMethod]
    public void Take_IsRefusedForWhatIsNotOffered_ChangingNothing()
    {
        var scene = new Scene();
        scene.ReachFloor(First);

        Assert.IsFalse(scene.Take(First, "Ice Subclass"));
        Assert.IsFalse(scene.Take(6, "Ice"));
        Assert.IsNull(scene.Classes());

        Assert.IsTrue(scene.Take(First, "Ice"));
        Assert.IsFalse(scene.Take(First, "Fire"), "The first class is chosen once.");
        Assert.AreEqual("Ice", scene.Classes());
    }

    [TestMethod]
    public void LosingAClass_OpensTheOfferItCameFromAgain()
    {
        var scene = new Scene();
        scene.ReachFloor(6);
        scene.Take(First, "Ice");
        scene.Take(6, "Fire");

        scene.Context.ClassGrants.Remove(scene.Player, scene.IdOf("Fire"));

        Assert.AreEqual("6: Ice Subclass, Fire, Earth, Wind", scene.Offers());
    }

    [TestMethod]
    public void LosingTheFirstClass_OpensTheFirstOfferAgain_WhileALaterClassIsHeld()
    {
        var scene = new Scene();
        scene.ReachFloor(6);
        scene.Take(First, "Ice");
        scene.Take(6, "Ice Subclass");

        scene.Context.ClassGrants.Remove(scene.Player, scene.IdOf("Ice"));

        Assert.AreEqual("2: Ice, Fire, Earth, Wind, Plain", scene.Offers());
        Assert.IsTrue(scene.Take(First, "Fire"));
        Assert.AreEqual("Ice Subclass, Fire", scene.Classes());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AClassFromAdminOrAnAchievement_ThatCompletesAnAutomaticRule_GivesItsClassAtOnce_AndLosingThatKeepsItLost(bool isFromAdmin)
    {
        var scene = new Scene();
        scene.ReachFloor(12);
        scene.Take(First, "Ice");
        scene.Take(6, "Fire");

        if (isFromAdmin)
        {
            var commands = new BlueprintAdminCommands(scene.Context.EntityFactory, scene.Context.Definitions, scene.Context.ClassGrants, scene.Context.ClassAdvancement, scene.Context.PlayerQuery);
            Assert.IsTrue(commands.Apply(scene.Player, scene.IdOf("Earth")));
        }
        else
        {
            var achievementId = Guid.NewGuid();
            scene.Components.GetMultiPool<UnclaimedAchievementClassComponent>().Add(scene.Player, new UnclaimedAchievementClassComponent(achievementId, scene.IdOf("Earth")));
            scene.Context.EventBus.Publish(new AchievementNotificationDismissedEvent(achievementId));
        }

        Assert.AreEqual("Ice, Fire, Earth, Wind", scene.Classes());

        scene.Context.ClassGrants.Remove(scene.Player, scene.IdOf("Wind"));
        Assert.AreEqual("Ice, Fire, Earth", scene.Classes());
    }

    private static BlueprintDefinition Bonus(string name, StatModifierTarget target = StatModifierTarget.HealthRegen) => new(Guid.NewGuid(), name)
    {
        ClassFeature = new ClassFeatureFacet(),
        StatModifiers = [new(target, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, 0.5f)],
    };

    [TestMethod]
    public void AClassForEachFloor_IsOfferedAnewOnEachFloor_AndLapsesWithIt()
    {
        var scene = new Scene();
        scene.TakeActress(featureKeepChance: 0f);
        Assert.AreEqual("", scene.Offers());

        scene.ReachFloor(3);
        Assert.AreEqual("3: Ice, Fire, Earth, Wind, Plain", scene.Offers(), "Never the class itself.");
        scene.ReachFloor(4);
        Assert.AreEqual("4: Ice, Fire, Earth, Wind, Plain", scene.Offers(), "Floor 3's lapsed.");
        Assert.IsTrue(scene.Take(4, "Ice"));
        Assert.AreEqual("", scene.Offers());
        Assert.AreEqual("Actress, Ice", scene.Classes());

        scene.ReachFloor(6);
        Assert.AreEqual("Actress", scene.Classes());
        Assert.AreEqual("6: Ice, Fire, Earth, Wind, Plain", scene.Offers(), "One lost can be chosen again, and there is no subclass.");
    }

    [TestMethod]
    public void AFloorsEnd_WithNothingKept_LeavesThePlayerAsBeforeTheClass()
    {
        var scene = new Scene();
        scene.TakeActress(featureKeepChance: 0f);
        scene.RegisterFeatured("Kit", Bonus("Quick Healing"), Bonus("Thick Hide", StatModifierTarget.IncomingDamage));
        scene.ReachFloor(3);
        var before = scene.ComponentsOfPlayer();
        scene.Take(3, "Kit");
        Assert.HasCount(2, scene.Modifiers());

        scene.ReachFloor(4);

        CollectionAssert.AreEquivalent(before.ToArray(), scene.ComponentsOfPlayer().ToArray());
        CollectionAssert.AreEqual(new[] { "Kit has ended | Kept for good: nothing\nLost: Quick Healing, Thick Hide" }, scene.Notifications());
    }

    [TestMethod]
    public void AKeptFeature_StaysInPlace_CreditedAsKept_WithoutTheClass()
    {
        var scene = new Scene();
        scene.TakeActress(featureKeepChance: 1f);
        var stance = new ActionDefinition(Guid.NewGuid(), "Stance", null, "?", Color.White, [],
            Effects: [new Effect([new ImmunityGrant(BuiltInImmunityIds.Fire)])],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Self, MaximumRange: 0), new ActionTiming(ActionTimingCategory.FreeCast)),
            Toggle: ToggleSpec.HoldsEffectsOnly);
        scene.RegisterFeatured("Kit",
            Bonus("Thick Hide", StatModifierTarget.IncomingDamage),
            new BlueprintDefinition(Guid.NewGuid(), "Stance Training") { ClassFeature = new ClassFeatureFacet(), Actions = [new ActionGrant(stance.Id, stance)] });
        scene.ReachFloor(3);
        scene.Take(3, "Kit");
        scene.Context.Toggles.TurnOn(scene.Player, ActivatableReference.Action(stance.Id), stance, now: 0);

        scene.ReachFloor(4);

        Assert.AreEqual("Actress", scene.Classes());
        Assert.AreEqual(1, scene.Components.GetMultiPool<ActiveToggleComponent>().CountForEntity(scene.Player), "The toggle never went off.");
        var hide = scene.Modifiers().Single(static modifier => modifier.Target == StatModifierTarget.IncomingDamage);
        Assert.AreEqual(new SourceCause(SourceCauseKind.Class, "Kit (kept)"), hide.Source.Cause);
        CollectionAssert.AreEqual(new[] { "Kit has ended | Kept for good: Thick Hide, Stance Training\nLost: nothing" }, scene.Notifications());
    }

    [TestMethod]
    public void KeptFeatures_AddUpOverFloors_AndAreNeitherDoubledNorRolledAgain()
    {
        var scene = new Scene();
        scene.TakeActress(featureKeepChance: 1f);
        scene.RegisterFeatured("Kit", Bonus("Quick Healing"));
        scene.RegisterFeatured("Other Kit", Bonus("Thick Hide", StatModifierTarget.IncomingDamage));
        foreach (var (floor, name) in new[] { (3, "Kit"), (4, "Other Kit"), (5, "Kit") })
        {
            scene.ReachFloor(floor);
            Assert.IsTrue(scene.Take(floor, name));
        }

        Assert.HasCount(2, scene.Modifiers());
        scene.Notifications();
        scene.ReachFloor(6);

        Assert.HasCount(2, scene.Modifiers());
        Assert.AreEqual("Actress", scene.Classes());
        CollectionAssert.AreEqual(new[] { "Kit has ended | Kept for good: nothing\nLost: nothing" }, scene.Notifications());
    }

    [TestMethod]
    public void AFeatureAnotherHeldClassBrings_IsNotRolled_AndStaysWithThatClass()
    {
        var scene = new Scene();
        scene.TakeActress(featureKeepChance: 1f);
        var shared = Bonus("Quick Healing");
        scene.RegisterFeatured("Kit", shared);
        scene.RegisterFeatured("Other Kit", shared);
        scene.Context.ClassGrants.Grant(scene.Player, scene.IdOf("Other Kit"), ClassGrantKind.Achievement);
        scene.ReachFloor(3);
        scene.Take(3, "Kit");
        scene.ReachFloor(4);

        Assert.HasCount(1, scene.Modifiers());
        scene.Context.ClassGrants.Remove(scene.Player, scene.IdOf("Other Kit"));

        Assert.IsEmpty(scene.Modifiers(), "It was never kept.");
    }

    [TestMethod]
    public void AClassMadePermanentDuringItsFloor_Stays_AndTheFloorsOfferStaysTaken()
    {
        var scene = new Scene();
        scene.TakeActress(featureKeepChance: 0f);
        scene.ReachFloor(3);
        scene.Take(3, "Ice");

        scene.Context.ClassGrants.Grant(scene.Player, scene.IdOf("Ice"), ClassGrantKind.Achievement);

        Assert.AreEqual("", scene.Offers());
        scene.ReachFloor(4);
        Assert.AreEqual("Actress, Ice", scene.Classes());
        Assert.AreEqual("4: Fire, Earth, Wind, Plain", scene.Offers());
        Assert.IsEmpty(scene.Notifications());
    }

    [TestMethod]
    public void ACombinationWithAClassForOneFloor_GoesWithIt_AndIsNeverKept()
    {
        var scene = new Scene();
        scene.TakeActress(featureKeepChance: 1f);
        var definitions = scene.Context.Definitions;
        definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Duo")
        {
            ClassCombination = new ClassCombinationFacet([definitions.Get(scene.IdOf("Actress")).Id, definitions.Get(scene.IdOf("Ice")).Id]),
            StatModifiers = Bonus("Any").StatModifiers,
        });
        scene.ReachFloor(3);
        scene.Take(3, "Ice");
        Assert.HasCount(1, scene.Modifiers());

        scene.ReachFloor(4);

        Assert.IsEmpty(scene.Modifiers());
    }

    [TestMethod]
    public void EachFeature_RollsOnItsOwn_TheSameWayForTheSameSeed()
    {
        var notification = EndAClassOfManyFeatures();

        Assert.DoesNotContain("nothing", notification);
        Assert.AreEqual(notification, EndAClassOfManyFeatures());

        static string EndAClassOfManyFeatures()
        {
            var scene = new Scene();
            scene.TakeActress(featureKeepChance: 0.5f);
            scene.RegisterFeatured("Kit", [.. Enumerable.Range(1, 40).Select(static number => Bonus($"Feature {number}"))]);
            scene.ReachFloor(3);
            scene.Take(3, "Kit");
            scene.ReachFloor(4);
            return Assert.ContainsSingle(scene.Notifications());
        }
    }

    [TestMethod]
    public void ARuleThatCantApply_FailsToResolve()
    {
        var other = new BlueprintDefinition(Guid.NewGuid(), "Other") { Class = new ClassFacet() };
        (ClassFacet Facet, string Problem)[] refused =
        [
            (new ClassFacet { Subclasses = [Guid.NewGuid()] }, "not a registered class"),
            (new ClassFacet { Advancement = [new(6) { Group = [Guid.NewGuid()] }] }, "not a registered class"),
            (new ClassFacet { Advancement = [new(First) { OffersSubclasses = true }] }, "must be after floor 2"),
            (new ClassFacet { Advancement = [new(6)] }, "offers nothing"),
            (new ClassFacet { Advancement = [new(6) { OffersSubclasses = true, FeatureKeepChance = 0.5f }] }, "never lost"),
            (new ClassFacet { Advancement = [new(6) { OffersSubclasses = true, IsForEachFloor = true, FeatureKeepChance = 1.5f }] }, "outside 0 to 1"),
            (new ClassFacet { Advancement = [new(3) { OffersStartingClasses = true, IsForEachFloor = true }, new(6) { OffersSubclasses = true }] }, "comes after one for every floor from 3"),
            (new ClassFacet { Advancement = [new(6) { Group = [other.Id], RequiredGroupHeld = 2 }] }, "needs 2 of a group of 1"),
            (new ClassFacet { Advancement = [new(6) { OffersSubclasses = true }, new(6) { Group = [other.Id] }] }, "not the only one for that floor"),
        ];

        foreach (var (facet, problem) in refused)
        {
            var registry = new BlueprintRegistry();
            registry.Register(other);
            registry.Register(new BlueprintDefinition(Guid.NewGuid(), "Broken") { Class = facet });

            var failure = Assert.ThrowsExactly<InvalidOperationException>(registry.ResolveAll);

            Assert.Contains("'Broken'", failure.Message);
            Assert.Contains(problem, failure.Message);
        }
    }
}
