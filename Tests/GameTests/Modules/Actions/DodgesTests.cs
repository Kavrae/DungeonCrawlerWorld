using Engine.Math;
using Engine.Tiles;
using Game.Content;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

/// <summary>A dodge is what holds a DodgeActivation, whatever its Guid, and it steps one tile.</summary>
[TestClass]
public sealed class DodgesTests
{
    private static ActionDefinition LongStep(int range) =>
        TestContent.Action(BuiltInActionIds.Dodge) with
        {
            Id = Guid.NewGuid(),
            Name = "Long Step",
            Activator = new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: range, Modes: TargetingModes.GroundOnly), new ActionTiming(ActionTimingCategory.FreeCast)),
        };

    [TestMethod]
    public void Dodge_AndAnotherActionHoldingADodgeActivation_AreDodges_AndAnAttackIsNot()
    {
        Assert.IsTrue(Dodges.IsDodge(TestContent.Action(BuiltInActionIds.Dodge)));
        Assert.IsTrue(Dodges.IsDodge(LongStep(range: 1)));
        Assert.IsFalse(Dodges.IsDodge(TestContent.Action(BuiltInActionIds.QuickAttack)));
        Assert.IsFalse(Dodges.IsDodge(TestActivatables.Action() with { Effects = [Effect.None] }));
    }

    [TestMethod]
    public void ADodgeSteppingFartherThanOneTile_FailsItsChecks_AndOneSteppingOneTileDoesNot()
    {
        var context = BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 1))).Context;
        var checks = new ContentChecks(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities);

        Assert.IsTrue(checks.ProblemsOf(LongStep(range: 2)).Any(problem => problem.Contains("a dodge steps 1 tile", StringComparison.Ordinal)));
        Assert.IsFalse(checks.ProblemsOf(LongStep(range: 1)).Any(problem => problem.Contains("dodge", StringComparison.Ordinal)));
        Assert.IsEmpty(checks.ProblemsOf(TestContent.Action(BuiltInActionIds.Dodge)));
    }

    [TestMethod]
    [DataRow(0, 1, -1, 1, 1, 1)]
    [DataRow(1, 1, 0, 1, 1, 0)]
    [DataRow(1, 0, 1, 1, 1, -1)]
    [DataRow(1, -1, 1, 0, 0, -1)]
    [DataRow(0, -1, 1, -1, -1, -1)]
    [DataRow(-1, -1, 0, -1, -1, 0)]
    [DataRow(-1, 0, -1, -1, -1, 1)]
    [DataRow(-1, 1, -1, 0, 0, 1)]
    public void ABlockedDodge_TriesTheDirectionEitherSideOfItsOwn_TheAskedSideFirst_AndNoOther(int x, int y, int clockwiseX, int clockwiseY, int counterClockwiseX, int counterClockwiseY)
    {
        var direction = new Vector3Int(x, y, 0);
        var clockwise = new Vector3Int(clockwiseX, clockwiseY, 0);
        var counterClockwise = new Vector3Int(counterClockwiseX, counterClockwiseY, 0);

        CollectionAssert.AreEqual(new[] { direction, clockwise, counterClockwise }, DirectionsTriedWithAllBlocked(direction, triesClockwiseFirst: true));
        CollectionAssert.AreEqual(new[] { direction, counterClockwise, clockwise }, DirectionsTriedWithAllBlocked(direction, triesClockwiseFirst: false));
    }

    [TestMethod]
    public void AnOpenDodge_NeverTurns()
    {
        var south = new Vector3Int(0, 1, 0);

        Assert.IsTrue(Dodges.TryChooseStep(south, triesClockwiseFirst: true, static _ => true, static _ => true, out var step));
        Assert.AreEqual(south, step);
    }

    [TestMethod]
    [DataRow(true, true, false, false, 1)]
    [DataRow(false, true, false, false, 1)]
    [DataRow(false, false, true, false, -1)]
    [DataRow(true, false, true, false, -1)]
    [DataRow(true, true, true, false, -1)]
    [DataRow(false, true, true, false, 1)]
    [DataRow(true, true, false, true, -1)]
    public void ATurnedDodge_TakesTheSafeSide_ElseTheAskedOne_AndAHazardousSideWhenItIsTheOnlyOneOpen(bool triesClockwiseFirst, bool isWestHazardous, bool isEastHazardous, bool isEastBlocked, int expectedX)
    {
        var south = new Vector3Int(0, 1, 0);

        Assert.IsTrue(Dodges.TryChooseStep(
            south,
            triesClockwiseFirst,
            step => step != south && !(isEastBlocked && step.X == 1),
            step => step.X == 1 ? isEastHazardous : isWestHazardous,
            out var chosen));
        Assert.AreEqual(new Vector3Int(expectedX, 1, 0), chosen);
    }

    [TestMethod]
    public void AStepEntersHazardousTerrain_ForAnyFloorAPathAvoids_UnderAnyTileItNewlyCovers()
    {
        var world = TestWorlds.Create(new Map(new Vector3Int(20, 20, 1)));
        var layer = Map.TerrainLayerFor(0)!.Value;
        var avoided = world.Terrain.Register(TestTerrain.Define("test:spikes", "Spikes") with { PathCost = 1.5f });
        var sought = world.Terrain.Register(TestTerrain.Define("test:moss", "Moss") with { PathCost = 0.5f });
        world.SetTerrain(8, 7, layer, new Game.Terrain.TerrainCell(avoided));
        world.SetTerrain(4, 5, layer, new Game.Terrain.TerrainCell(sought));
        var east = new Vector3Int(1, 0, 0);
        var west = new Vector3Int(-1, 0, 0);

        Assert.IsTrue(Dodges.EntersHazardousTerrain(world, new Vector3Int(5, 5, 0), new Vector2Byte(3, 3), east));
        Assert.IsFalse(Dodges.EntersHazardousTerrain(world, new Vector3Int(5, 5, 0), new Vector2Byte(3, 3), west));
        Assert.IsFalse(Dodges.EntersHazardousTerrain(world, new Vector3Int(6, 5, 0), new Vector2Byte(3, 3), east), "Already standing on it.");
        Assert.IsFalse(Dodges.EntersHazardousTerrain(world, new Vector3Int(5, 5, 0), new Vector2Byte(1, 1), east));
    }

    private static List<Vector3Int> DirectionsTriedWithAllBlocked(Vector3Int direction, bool triesClockwiseFirst)
    {
        var tried = new List<Vector3Int>();
        Assert.IsFalse(Dodges.TryChooseStep(direction, triesClockwiseFirst, candidate => { tried.Add(candidate); return false; }, static _ => false, out _));
        return tried;
    }
}
