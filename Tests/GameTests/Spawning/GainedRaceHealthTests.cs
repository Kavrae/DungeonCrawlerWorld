using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Blueprints.Classes;
using Game.Blueprints.Parts;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Burning.Components;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Spawning;
using Game.World;

namespace Tests.GameTests.Spawning;

/// <summary>What happens to the health of each body part when an entity that has already been hurt, or strengthened, gains a race.</summary>
[TestClass]
public sealed class GainedRaceHealthTests
{
    private const float Tolerance = 0.001f;

    private static GameSession Build() =>
        GameBootstrapper.Build(ValidatedMods.None, new Map(new MapBounds(0, 0, 32, 32, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);

    private static int Spawn(GameSession session, params Guid[] includes)
    {
        var blueprintId = session.Catalogs.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Test creature")
        {
            Includes = includes,
            Appearance = new AppearanceFacet { Name = "Test creature" },
        });
        return session.Internals.Factory.Spawn(SpawnRequest.At(blueprintId, new Vector3Int(5, 5, (int)MapLayer.Ground)));
    }

    private static void Apply(GameSession session, int entityId, Guid blueprintId) =>
        session.Internals.Factory.Apply(entityId, session.Catalogs.Definitions.GetId(blueprintId));

    private static List<BodyPartView> PartsOf(GameSession session, int entityId)
    {
        var parts = new List<BodyPartView>();
        foreach (var part in session.Views.EntityBodyParts.Parts(entityId))
        {
            parts.Add(part);
        }

        return parts;
    }

    private static BodyPartView Part(GameSession session, int entityId, string name) => PartsOf(session, entityId).Single(part => part.Name == name);

    private static float ModifiedMaximum(GameSession session, int entityId, BodyPartView part) =>
        session.Views.StatModifierView.GetEffectiveValue(entityId, StatModifierTarget.MaximumHealth, part.BaseMaximumHealth);

    private static void Hurt(GameSession session, int entityId, string name, float amount)
    {
        var part = Part(session, entityId, name);
        session.Views.EntityBodyParts.Damage(entityId, part.PartId, amount, session.EcsContext.ComponentManager.GetMultiPool<Game.Modules.StatModifiers.Components.StatModifierComponent>(), now: 10, lockoutFrames: 500, out _);
    }

    [TestMethod]
    public void AHurtGoblinThatGainsHuman_KeepsEachPartsMissingHealth()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id);
        Hurt(session, entityId, "Torso", 30);
        Hurt(session, entityId, "Left Leg", 5);

        Apply(session, entityId, Human.Id);

        Assert.HasCount(11, PartsOf(session, entityId));
        foreach (var part in PartsOf(session, entityId))
        {
            var missing = part.Name switch { "Torso" => 30f, "Left Leg" => 5f, _ => 0f };
            Assert.AreEqual(part.BaseMaximumHealth - missing, part.CurrentHealth, Tolerance, part.Name);
            Assert.IsFalse(part.IsDisabled, part.Name);
        }

        var bodyParts = session.Views.EntityBodyParts;
        bodyParts.TryGet(entityId, BodyPartSelection.PickTopmost(bodyParts, entityId), out var topmost);
        bodyParts.TryGet(entityId, BodyPartSelection.PickBottommost(bodyParts, entityId), out var bottommost);
        Assert.AreEqual("Head", topmost.Name);
        Assert.AreEqual(BodyPartType.Foot, bottommost.Type);
    }

    [TestMethod]
    public void AHurtGoblinThatGainsRat_HasItsNewPartsAtFullHealth()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id);
        Hurt(session, entityId, "Head", 1);

        Apply(session, entityId, Rat.Id);

        var added = PartsOf(session, entityId).Skip(11).ToList();
        CollectionAssert.AreEqual(new[] { "Back Left Leg", "Back Right Leg", "Back Left Foot", "Back Right Foot" }, added.Select(part => part.Name).ToArray());
        CollectionAssert.AreEqual(new float[] { 4, 4, 1, 1 }, added.Select(part => part.CurrentHealth).ToArray());
        Assert.IsFalse(added.Any(part => part.IsDisabled || part.RegenLockedUntilFrame != 0));
    }

    [TestMethod]
    public void APartHurtByMoreThanItsNewMaximum_StopsAtOne()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id);
        Hurt(session, entityId, "Head", 80);

        Apply(session, entityId, Rat.Id);

        Assert.AreEqual(1f, Part(session, entityId, "Head").CurrentHealth, "10 of 90 becomes a maximum of 50.");
    }

    [TestMethod]
    public void APartWhoseMaximumRises_StaysAsManyShortOfIt()
    {
        var session = Build();
        var entityId = Spawn(session, Rat.Id);
        Hurt(session, entityId, "Torso", 15);

        Apply(session, entityId, Goblin.Id);

        var torso = Part(session, entityId, "Torso");
        Assert.AreEqual(60f, torso.BaseMaximumHealth);
        Assert.AreEqual(45f, torso.CurrentHealth, Tolerance);
    }

    [TestMethod]
    public void ADisabledPart_StaysDisabledAtZero_WithItsRegenLockout()
    {
        var session = Build();
        var entityId = Spawn(session, Rat.Id);
        Hurt(session, entityId, "Front Left Leg", 100);
        var before = Part(session, entityId, "Front Left Leg");
        Assert.IsTrue(before.IsDisabled);

        Apply(session, entityId, Goblin.Id);

        var after = Part(session, entityId, "Front Left Leg");
        Assert.IsTrue(after.IsDisabled);
        Assert.AreEqual(0f, after.CurrentHealth);
        Assert.AreEqual(before.RegenLockedUntilFrame, after.RegenLockedUntilFrame);
        Assert.AreNotEqual(0u, after.RegenLockedUntilFrame);
    }

    [TestMethod]
    public void ABurningPart_IsStillTheOneBurning()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id);
        var burning = Part(session, entityId, "Right Foot");
        var timers = session.EcsContext.ComponentManager.GetMultiPool<BodyPartBurningTimerComponent>();
        timers.Add(entityId, new BodyPartBurningTimerComponent((byte)burning.PartId, stackCount: 3, nextTickFrame: 60, ActionSource.Admin));

        Apply(session, entityId, Rat.Id);

        var timer = timers.GetReadonlyByDenseIndex(timers.GetFirstDenseIndex(entityId));
        Assert.AreEqual(1, timers.CountForEntity(entityId));
        Assert.IsTrue(session.Views.EntityBodyParts.TryGet(entityId, timer.PartId, out var stillBurning));
        Assert.AreEqual("Right Foot", stillBurning.Name);
    }

    [TestMethod]
    public void ABoss_HasTheChangeAndItsNewPartsDoubled()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id, Boss.Id);
        Hurt(session, entityId, "Torso", 30);

        Apply(session, entityId, Rat.Id);

        Assert.AreEqual(2 * 60f - 30f, Part(session, entityId, "Torso").CurrentHealth, Tolerance);
        Assert.AreEqual(2 * 50f, Part(session, entityId, "Head").CurrentHealth, Tolerance);
        Assert.AreEqual(2 * 4f, Part(session, entityId, "Back Left Leg").CurrentHealth, Tolerance);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "As the player is: the Tank before the second race")]
    [DataRow(false, DisplayName = "The Tank after both races")]
    public void AnUnhurtTankOfTwoRaces_IsBornAtFullHealth_WhateverTheOrder(bool isTankFirst)
    {
        var session = Build();

        var entityId = isTankFirst ? Spawn(session, Human.Id, Tank.Id, Rat.Id) : Spawn(session, Human.Id, Rat.Id, Tank.Id);

        Assert.HasCount(15, PartsOf(session, entityId));
        foreach (var part in PartsOf(session, entityId))
        {
            Assert.AreEqual(1.1f * part.BaseMaximumHealth, part.CurrentHealth, Tolerance, part.Name);
        }
    }

    [TestMethod]
    public void ACorpse_GainsNoHealth()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id);
        Hurt(session, entityId, "Torso", 1000);
        Hurt(session, entityId, "Left Arm", 5);
        session.EcsContext.ComponentManager.GetPackedPool<DeadComponent>().Add(entityId, new DeadComponent(ActionSource.Admin, DiedAtFrame: 0));

        Apply(session, entityId, Human.Id);
        Apply(session, entityId, Rat.Id);

        Assert.AreEqual(0f, Part(session, entityId, "Torso").CurrentHealth);
        Assert.AreEqual(10f, Part(session, entityId, "Left Arm").CurrentHealth, "Its maximum rose from 15 to 17.5; its health didn't.");
        Assert.AreEqual(65f, Part(session, entityId, "Head").CurrentHealth, "Lowered to the smaller maximum.");
    }

    [TestMethod]
    public void ACorpsesNewParts_AreDestroyedOnes()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id);
        session.EcsContext.ComponentManager.GetPackedPool<DeadComponent>().Add(entityId, new DeadComponent(ActionSource.Admin, DiedAtFrame: 0));

        Apply(session, entityId, Rat.Id);

        Assert.IsTrue(PartsOf(session, entityId).Skip(11).All(part => part.CurrentHealth == 0f && part.IsDisabled));
    }

    [TestMethod]
    public void AThirdRace_IsDropped_AndChangesNoHealth()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id, Human.Id);
        Hurt(session, entityId, "Torso", 30);
        var before = PartsOf(session, entityId);

        Apply(session, entityId, Rat.Id);

        CollectionAssert.AreEqual(before, PartsOf(session, entityId));
    }

    [TestMethod]
    public void AnUnhurtCreatureThatGainsARace_StillHoldsNoBodyPartState()
    {
        var session = Build();
        var entityId = Spawn(session, Goblin.Id);

        Apply(session, entityId, Rat.Id);

        Assert.IsFalse(session.EcsContext.ComponentManager.GetPackedPool<BodyPartStateComponent>().Has(entityId));
    }
}
