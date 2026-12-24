using Game.Blueprints;
using Game.Blueprints.Races;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Tests.GameTests.Blueprints;

namespace Tests.GameTests.Modules.Health;

[TestClass]
public sealed class BodyPlanMergeTests
{
    private const float Tolerance = 0.001f;

    private static RaceFacet Race(params BodyPartTemplate[] parts) => new(parts);

    private static BodyPartTemplate Part(string name, BodyPartType type, float height = 0, float health = 10, bool isVital = false) =>
        new(name, type, height, health, isVital);

    private static RaceFacet RaceOf(BlueprintDefinition definition) => definition.Race!;

    private static BodyPartTemplate Named(BodyPartTemplate[] plan, string name) => plan.Single(part => part.Name == name);

    private static int CountOf(BodyPartTemplate[] plan, BodyPartType type) => plan.Count(part => part.Type == type);

    private static void AssertHealth(BodyPartTemplate[] plan, params (string Name, float Health)[] expected)
    {
        foreach (var (name, health) in expected)
        {
            Assert.AreEqual(health, Named(plan, name).BaseMaximumHealth, Tolerance, name);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void HumanAndGoblin_InEitherOrder_AreOneElevenPartBodyWithAveragedHealth(bool isHumanFirst)
    {
        var plan = isHumanFirst
            ? BodyPlanMerge.Merge(RaceOf(Human.Definition), RaceOf(Goblin.Definition))
            : BodyPlanMerge.Merge(RaceOf(Goblin.Definition), RaceOf(Human.Definition));

        CollectionAssert.AreEqual(Human.BodyParts.Select(part => part.Name).ToArray(), plan.Select(part => part.Name).ToArray());
        AssertHealth(plan, ("Head", 65), ("Torso", 82.5f), ("Internal", 52.5f), ("Left Arm", 17.5f), ("Right Arm", 17.5f), ("Left Hand", 5), ("Left Leg", 27.5f), ("Right Leg", 27.5f), ("Left Foot", 10));
        Assert.AreEqual(320f, plan.Sum(part => part.BaseMaximumHealth), Tolerance);
    }

    [TestMethod]
    public void HumanFirst_ARatsBodyStandsUpright_AndItsExtraLegsAreAdded()
    {
        var plan = BodyPlanMerge.Merge(RaceOf(Human.Definition), RaceOf(Rat.Definition));

        CollectionAssert.AreEqual(
            Human.BodyParts.Select(part => part.Name).Concat(["Back Left Leg", "Back Right Leg", "Back Left Foot", "Back Right Foot"]).ToArray(),
            plan.Select(part => part.Name).ToArray());
        CollectionAssert.AreEqual(new float[] { 5, 4, 4, 3, 3, 2, 2, 1, 1, 0, 0, 1, 1, 0, 0 }, plan.Select(part => part.VerticalPosition).ToArray());
        AssertHumanRatHealth(plan, "Left Leg", "Left Foot");
    }

    [TestMethod]
    public void RatFirst_AHumansBodyLiesFlat_AndItsArmsHangBetweenBodyAndLegs()
    {
        var plan = BodyPlanMerge.Merge(RaceOf(Rat.Definition), RaceOf(Human.Definition));

        CollectionAssert.AreEqual(
            Rat.BodyParts.Select(part => part.Name).Concat(["Left Arm", "Right Arm", "Left Hand", "Right Hand"]).ToArray(),
            plan.Select(part => part.Name).ToArray());
        CollectionAssert.AreEqual(Rat.BodyParts.Select(part => part.VerticalPosition).ToArray(), plan.Take(Rat.BodyParts.Length).Select(part => part.VerticalPosition).ToArray());
        Assert.AreEqual(5f / 3f, Named(plan, "Left Arm").VerticalPosition, Tolerance);
        Assert.AreEqual(4f / 3f, Named(plan, "Right Hand").VerticalPosition, Tolerance);
        AssertHumanRatHealth(plan, "Front Left Leg", "Front Left Foot");
    }

    private static void AssertHumanRatHealth(BodyPartTemplate[] plan, string matchedLeg, string matchedFoot)
    {
        AssertHealth(plan, ("Head", 25), ("Torso", 42.5f), ("Internal", 12.5f), ("Left Arm", 20), ("Left Hand", 5), (matchedLeg, 17), (matchedFoot, 5.5f), ("Back Left Leg", 4), ("Back Left Foot", 1));
        Assert.AreEqual(185f, plan.Sum(part => part.BaseMaximumHealth), Tolerance);
    }

    [TestMethod]
    public void TwoArmsAndFourArmsWithWings_MakeFourArmsAndTheWings()
    {
        var twoArmed = Race(Part("Torso", BodyPartType.Torso, 4), Part("Left Arm", BodyPartType.Arm, 3), Part("Right Arm", BodyPartType.Arm, 3));
        var fourArmed = Race(
            Part("Torso", BodyPartType.Torso, 4),
            Part("Upper Left Arm", BodyPartType.Arm, 3), Part("Upper Right Arm", BodyPartType.Arm, 3),
            Part("Lower Left Arm", BodyPartType.Arm, 3), Part("Lower Right Arm", BodyPartType.Arm, 3),
            Part("Left Wing", BodyPartType.Wing, 4), Part("Right Wing", BodyPartType.Wing, 4));

        foreach (var plan in new[] { BodyPlanMerge.Merge(twoArmed, fourArmed), BodyPlanMerge.Merge(fourArmed, twoArmed) })
        {
            Assert.HasCount(7, plan);
            Assert.AreEqual(4, CountOf(plan, BodyPartType.Arm));
            Assert.AreEqual(2, CountOf(plan, BodyPartType.Wing));
            Assert.AreEqual(1, CountOf(plan, BodyPartType.Torso));
        }
    }

    [TestMethod]
    public void PartsOfOneType_MatchByNameBeforeOrder()
    {
        var first = Race(Part("Left Arm", BodyPartType.Arm, health: 10), Part("Right Arm", BodyPartType.Arm, health: 20));
        var second = Race(Part("Tentacle", BodyPartType.Arm, health: 100), Part("Left Arm", BodyPartType.Arm, health: 30));

        var plan = BodyPlanMerge.Merge(first, second);

        Assert.HasCount(2, plan);
        AssertHealth(plan, ("Left Arm", 20), ("Right Arm", 60));
    }

    [TestMethod]
    public void PartsWithOneNameButDifferentTypes_NeverMatch()
    {
        var plan = BodyPlanMerge.Merge(Race(Part("Stump", BodyPartType.Arm)), Race(Part("Stump", BodyPartType.Leg)));

        CollectionAssert.AreEqual(new[] { BodyPartType.Arm, BodyPartType.Leg }, plan.Select(part => part.Type).ToArray());
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void AMatchedPart_IsVitalWhenEitherRaceSaysSo(bool isVitalOnFirst, bool isVitalOnSecond)
    {
        var plan = BodyPlanMerge.Merge(
            Race(Part("Head", BodyPartType.Head, isVital: isVitalOnFirst)),
            Race(Part("Head", BodyPartType.Head, isVital: isVitalOnSecond)));

        Assert.IsTrue(plan.Single().IsVital);
    }

    [TestMethod]
    [DataRow(9f, 7f, DisplayName = "Above the highest shared part: as far above it")]
    [DataRow(1f, 1f, DisplayName = "Below the lowest shared part: as far below it")]
    [DataRow(4f, 3f, DisplayName = "Halfway between two shared parts: halfway between them")]
    [DataRow(6f, 4f, DisplayName = "Level with a shared part: level with it")]
    public void AnAddedPart_IsPlacedByTheSharedPartsAroundIt(float heightOnItsRace, float expectedHeight)
    {
        var first = Race(Part("Torso", BodyPartType.Torso, 4), Part("Foot", BodyPartType.Foot, 2));
        var second = Race(Part("Torso", BodyPartType.Torso, 6), Part("Foot", BodyPartType.Foot, 2), Part("Wing", BodyPartType.Wing, heightOnItsRace));

        var plan = BodyPlanMerge.Merge(first, second);

        Assert.AreEqual(expectedHeight, Named(plan, "Wing").VerticalPosition, Tolerance);
    }

    [TestMethod]
    public void AnAddedPart_LevelWithSeveralSharedParts_TakesTheLowestOfThem()
    {
        var upright = Race(Part("Head", BodyPartType.Head, 5), Part("Torso", BodyPartType.Torso, 4));
        var flat = Race(Part("Head", BodyPartType.Head, 2), Part("Torso", BodyPartType.Torso, 2), Part("Wing", BodyPartType.Wing, 2));

        Assert.AreEqual(4f, Named(BodyPlanMerge.Merge(upright, flat), "Wing").VerticalPosition);
    }

    [TestMethod]
    public void WithNoSharedParts_TheTwoBodiesAreLinedUpEndToEnd()
    {
        var first = Race(Part("Torso", BodyPartType.Torso, 10), Part("Foot", BodyPartType.Foot, 6));
        var second = Race(Part("Head", BodyPartType.Head, 2), Part("Wing", BodyPartType.Wing, 1), Part("Leg", BodyPartType.Leg, 0));

        var plan = BodyPlanMerge.Merge(first, second);

        CollectionAssert.AreEqual(new float[] { 10, 6, 10, 8, 6 }, plan.Select(part => part.VerticalPosition).ToArray());
    }

    [TestMethod]
    public void EveryRaceCountsEqually_WhateverTheOrder()
    {
        var light = Race(Part("Torso", BodyPartType.Torso, health: 10));
        var middling = Race(Part("Torso", BodyPartType.Torso, health: 20));
        var heavy = Race(Part("Torso", BodyPartType.Torso, health: 60));

        Assert.AreEqual(30f, BodyPlanMerge.Merge(light, middling, heavy).Single().BaseMaximumHealth, Tolerance);
        Assert.AreEqual(30f, BodyPlanMerge.Merge(heavy, middling, light).Single().BaseMaximumHealth, Tolerance);
    }

    [TestMethod]
    public void TwoLargestRacesWithNothingInCommon_StillFitOneEntity()
    {
        var heads = Race([.. Enumerable.Range(0, RaceFacet.MaximumBodyParts).Select(index => Part($"Head {index}", BodyPartType.Head))]);
        var wings = Race([.. Enumerable.Range(0, RaceFacet.MaximumBodyParts).Select(index => Part($"Wing {index}", BodyPartType.Wing))]);

        Assert.HasCount(BodyPartStateComponent.MaximumParts, BodyPlanMerge.Merge(heads, wings));
    }

    [TestMethod]
    public void EveryPairOfBuiltInRaces_HasAHeadOnTopAndAFootAtTheBottom()
    {
        var definitions = BlueprintTestContext.Definitions;
        var raceIds = Enumerable.Range(1, definitions.Count).Select(id => (ushort)id).Where(id => definitions.Races.TryGet(id, out _)).ToList();

        Assert.Contains(definitions.GetId(Rat.Id), raceIds);
        foreach (var first in raceIds)
        {
            foreach (var second in raceIds.Where(second => second != first))
            {
                var pair = $"{definitions.Get(first).Name} + {definitions.Get(second).Name}";
                var plan = definitions.BodyPlanOf(first, second);
                Assert.IsLessThanOrEqualTo(BodyPartStateComponent.MaximumParts, plan.Length, pair);
                if (plan.Length > 0)
                {
                    Assert.AreEqual(BodyPartType.Head, plan.MaxBy(part => part.VerticalPosition).Type, pair);
                    Assert.AreEqual(BodyPartType.Foot, plan.MinBy(part => part.VerticalPosition).Type, pair);
                }
            }
        }
    }

    [TestMethod]
    public void BodyPlanOf_OneRace_IsItsOwnPlan_AndAPairsIsMergedOnce()
    {
        var definitions = BlueprintTestContext.Definitions;
        var human = definitions.GetId(Human.Id);
        var rat = definitions.GetId(Rat.Id);

        Assert.AreSame(Human.BodyParts, definitions.BodyPlanOf(human, BlueprintRegistry.None));
        Assert.IsEmpty(definitions.BodyPlanOf(BlueprintRegistry.None, BlueprintRegistry.None));
        Assert.AreSame(definitions.BodyPlanOf(human, rat), definitions.BodyPlanOf(human, rat));
        Assert.AreNotSame(definitions.BodyPlanOf(human, rat), definitions.BodyPlanOf(rat, human));
    }

    [TestMethod]
    public void ReplacingARace_ReplacesTheBodiesMergedFromIt()
    {
        var definitions = new BlueprintRegistry();
        var human = definitions.Register(Human.Definition);
        var rat = definitions.Register(Rat.Definition);
        Assert.HasCount(15, definitions.BodyPlanOf(human, rat));

        definitions.Register(Rat.Definition with { Race = Race(Part("Head", BodyPartType.Head, health: 60)) });

        var plan = definitions.BodyPlanOf(human, rat);
        Assert.HasCount(11, plan);
        AssertHealth(plan, ("Head", 50));
    }

    [TestMethod]
    public void ARaceWithBothKindsOfHealth_IsRefusedByName()
    {
        var definitions = new BlueprintRegistry();
        definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Muddle")
        {
            Race = Race(Part("Head", BodyPartType.Head)) with { SimpleMaximumHealth = 10 },
        });

        var error = Assert.ThrowsExactly<InvalidOperationException>(definitions.ResolveAll);
        StringAssert.Contains(error.Message, "Muddle");
    }

    [TestMethod]
    public void ARaceWithoutBodyParts_CountsAsOneRaceAmongAllOfThem()
    {
        var plan = BodyPlanMerge.Merge(Race(Part("Head", BodyPartType.Head, health: 100)), Race(Part("Head", BodyPartType.Head, health: 200)), new RaceFacet { SimpleMaximumHealth = 30 });

        AssertHealth(plan, ("Head", 110));
        Assert.IsEmpty(BodyPlanMerge.Merge(new RaceFacet { SimpleMaximumHealth = 30 }));
    }

    [TestMethod]
    public void ARaceWithTooManyParts_IsRefusedByName()
    {
        var definitions = new BlueprintRegistry();
        definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Centipede")
        {
            Race = Race([.. Enumerable.Range(0, RaceFacet.MaximumBodyParts + 1).Select(index => Part($"Leg {index}", BodyPartType.Leg))]),
        });

        var error = Assert.ThrowsExactly<InvalidOperationException>(definitions.ResolveAll);

        StringAssert.Contains(error.Message, "Centipede");
        StringAssert.Contains(error.Message, "17");
    }
}
