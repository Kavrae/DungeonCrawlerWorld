using Engine.ECS.Components;
using Engine.Math;
using Presentation.MapRendering;
using Engine.Tiles;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.NpcBehavior.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Tags;
using Presentation.UI.ColorPalettes;
using UIEngine.Rendering;

namespace Tests.Presentation;

/// <summary>The windup telegraph is drawn from TargetResolution each frame, so a Target-mode windup's tiles follow its target.</summary>
[TestClass]
[DoNotParallelize]
public sealed class WindupTelegraphTests
{
    private const int CasterEntityId = 5;
    private const int TargetEntityId = 6;

    private static readonly Vector3Int PlayerPosition = new(100, 100, 0);
    private static readonly Vector3Int CasterPosition = new(110, 110, 0);
    private static readonly Vector3Int TargetPosition = new(114, 110, 0);
    private static readonly Guid BurstActionId = new("00000000-0000-0000-0000-00000000b057");

    [TestMethod]
    public void AnotherEntitysTargetModeWindup_IsTelegraphedWhereItsTargetIsNow() =>
        AssertTelegraphFollowsItsTarget(sight: null);

    /// <summary>The windups the controller lists don't depend on sight: whether one is drawn is the overlay's question (MapGameOverlay.IsTelegraphSeen).</summary>
    [TestMethod]
    public void AWindupByACreatureThePlayerCannotSee_IsStillListed() =>
        AssertTelegraphFollowsItsTarget(TestMapSight.SeeingNoEntity);

    /// <summary>Sight reaches 32 tiles; the burst reaches 10 and lands 1 tile around.</summary>
    [TestMethod]
    [DataRow(40, false, true)]
    [DataRow(60, false, false)]
    [DataRow(60, true, true)]
    public void AnUnseenWindup_IsListedOnlyWhileItCouldLandWhereThePlayerSees(int distance, bool isCasterSeen, bool expected)
    {
        var actionCatalog = new ActionCatalog();
        var burst = new ActionDefinition(BurstActionId, "Test Burst", null, "*", default, [], Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 10, AreaSize: 1), new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 60)));
        actionCatalog.Register(burst);
        var harness = TestMapWindows.Create(300, 300, 1, PlayerPosition, actionCatalog, sight: new TestMapSight(isCasterSeen ? [CasterEntityId] : []));
        var casterPosition = PlayerPosition with { X = PlayerPosition.X + distance };
        MakeLocalCreature(harness.ComponentManager, CasterEntityId);
        TestTransforms.Set(harness.ComponentManager, CasterEntityId, new TransformComponent(casterPosition, new Vector2Byte(1, 1)));
        harness.ComponentManager.Merge(CasterEntityId, PendingWindupComponent.ForAction(burst, TargetSelection.Ground(casterPosition with { X = casterPosition.X - 9 }, burst.Activator.Targeting), readyAtFrame: 60));

        var isListed = harness.ActionTargetingController.AllPendingWindupTargets().Any(windup => windup.EntityId == CasterEntityId);

        Assert.AreEqual(expected, isListed);
    }

    [TestMethod]
    public void AWindupIsTelegraphed_WhenTheCreatureOrAnyTileItLandsOnIsSeen()
    {
        IReadOnlyList<Vector3Int> landsOn = [new(20, 20, 1), new(21, 20, 1)];

        Assert.IsTrue(MapGameOverlay.IsTelegraphSeen(new TestMapSight([CasterEntityId], _ => false), CasterEntityId, landsOn), "The creature winding up is seen: an attack it aims into the dark is still shown.");
        Assert.IsTrue(MapGameOverlay.IsTelegraphSeen(new TestMapSight([], tile => tile == new Vector3Int(21, 20, 1)), CasterEntityId, landsOn), "An attack from the dark onto a tile the player sees is shown, so it can be dodged.");
        Assert.IsFalse(MapGameOverlay.IsTelegraphSeen(new TestMapSight([], _ => false), CasterEntityId, landsOn), "An unseen creature's attack on unseen tiles is not shown.");
    }

    [TestMethod]
    [DataRow((int)MapLayer.UnderGround, false)]
    [DataRow((int)MapLayer.Ground, false)]
    [DataRow((int)MapLayer.Flying, true)]
    public void ATelegraph_IsDrawnOnlyWhileItsOwnLayerIsShown(int shownLayer, bool expected)
    {
        var actionCatalog = new ActionCatalog();
        var burst = new ActionDefinition(BurstActionId, "Test Burst", null, "*", default, [], Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 10, AreaSize: 1), new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 60)));
        actionCatalog.Register(burst);
        var harness = TestMapWindows.Create(300, 300, 3, PlayerPosition with { Z = (int)MapLayer.Ground }, actionCatalog);
        var casterPosition = new Vector3Int(PlayerPosition.X + 2, PlayerPosition.Y, (int)MapLayer.Flying);
        harness.ComponentManager.Merge(CasterEntityId, new ActionInstanceComponent(BurstActionId, overrideDefinition: null));
        MakeLocalCreature(harness.ComponentManager, CasterEntityId);
        TestTransforms.Set(harness.ComponentManager, CasterEntityId, new TransformComponent(casterPosition, new Vector2Byte(1, 1)));
        harness.ComponentManager.Merge(CasterEntityId, PendingWindupComponent.ForAction(burst, TargetSelection.Ground(casterPosition with { X = casterPosition.X + 2 }, burst.Activator.Targeting), readyAtFrame: 60));

        harness.MapViewState.CurrentMapLayer = shownLayer;

        Assert.AreEqual(expected, !harness.Overlay.FillTexels().IsEmpty);
    }

    [TestMethod]
    [DataRow((int)MapLayer.UnderGround)]
    [DataRow((int)MapLayer.Ground)]
    [DataRow((int)MapLayer.Flying)]
    public void ThePlayersOwnWindup_IsDrawnOnWhicheverLayerIsShown(int shownLayer)
    {
        var actionCatalog = new ActionCatalog();
        var burst = new ActionDefinition(BurstActionId, "Test Burst", null, "*", default, [], Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 10, AreaSize: 1, CrossLayers: MapLayers.Ground | MapLayers.Flying), new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 60)));
        actionCatalog.Register(burst);
        var harness = TestMapWindows.Create(300, 300, 3, PlayerPosition with { Z = (int)MapLayer.Ground }, actionCatalog);
        var aimedTile = new Vector3Int(PlayerPosition.X + 2, PlayerPosition.Y, (int)MapLayer.Flying);
        harness.ComponentManager.Merge(TestMapWindows.PlayerEntityId, PendingWindupComponent.ForAction(burst, TargetSelection.Ground(aimedTile, burst.Activator.Targeting), readyAtFrame: 60));

        harness.MapViewState.CurrentMapLayer = shownLayer;

        Assert.IsFalse(harness.Overlay.FillTexels().IsEmpty);
    }

    /// <summary>An attack that can be dodged is filled and edged in the harmful areas' colour and look, one that can't in its own.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ATelegraph_IsColouredAndEdged_ByWhetherItCanBeDodged(bool isDodgeable)
    {
        var actionCatalog = new ActionCatalog();
        var burst = new ActionDefinition(BurstActionId, "Test Burst", null, "*", default, isDodgeable ? [GameTags.TraitDodgeable] : [], Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 10, AreaSize: 1), new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 60)));
        actionCatalog.Register(burst);
        var harness = TestMapWindows.Create(300, 300, 1, PlayerPosition, actionCatalog);
        var casterPosition = PlayerPosition with { X = PlayerPosition.X + 2 };
        var center = casterPosition with { X = casterPosition.X + 2 };
        MakeLocalCreature(harness.ComponentManager, CasterEntityId);
        TestTransforms.Set(harness.ComponentManager, CasterEntityId, new TransformComponent(casterPosition, new Vector2Byte(1, 1)));
        harness.ComponentManager.Merge(CasterEntityId, PendingWindupComponent.ForAction(burst, TargetSelection.Ground(center, burst.Activator.Targeting), readyAtFrame: 60));

        var overlay = harness.Overlay.FillTexels();

        var telegraph = harness.Overlay.TelegraphTexels;
        Assert.IsTrue(telegraph.HasAny);
        Assert.AreEqual(isDodgeable ? SpriteEffectArea.TexelOf(2, 0, 0, isDrawn: true) : SpriteEffectArea.TexelOf(0, 2, 0, isDrawn: true), telegraph.TexelAt(center.X, center.Y));
        var color = isDodgeable ? AreaPalette.Harmful : AreaPalette.HarmfulUndodgeable;
        var fill = overlay.TexelAt(center.X - telegraph.OriginTile.X - 1, center.Y - telegraph.OriginTile.Y - 1, SpriteEffectTileOverlay.FirstFillTexel);
        Assert.AreEqual(color * 0.5f, fill);
    }

    /// <summary>Puts entityId in the Local tier as a creature that decides, whose windups are the ones telegraphed.</summary>
    private static void MakeLocalCreature(ComponentManager components, int entityId)
    {
        components.Merge(entityId, new ProcessingTierComponent(ProcessingTierLevel.Local));
        components.Merge(entityId, new NpcDecisionComponent());
    }

    private static void AssertTelegraphFollowsItsTarget(TestMapSight? sight)
    {
        var actionCatalog = new ActionCatalog();
        actionCatalog.Register(new ActionDefinition(BurstActionId, "Test Burst", null, "*", default, [], Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 10, AreaSize: 1), new ActionTiming(ActionTimingCategory.Delayed, ActionLockFrames: 60))));
        var harness = TestMapWindows.Create(300, 300, 1, PlayerPosition, actionCatalog, sight: sight);
        var world = harness.World;
        var components = harness.ComponentManager;
        components.Merge(CasterEntityId, new ActionInstanceComponent(BurstActionId, overrideDefinition: null));
        MakeLocalCreature(components, CasterEntityId);
        TestTransforms.Set(components, CasterEntityId, new TransformComponent(CasterPosition, new Vector2Byte(1, 1)));
        var targetTransform = new TransformComponent(TargetPosition, new Vector2Byte(1, 1));
        TestTransforms.Set(components, TargetEntityId, targetTransform);
        world.PlaceEntityOnMap(TargetEntityId, TargetPosition, ref targetTransform);
        var targetKey = world.EntityKeys.Issue(TargetEntityId);
        components.Merge(CasterEntityId, PendingWindupComponent.ForAction(actionCatalog.Get(BurstActionId), new TargetSelection(TargetingMode.Target, TargetPosition, targetKey, default, MaximumRange: 10, AreaSize: 1), readyAtFrame: 60));

        var moved = new Vector3Int(TargetPosition.X, TargetPosition.Y + 3, 0);
        world.MoveEntity(TargetEntityId, moved, targetTransform);
        TestTransforms.Set(components, TargetEntityId, targetTransform with { Position = moved });

        var telegraph = harness.ActionTargetingController.AllPendingWindupTargets().Single(windup => windup.EntityId == CasterEntityId);

        Assert.HasCount(9, telegraph.TargetTiles);
        CollectionAssert.Contains(telegraph.TargetTiles.ToList(), moved);
        CollectionAssert.DoesNotContain(telegraph.TargetTiles.ToList(), TargetPosition);
    }
}
