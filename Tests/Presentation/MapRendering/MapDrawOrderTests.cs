using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Tests.UIEngine.TileMaps;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class MapDrawOrderTests
{
    private const int GridColumns = 20;
    private const int GridRows = 10;
    private static readonly Point Scroll = new(10, 10);

    private static List<MapDrawItem> Plan(FakeMapView map, int mapLayer = 0, int layerCount = 1, MapOverhang[]? overhangs = null, ITileProjection? projection = null, TileWallSlab[]? slabs = null, MapEntityMotion? motion = null)
    {
        var drawOrder = new MapDrawOrder();
        drawOrder.Plan(map, TestRegions.Around(Scroll, GridColumns, GridRows), TestRegions.Around(Scroll, GridColumns, GridRows, TileOverscan.Reaching(ThreeQuarterTestView.ReachBox)), projection ?? ThreeQuarterTestView.Projection, mapLayer, layerCount, overhangs ?? [], slabs ?? [], motion ?? MapEntityMotion.None);
        return [.. drawOrder.Items];
    }

    private static int IndexOf(List<MapDrawItem> items, int entityId, MapDrawItemKind kind) =>
        items.FindIndex(item => item.EntityId == entityId && item.Kind == kind);

    private static readonly ITileProjection Isometric = new IsometricProjection();

    private static float DrawnDepthOf(MapDrawItem item) => item.MapX + item.MapY + item.SlideOffset.X + item.SlideOffset.Y + (item.Size.X + item.Size.Y) / 2f;

    [TestMethod]
    [DataRow((byte)1)]
    [DataRow((byte)3)]
    public void Plan_InIsometric_WhileThingsSlide_WhatStandsIsAlwaysInDepthOrder(byte otherSize)
    {
        var map = new FakeMapView();
        var walker = map.AddBlocking(15, 15);
        map.AddBlocking(16, 13, new Vector2Byte(otherSize, otherSize));
        map.AddBlocking(13, 16);
        var steps = new TestEntitySteps();
        var motion = new MapEntityMotion(steps);
        var camera = new TileMapCamera(new MapViewTileArea(map), Isometric, 64);
        camera.Initialize(new Vector2(1280, 768));
        camera.CenterOn(new Point(15, 15));
        steps.Advance(TestEntitySteps.Move(walker, 14, 14, 15, 15));

        for (var frame = 0; frame < 12; frame++)
        {
            motion.Update(FullMapSight.Instance, camera);
            var standing = Plan(map, projection: Isometric, motion: motion).Where(item => item.Kind == MapDrawItemKind.Blocking).ToList();
            Assert.HasCount(3, standing);
            for (var index = 1; index < standing.Count; index++)
            {
                Assert.IsLessThanOrEqualTo(DrawnDepthOf(standing[index]) + 0.001f, DrawnDepthOf(standing[index - 1]), $"Frame {frame}, item {index}.");
            }

            steps.Advance();
        }
    }

    [TestMethod]
    public void Plan_AFlyersShadow_SlidesWithIt_AndJoinsNoneThatStandsStill()
    {
        var map = new FakeMapView();
        var flyer = map.AddBlocking(15, 15, new Vector2Byte(2, 2), layer: (int)MapLayer.Flying);
        map.AddBlocking(17, 15, layer: (int)MapLayer.Flying);
        var steps = new TestEntitySteps();
        var motion = new MapEntityMotion(steps);
        var camera = new TileMapCamera(new MapViewTileArea(map), Isometric, 64);
        camera.Initialize(new Vector2(1280, 768));
        camera.CenterOn(new Point(15, 15));
        steps.Advance(TestEntitySteps.Move(flyer, 14, 15, 15, 15, layer: (int)MapLayer.Flying, size: 2));
        motion.Update(FullMapSight.Instance, camera);

        var shadows = Plan(map, mapLayer: (int)MapLayer.Ground, layerCount: 3, projection: Isometric, motion: motion).Where(item => item.Kind == MapDrawItemKind.Shadow).ToDictionary(item => new Point(item.MapX, item.MapY));

        Assert.HasCount(5, shadows);
        Assert.AreEqual(-0.9f, shadows[new Point(16, 15)].SlideOffset.X, 0.001f);
        Assert.AreEqual(Vector2.Zero, shadows[new Point(17, 15)].SlideOffset);
        Assert.AreEqual(0, shadows[new Point(16, 15)].LinkMask & SpriteFormat.SpriteLinks.East, "Not joined to the still one beside it.");
        Assert.AreNotEqual(0, shadows[new Point(16, 15)].LinkMask & SpriteFormat.SpriteLinks.West, "Joined to its own.");
    }

    [TestMethod]
    public void Plan_InIsometric_ACorpseOnTheTileSteppedOnto_IsDrawnUnderTheWalkerAllTheWay()
    {
        var map = new FakeMapView();
        var walker = map.AddBlocking(15, 15);
        var corpse = map.AddNonBlocking(15, 15, new Vector2Byte(1, 1), NonBlockingKind.None, isDead: true);
        var steps = new TestEntitySteps();
        var motion = new MapEntityMotion(steps);
        var camera = new TileMapCamera(new MapViewTileArea(map), Isometric, 64);
        camera.Initialize(new Vector2(1280, 768));
        camera.CenterOn(new Point(15, 15));
        steps.Advance(TestEntitySteps.Move(walker, 14, 14, 15, 15));

        for (var frame = 0; frame < 12; frame++)
        {
            motion.Update(FullMapSight.Instance, camera);
            var items = Plan(map, projection: Isometric, motion: motion);
            Assert.IsLessThan(IndexOf(items, walker, MapDrawItemKind.Blocking), IndexOf(items, corpse, MapDrawItemKind.Corpse), $"Frame {frame}.");
            steps.Advance();
        }
    }

    [TestMethod]
    [DataRow(0f, 0f)]
    [DataRow(31f, 15f)]
    [DataRow(-31f, -15f)]
    [DataRow(-31f, 15f)]
    [DataRow(31f, -15f)]
    [DataRow(0f, 15f)]
    [DataRow(0f, -15f)]
    public void Plan_InIsometric_ALargeCreatureAnyPartOfWhichIsOnScreen_IsPlanned_AtEveryEdge_MidDragToo(float dragX, float dragY)
    {
        var dragOffset = new Vector2(dragX, dragY);
        var map = new FakeMapView();
        var huge = map.AddBlocking(30, 30, new Vector2Byte(3, 3));
        var camera = new TileMapCamera(new MapViewTileArea(map), Isometric, 64);
        var viewSize = new Vector2(640, 384);
        camera.Initialize(viewSize);
        var screen = new Rectangle(0, 0, (int)viewSize.X, (int)viewSize.Y);
        var grid = new TileRegion();
        var walk = new TileRegion();
        var drawOrder = new MapDrawOrder();
        var missed = new List<string>();

        for (var centreY = 15; centreY <= 45; centreY++)
        {
            for (var centreX = 15; centreX <= 45; centreX++)
            {
                camera.CenterOn(new Point(centreX, centreY));
                camera.BeginDrag();
                camera.ScrollBy(camera.ApplyDrag(dragOffset));
                camera.FillGridRegion(TileOverscan.None, grid);
                camera.FillGridRegion(TileOverscan.Reaching(Isometric.ReachBox), walk);
                drawOrder.Plan(map, grid, walk, Isometric, 0, 1, [], [], MapEntityMotion.None);
                var footprint = camera.FootprintOnScreen(new Point(30, 30), new Point(3, 3)).Bounds;
                var planned = drawOrder.Items.ToArray().Any(item => item.EntityId == huge && item.Kind == MapDrawItemKind.Blocking);
                if (footprint.Intersects(screen) && !planned)
                {
                    missed.Add($"centre ({centreX}, {centreY}) drag {dragOffset} footprint {footprint}");
                }
            }
        }

        Assert.IsEmpty(missed, string.Join("; ", missed.Take(10)));
    }

    [TestMethod]
    [DataRow(16, 14)]
    [DataRow(14, 16)]
    [DataRow(18, 12)]
    [DataRow(12, 18)]
    public void Plan_InIsometric_ASmallCreatureInAHugeOnesBand_EitherSide_IsDrawnInFrontOfIt(int smallX, int smallY)
    {
        var map = new FakeMapView();
        var huge = map.AddBlocking(13, 13, new Vector2Byte(3, 3));
        var small = map.AddBlocking(smallX, smallY);

        var items = Plan(map, projection: Isometric);

        Assert.AreEqual(Isometric.DrawBandOf(new Point(15, 15)), Isometric.DrawBandOf(new Point(smallX, smallY)), "Both stand in one band.");
        Assert.IsGreaterThan(IndexOf(items, huge, MapDrawItemKind.Blocking), IndexOf(items, small, MapDrawItemKind.Blocking));
    }

    [TestMethod]
    [DataRow(12, 14, false)]
    [DataRow(14, 12, false)]
    [DataRow(12, 12, false)]
    [DataRow(16, 16, true)]
    [DataRow(14, 16, true)]
    [DataRow(16, 14, true)]
    public void Plan_InIsometric_ASmallCreatureBesideAHugeOne_IsDrawnAfterItOnlyWhenNearerTheBottomOfTheScreen(int smallX, int smallY, bool inFront)
    {
        var map = new FakeMapView();
        var huge = map.AddBlocking(13, 13, new Vector2Byte(3, 3));
        var small = map.AddBlocking(smallX, smallY);

        var items = Plan(map, projection: Isometric);

        Assert.AreEqual(inFront, IndexOf(items, small, MapDrawItemKind.Blocking) > IndexOf(items, huge, MapDrawItemKind.Blocking));
    }

    [TestMethod]
    [DataRow(14, 14, false)]
    [DataRow(15, 14, false)]
    [DataRow(16, 16, true)]
    [DataRow(15, 16, true)]
    public void Plan_InIsometric_ACreatureBesideAWallSlabAlongX_IsBehindItOnlyFromItsNorth(int creatureX, int creatureY, bool inFront)
    {
        var map = new FakeMapView();
        var creature = map.AddBlocking(creatureX, creatureY);
        var slab = Slab(15, 15, SpriteLinks.EdgeSlabAlongXTall);

        var items = Plan(map, slabs: [slab], projection: Isometric);

        Assert.AreEqual(inFront, IndexOf(items, creature, MapDrawItemKind.Blocking) > IndexOf(items, 0, MapDrawItemKind.WallSlab));
    }

    /// <summary>The piece in slot of a wall at (x, y) open on every side.</summary>
    private static TileWallSlab Slab(int x, int y, int slot)
    {
        List<SpriteEdgeSlab> slabs = [];
        SpriteEdgeSlabs.AddTo(slabs, 0, SpriteEdgeSlabs.DefaultThicknessTiles);
        var slab = slabs.Single(candidate => candidate.Slot == slot);
        return new TileWallSlab(TileWallPiece.Of(Isometric, x, y, slab), default, default);
    }

    /// <summary>A creature in the room north of a wall row is behind both its slabs, one in the room south of it in front of both, whatever its size.</summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Plan_InIsometric_AWallBetweenTwoRooms_IsInFrontOfTheNorthRoomAndBehindTheSouthOne(int size)
    {
        const int wallY = 16;
        var map = new FakeMapView();
        var north = map.AddBlocking(14, wallY - size, new Vector2Byte((byte)size, (byte)size));
        var south = map.AddBlocking(14, wallY + 1, new Vector2Byte((byte)size, (byte)size));
        TileWallSlab[] slabs = [.. Enumerable.Range(14, size).SelectMany(x => new[] { Slab(x, wallY, SpriteLinks.EdgeSlabAlongXTall), Slab(x, wallY, SpriteLinks.EdgeSlabAlongXCut) })];

        var items = Plan(map, projection: Isometric, slabs: slabs);

        for (var index = 0; index < slabs.Length; index++)
        {
            Assert.IsGreaterThan(IndexOf(items, north, MapDrawItemKind.Blocking), IndexOf(items, index, MapDrawItemKind.WallSlab), $"slab {index} over the north creature");
            Assert.IsLessThan(IndexOf(items, south, MapDrawItemKind.Blocking), IndexOf(items, index, MapDrawItemKind.WallSlab), $"slab {index} under the south creature");
        }
    }

    [TestMethod]
    public void Plan_InIsometric_TwoLargeCreaturesCornerToCorner_DrawTheSouthernOneInFront()
    {
        var map = new FakeMapView();
        var northern = map.AddBlocking(13, 13, new Vector2Byte(2, 2));
        var southern = map.AddBlocking(15, 15, new Vector2Byte(2, 2));
        var eastern = map.AddBlocking(15, 11, new Vector2Byte(2, 2));

        var items = Plan(map, projection: Isometric);

        Assert.IsGreaterThan(IndexOf(items, northern, MapDrawItemKind.Blocking), IndexOf(items, southern, MapDrawItemKind.Blocking));
        Assert.IsGreaterThan(IndexOf(items, eastern, MapDrawItemKind.Blocking), IndexOf(items, southern, MapDrawItemKind.Blocking));
    }

    [TestMethod]
    public void Plan_InIsometric_WhatLiesOnTheFloor_IsUnderWhatStandsInItsBand_AndAShadowUnderWhatStandsOnIt()
    {
        var map = new FakeMapView();
        var standing = map.AddBlocking(14, 14, layer: (int)MapLayer.Ground);
        var pile = map.AddNonBlocking(15, 13, new Vector2Byte(1, 1), NonBlockingKind.None, layer: (int)MapLayer.Ground);
        map.SetOccupiedLayers(14, 14, 1 << (int)MapLayer.Flying);

        var items = Plan(map, mapLayer: (int)MapLayer.Ground, layerCount: 3, projection: Isometric);

        Assert.IsLessThan(IndexOf(items, standing, MapDrawItemKind.Blocking), IndexOf(items, pile, MapDrawItemKind.FloorObject));
        Assert.IsLessThan(IndexOf(items, standing, MapDrawItemKind.Blocking), items.FindIndex(static item => item.Kind == MapDrawItemKind.Shadow));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void PlanEntities_OrdersEntitiesAsPlanDoes_AndPlansNothingElse(bool isometric)
    {
        var projection = isometric ? Isometric : ThreeQuarterTestView.Projection;
        var map = new FakeMapView();
        map.AddBlocking(14, 14, layer: (int)MapLayer.Ground);
        map.AddBlocking(12, 13, new Vector2Byte(3, 3), layer: (int)MapLayer.Ground);
        map.AddBlocking(16, 12, new Vector2Byte(2, 2), layer: (int)MapLayer.Ground);
        map.AddNonBlocking(15, 13, new Vector2Byte(1, 1), NonBlockingKind.None, layer: (int)MapLayer.Ground);
        map.AddNonBlocking(14, 14, new Vector2Byte(1, 1), NonBlockingKind.Tiny, layer: (int)MapLayer.Ground);
        map.SetOccupiedLayers(17, 17, 1 << (int)MapLayer.Flying);
        var region = TestRegions.Around(Scroll, GridColumns, GridRows);
        var whole = new MapDrawOrder();
        var entities = new MapDrawOrder();

        whole.Plan(map, region, region, projection, (int)MapLayer.Ground, 3, [], [], MapEntityMotion.None);
        entities.PlanEntities(map, region, projection, (int)MapLayer.Ground, MapEntityMotion.None);

        Assert.IsTrue(whole.Items.ToArray().Any(static item => !item.IsEntity));
        CollectionAssert.AreEqual(whole.Items.ToArray().Where(static item => item.IsEntity).ToList(), entities.Items.ToArray());
    }

    [TestMethod]
    public void Plan_ASouthNeighbour_ComesAfterANorthOne_EvenOneColumnToTheLeft()
    {
        var map = new FakeMapView();
        var north = map.AddBlocking(15, 13);
        var southWest = map.AddBlocking(14, 14);

        var items = Plan(map);

        Assert.IsGreaterThan(IndexOf(items, north, MapDrawItemKind.Blocking), IndexOf(items, southWest, MapDrawItemKind.Blocking));
    }

    [TestMethod]
    public void Plan_AStandingOccupant_IsYieldedFromTheTileTheProjectionAnchorsItAt()
    {
        var map = new FakeMapView();
        var tall = map.AddBlocking(15, 13, new Vector2Byte(1, 2));
        var eastInTopRow = map.AddBlocking(18, 13);

        var bottomAnchored = Plan(map);
        var topAnchored = Plan(map, projection: new TopLeftAnchoredProjection(ThreeQuarterTestView.Projection));

        Assert.IsGreaterThan(IndexOf(bottomAnchored, eastInTopRow, MapDrawItemKind.Blocking), IndexOf(bottomAnchored, tall, MapDrawItemKind.Blocking));
        Assert.IsLessThan(IndexOf(topAnchored, eastInTopRow, MapDrawItemKind.Blocking), IndexOf(topAnchored, tall, MapDrawItemKind.Blocking));
    }

    [TestMethod]
    public void Plan_ATwoByTwoBlockingOccupant_YieldsOnceWithItsWholeFootprint_InItsBottomRow()
    {
        var map = new FakeMapView();
        var large = map.AddBlocking(13, 13, new Vector2Byte(2, 2));
        var eastInTopRow = map.AddBlocking(16, 13);

        var items = Plan(map);

        var largeItems = items.Where(item => item.EntityId == large).ToList();
        Assert.HasCount(1, largeItems);
        Assert.AreEqual(new MapDrawItem(MapDrawItemKind.Blocking, large, 13, 13, new Vector2Byte(2, 2)), largeItems[0]);
        Assert.IsGreaterThan(IndexOf(items, eastInTopRow, MapDrawItemKind.Blocking), IndexOf(items, large, MapDrawItemKind.Blocking));
    }

    [TestMethod]
    [DataRow(15, 21, true)]
    [DataRow(15, 22, false)]
    [DataRow(8, 12, true)]
    [DataRow(7, 12, false)]
    [DataRow(31, 12, true)]
    [DataRow(32, 12, false)]
    public void Plan_AnEntityAnchoredOutsideTheGrid_IsYieldedOnlyWithinTheReachBoxOverscan(int x, int y, bool expected)
    {
        var map = new FakeMapView();
        var entity = map.AddBlocking(x, y);

        var items = Plan(map);

        Assert.AreEqual(expected, IndexOf(items, entity, MapDrawItemKind.Blocking) >= 0);
    }

    [TestMethod]
    public void Plan_AHugeEntityAnchoredTwoColumnsLeftOfTheGrid_IsYieldedReachingIntoView()
    {
        var map = new FakeMapView();
        var huge = map.AddBlocking(8, 12, new Vector2Byte(3, 3));

        var item = Plan(map).Single(item => item.EntityId == huge);

        Assert.AreEqual(new MapDrawItem(MapDrawItemKind.Blocking, huge, 8, 12, new Vector2Byte(3, 3)), item);
        Assert.IsGreaterThanOrEqualTo(Scroll.X, item.MapX + item.Size.X - 1);
    }

    [TestMethod]
    public void Plan_ACorpse_IsYieldedInItsTopRow_AheadOfALiveOccupantOnItsLowerTile()
    {
        var map = new FakeMapView();
        var corpse = map.AddNonBlocking(13, 13, new Vector2Byte(2, 2), NonBlockingKind.None, isDead: true);
        var standingOnCorpse = map.AddBlocking(13, 14);

        var items = Plan(map);

        Assert.AreEqual(new MapDrawItem(MapDrawItemKind.Corpse, corpse, 13, 13, new Vector2Byte(2, 2)), items.Single(item => item.EntityId == corpse));
        Assert.IsLessThan(IndexOf(items, standingOnCorpse, MapDrawItemKind.Blocking), IndexOf(items, corpse, MapDrawItemKind.Corpse));
    }

    [TestMethod]
    public void Plan_AMultiTilePhasingEntity_IsYieldedOnce_AfterTheBlockingOccupantSharingItsAnchorTile()
    {
        var map = new FakeMapView();
        var phasing = map.AddNonBlocking(13, 13, new Vector2Byte(2, 2), NonBlockingKind.Phasing);
        var blockingAtAnchor = map.AddBlocking(13, 14);

        var items = Plan(map);

        Assert.HasCount(1, items.Where(item => item.EntityId == phasing).ToList());
        Assert.IsGreaterThan(IndexOf(items, blockingAtAnchor, MapDrawItemKind.Blocking), IndexOf(items, phasing, MapDrawItemKind.Phasing));
    }

    [TestMethod]
    public void Plan_TinyOccupants_AreYieldedOnlyInsideTheGrid()
    {
        var map = new FakeMapView();
        var inside = map.AddNonBlocking(12, 12, new Vector2Byte(1, 1), NonBlockingKind.Tiny);
        var below = map.AddNonBlocking(12, 20, new Vector2Byte(1, 1), NonBlockingKind.Tiny);

        var items = Plan(map);

        Assert.IsGreaterThanOrEqualTo(0, IndexOf(items, inside, MapDrawItemKind.Tiny));
        Assert.AreEqual(-1, IndexOf(items, below, MapDrawItemKind.Tiny));
    }

    [TestMethod]
    public void Plan_LayerBadges_ComeAfterEveryOccupant_AndOnlyForTilesWithAnotherLayerOccupied()
    {
        var map = new FakeMapView();
        map.AddBlocking(12, 12);
        map.AddBlocking(25, 19);
        map.SetOccupiedLayers(11, 11, 0b011);
        map.SetOccupiedLayers(13, 11, 0b001);

        var items = Plan(map, mapLayer: 0, layerCount: 2);

        var badges = items.Where(item => item.Kind == MapDrawItemKind.LayerBadge).ToList();
        Assert.HasCount(1, badges);
        Assert.AreEqual(new MapDrawItem(MapDrawItemKind.LayerBadge, -1, 11, 11, new Vector2Byte(1, 1), HasHigherLayer: true, HasLowerLayer: false), badges[0]);
        Assert.AreEqual(items.Count - 1, items.IndexOf(badges[0]));
    }

    /// <summary>What lies on the floor under any tile of a large creature is drawn before it, and what stands behind it before that.</summary>
    [TestMethod]
    [DataRow(false, 2)]
    [DataRow(false, 3)]
    [DataRow(true, 2)]
    [DataRow(true, 3)]
    public void Plan_WhatLiesUnderALargeCreature_IsDrawnBeforeIt_OnEveryTileOfItsFootprint(bool isIsometric, int size)
    {
        var map = new FakeMapView();
        var large = map.AddBlocking(13, 13, new Vector2Byte((byte)size, (byte)size));
        var corpses = new List<int>();
        for (var y = 13; y < 13 + size; y++)
        {
            for (var x = 13; x < 13 + size; x++)
            {
                corpses.Add(map.AddNonBlocking(x, y, new Vector2Byte(1, 1), NonBlockingKind.None, isDead: true));
            }
        }

        var items = Plan(map, projection: isIsometric ? Isometric : new ThreeQuarterProjection());

        var largeIndex = IndexOf(items, large, MapDrawItemKind.Blocking);
        foreach (var corpse in corpses)
        {
            Assert.IsLessThan(largeIndex, IndexOf(items, corpse, MapDrawItemKind.Corpse));
        }
    }

    [TestMethod]
    public void Plan_AWallsOverhang_ComesAfterTheRowAboveAndBeforeItsOwnRowsOccupants()
    {
        var map = new FakeMapView();
        var behindTheWall = map.AddBlocking(16, 13);
        var westInTheWallsRow = map.AddBlocking(14, 14);
        var top = new MapOverhang(15, 14, 15, 13, default, IsTop: true);

        var items = Plan(map, overhangs: [top]);

        var overhangIndex = IndexOf(items, 0, MapDrawItemKind.Overhang);
        Assert.AreEqual(new MapDrawItem(MapDrawItemKind.Overhang, 0, 15, 13, new Vector2Byte(1, 1)), items[overhangIndex]);
        Assert.IsGreaterThan(IndexOf(items, behindTheWall, MapDrawItemKind.Blocking), overhangIndex);
        Assert.IsLessThan(IndexOf(items, westInTheWallsRow, MapDrawItemKind.Blocking), overhangIndex);
    }

    private const byte FlyingOnly = 1 << (int)MapLayer.Flying;

    private static List<MapDrawItem> Shadows(List<MapDrawItem> items) =>
        items.Where(item => item.Kind == MapDrawItemKind.Shadow).ToList();

    [TestMethod]
    public void Plan_WhileGroundIsShown_AFlyingOccupiedTilesShadow_ComesAfterItsRowsOccupantsAndBeforeTheNextRows()
    {
        var map = new FakeMapView();
        var underTheShadow = map.AddBlocking(14, 13, layer: (int)MapLayer.Ground);
        var inTheRowBelow = map.AddBlocking(14, 14, layer: (int)MapLayer.Ground);
        map.SetOccupiedLayers(14, 13, FlyingOnly);

        var items = Plan(map, mapLayer: (int)MapLayer.Ground, layerCount: 3);

        var shadows = Shadows(items);
        Assert.HasCount(1, shadows);
        Assert.AreEqual(new MapDrawItem(MapDrawItemKind.Shadow, -1, 14, 13, new Vector2Byte(1, 1)), shadows[0]);
        var shadowIndex = items.IndexOf(shadows[0]);
        Assert.IsGreaterThan(IndexOf(items, underTheShadow, MapDrawItemKind.Blocking), shadowIndex);
        Assert.IsLessThan(IndexOf(items, inTheRowBelow, MapDrawItemKind.Blocking), shadowIndex);
    }

    [TestMethod]
    public void Plan_AShadowsLinkMask_JoinsItsShadowedNeighbours_IncludingOnesPastTheGridsEdge()
    {
        var map = new FakeMapView();
        map.SetOccupiedLayers(Scroll.X, Scroll.Y, FlyingOnly);
        map.SetOccupiedLayers(Scroll.X - 1, Scroll.Y, FlyingOnly);
        map.SetOccupiedLayers(Scroll.X, Scroll.Y + 1, FlyingOnly);

        var shadows = Shadows(Plan(map, mapLayer: (int)MapLayer.Ground, layerCount: 3));

        Assert.HasCount(2, shadows);
        Assert.AreEqual(new Point(Scroll.X, Scroll.Y), new Point(shadows[0].MapX, shadows[0].MapY));
        Assert.AreEqual((byte)(SpriteFormat.SpriteLinks.West | SpriteFormat.SpriteLinks.South), shadows[0].LinkMask);
        Assert.AreEqual(new Point(Scroll.X, Scroll.Y + 1), new Point(shadows[1].MapX, shadows[1].MapY));
        Assert.AreEqual((byte)SpriteFormat.SpriteLinks.North, shadows[1].LinkMask);
    }

    [TestMethod]
    [DataRow((int)MapLayer.UnderGround)]
    [DataRow((int)MapLayer.Flying)]
    public void Plan_WhileGroundIsNotShown_PlansNoShadows(int mapLayer)
    {
        var map = new FakeMapView();
        map.SetOccupiedLayers(12, 12, FlyingOnly);

        Assert.IsEmpty(Shadows(Plan(map, mapLayer, layerCount: 3)));
    }

    [TestMethod]
    public void Plan_WhileGroundIsShown_TheFlyingLayerRaisesNoUpBadge_AndTheLayerBelowStillDoes()
    {
        var map = new FakeMapView();
        map.SetOccupiedLayers(12, 12, FlyingOnly);
        map.SetOccupiedLayers(13, 12, FlyingOnly | 1 << (int)MapLayer.UnderGround);

        var badges = Plan(map, mapLayer: (int)MapLayer.Ground, layerCount: 3).Where(item => item.Kind == MapDrawItemKind.LayerBadge).ToList();

        Assert.HasCount(1, badges);
        Assert.AreEqual(new MapDrawItem(MapDrawItemKind.LayerBadge, -1, 13, 12, new Vector2Byte(1, 1), HasHigherLayer: false, HasLowerLayer: true), badges[0]);
    }

    [TestMethod]
    public void Plan_WhileUnderGroundIsShown_AnOccupiedGroundTileStillRaisesAnUpBadge()
    {
        var map = new FakeMapView();
        map.SetOccupiedLayers(12, 12, 1 << (int)MapLayer.Ground);

        var badges = Plan(map, mapLayer: (int)MapLayer.UnderGround, layerCount: 3).Where(item => item.Kind == MapDrawItemKind.LayerBadge).ToList();

        Assert.HasCount(1, badges);
        Assert.IsTrue(badges[0].HasHigherLayer);
    }
}

/// <summary>A projection that lays tiles out as another does but draws a standing footprint from its top-left tile.</summary>
internal sealed class TopLeftAnchoredProjection(ITileProjection layout) : ITileProjection
{
    public SpriteReachBox ReachBox => layout.ReachBox;

    public SpritePlacementRules PlacementRules => layout.PlacementRules;

    public int WholePixelScaleStep => layout.WholePixelScaleStep;

    public bool UprightSpritesFillTheirGround => layout.UprightSpritesFillTheirGround;

    public TileWallStyle WallStyle => layout.WallStyle;

    public float DepthOf(TileGround ground) => layout.DepthOf(new TileGround(ground.TopLeft, Vector2.One));

    public bool IsInFrontOf(TileGround front, TileGround behind) => layout.IsInFrontOf(front, behind);

    public SpritePlacementFrame PlacementFrameFor(Point footprintTiles) => layout.PlacementFrameFor(footprintTiles);

    public TileScreenTransform TransformFor(float tileScale) => layout.TransformFor(tileScale);

    public TileFootprintScreen FootprintOnScreen(TileScreenTransform transform, Point position, Point size) =>
        layout.FootprintOnScreen(transform, position, size);

    public void FillVisibleRegion(TileScreenTransform transform, Vector2 viewSize, TileOverscan overscan, TileRegion region) =>
        layout.FillVisibleRegion(transform, viewSize, overscan, region);

    public int DrawBandOf(Point tile) => layout.DrawBandOf(tile);

    public Point AnchorTileOf(Point position, Point size) => position;

    public (Vector2 TopLeft, Vector2 Size) SpriteBoxOnScreen(TileFootprintScreen footprint, Point footprintTiles, SpriteTileArea drawnTiles) =>
        layout.SpriteBoxOnScreen(footprint, footprintTiles, drawnTiles);

    public TileFootprintScreen SubdivisionOnScreen(TileFootprintScreen tile, int divisions, Point cell) => layout.SubdivisionOnScreen(tile, divisions, cell);

    public void FillGround<TTarget>(TTarget target, TileFootprintScreen footprint, Color color, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget =>
        layout.FillGround(target, footprint, color, style);

    public Point GridStepFor(ScreenDirection direction) => layout.GridStepFor(direction);

    public (Point Minimum, Point Maximum) ScrollLimitsFor(MapBounds bounds, Vector2 viewSize, float tileScale) =>
        layout.ScrollLimitsFor(bounds, viewSize, tileScale);
}
