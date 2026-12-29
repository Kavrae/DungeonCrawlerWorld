using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Modules.ProcessingTier.Systems;
using Game.Views;
using Game.World;

namespace Tests.GameTests.Views;

[TestClass]
public sealed class ProcessingTierViewTests
{
    private const int PlayerEntityId = 1;

    private readonly DirectComponentPool<TransformComponent> _transforms = new(10, static (ref existing, incoming) => existing = incoming);
    private readonly Game.World.World _world = TestWorlds.Create(new Map(new Vector3Int(400, 400, 3)));
    private readonly ProcessingTierResolver _resolver;
    private readonly ProcessingTierView _processingTierView;

    public ProcessingTierViewTests()
    {
        _resolver = new ProcessingTierResolver(new DirectComponentPool<ProcessingTierComponent>(10, static (ref existing, incoming) => existing = incoming), _transforms, new ProcessingTierEvents());
        _processingTierView = new ProcessingTierView(_resolver, _world);
    }

    [TestMethod]
    public void WithNoReference_ThereAreNoAreas()
    {
        Assert.IsNull(_processingTierView.ReferencePosition);
        Assert.IsNull(_processingTierView.LocalArea);
        Assert.IsNull(_processingTierView.LocalExitArea);
    }

    [TestMethod]
    [DataRow(200, 200)]
    [DataRow(-1000, 1030)]
    public void TheAreas_HoldExactlyTheTilesComputeTierCallsLocal(int referenceX, int referenceY)
    {
        var reference = new Vector3Int(referenceX, referenceY, 1);
        _resolver.SetReferencePosition(reference);

        AssertMatchesComputeTier(_processingTierView.LocalArea!.Value, reference, ProcessingTierLevel.Borough);
        AssertMatchesComputeTier(_processingTierView.LocalExitArea!.Value, reference, ProcessingTierLevel.Local);
    }

    [TestMethod]
    public void WhileThePlayerIsOffTheMap_TheAreasStayAroundTheirLastTile()
    {
        var lastPosition = new Vector3Int(210, 190, 1);
        var system = new ProcessingTierSystem(_transforms, _world, _world, new FrameEventBuffer<EntityMovedEvent>(), _resolver, new TestPlayerQuery(PlayerEntityId));
        _transforms.Add(PlayerEntityId, new TransformComponent(lastPosition, new Vector2Byte(1, 1)));
        system.Update(default, 0);
        var areaOnTheMap = _processingTierView.LocalArea;

        _transforms.Remove(PlayerEntityId);
        system.Update(default, 0);

        Assert.AreEqual(lastPosition, _processingTierView.ReferencePosition);
        Assert.IsNotNull(areaOnTheMap);
        Assert.AreEqual(areaOnTheMap, _processingTierView.LocalArea);
    }

    [TestMethod]
    public void ANeighborhoodsTier_FollowsTheWindowsCentre_NotThePlayersNeighborhood()
    {
        _resolver.SetWindowCenter(0, 0);
        _resolver.SetReferencePosition(new Vector3Int(Neighborhoods.SizeTiles + 10, 10, 1));

        Assert.AreEqual(ProcessingTierLevel.Neighborhood, _processingTierView.NeighborhoodStateOf(0, 0).Tier);
        Assert.AreEqual(ProcessingTierLevel.Borough, _processingTierView.NeighborhoodStateOf(1, 0).Tier);
        Assert.IsTrue(_processingTierView.NeighborhoodStateOf(0, 0).IsSimulated);
        Assert.IsFalse(_processingTierView.NeighborhoodStateOf(1, 0).IsSimulated);

        _resolver.ShiftWindowTo(1, 0);

        Assert.AreEqual(ProcessingTierLevel.Borough, _processingTierView.NeighborhoodStateOf(0, 0).Tier);
        Assert.AreEqual(ProcessingTierLevel.Neighborhood, _processingTierView.NeighborhoodStateOf(1, 0).Tier);
        Assert.AreEqual(ProcessingTierLevel.Beyond, _processingTierView.NeighborhoodStateOf(-1, 0).Tier);
    }

    [TestMethod]
    public void ANeighborhoodWithEntitiesWaitingToBeRetiered_IsChangingTier()
    {
        Assert.IsFalse(_processingTierView.NeighborhoodStateOf(2, 3).IsChangingTier);

        _resolver.Transitions.Enqueue(2, 3, 0, ProcessingTierTransitionBand.Thawing);

        Assert.IsTrue(_processingTierView.NeighborhoodStateOf(2, 3).IsChangingTier);
    }

    private static void AssertMatchesComputeTier(MapBounds area, Vector3Int reference, ProcessingTierLevel previousTier)
    {
        for (var y = area.MinY - 2; y < area.MaxY + 2; y++)
        {
            for (var x = area.MinX - 2; x < area.MaxX + 2; x++)
            {
                var isLocal = ProcessingTierResolver.ComputeTier(new Vector3Int(x, y, 0), reference, previousTier) == ProcessingTierLevel.Local;
                if (isLocal != area.Contains(x, y))
                {
                    Assert.Fail($"({x}, {y}) is Local: {isLocal}, but in the area: {!isLocal}.");
                }
            }
        }
    }
}
