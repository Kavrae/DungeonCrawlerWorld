using Tests.UIEngine.TileMaps;
using UIEngine.TileMaps;
using Engine.Events;
using Engine.Math;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Core.Components;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Presentation.Rendering;
using SpriteFormat;
using Tests.UIEngine;
using UIEngine.Rendering;

namespace Tests.Presentation.MapRendering;

[TestClass]
[DoNotParallelize]
public sealed class MapRendererDrawRuleTests
{
    private const string SheetPath = "map.png";
    private const int Ground = (int)MapLayer.Ground;
    private const string Floor = "floor";
    private const string Wall = "wall";
    private const string TallWall = "tall-wall";
    private const string Hero = "hero";
    private const string Brute = "brute";
    private const string Carcass = "carcass";
    private const string Imp = "imp";
    private const string Bat = "bat";
    private const string Chest = "chest";
    private const string Fireball = "fireball";
    private const string WallTop = "wall top";
    private const string LootBag = "loot bag";
    private const string GroundRing = "ground ring";
    private const int CellPixels = 16;

    private const int ViewTiles = 12;
    private static readonly Vector3Int ViewCentre = new(25, 25, Ground);
    private static readonly Color MarkColor = Color.Gold;
    private static readonly Color LineColor = Color.Crimson;
    private static readonly Color OutlineColor = Color.OrangeRed;

    public enum View
    {
        ThreeQuarter,
        Isometric,
    }

    public enum CameraSetting
    {
        GameScale,
        DoubleScale,
        HalfScale,
        MidDrag,
    }

    public enum Scene
    {
        WallRoom,
        LargeCreatureBesideWalls,
        TinyOccupants,
        FlyingShadow,
        GroundMarks,
        GroundLines,
    }

    /// <summary>Every tile in view has its floor, on that tile, and every floor is drawn before anything else but the background.</summary>
    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void FloorsCoverTheView_FirstOfAll(Scene scene, View view, CameraSetting cameraSetting)
    {
        var (recording, camera, walls) = Record(scene, view, cameraSetting);
        var wallsHaveNoFloor = camera.Projection.WallStyle == TileWallStyle.SlabsOnOpenSides;
        var floors = SpritesNamed(recording, Floor).ToList();
        var region = new TileRegion();
        camera.FillGridRegion(TileOverscan.None, region);

        var expected = new HashSet<Rectangle>();
        for (var y = region.MinY; y < region.MaxYExclusive; y++)
        {
            for (var x = region.RowMinX(y); x < region.RowMaxXExclusive(y); x++)
            {
                if (!wallsHaveNoFloor || !walls.ContainsKey(new Point(x, y)))
                {
                    expected.Add(Footprint(camera, x, y));
                }
            }
        }

        CollectionAssert.AreEquivalent(expected.ToList(), floors.Select(static floor => floor.Bounds).ToList());
        Assert.AreEqual(RecordedDrawKind.Fill, recording.Draws[0].Kind, "The background is drawn first.");
        var lastFloor = floors.Max(static floor => floor.Order);
        Assert.IsTrue(recording.Draws.Skip(1).Where(draw => draw.Order < lastFloor).All(draw => NameOf(draw) == Floor || (wallsHaveNoFloor && IsWallCell(draw))), "Nothing but floors, and walls' cells where walls have no floor, is drawn before the last floor.");
    }

    /// <summary>Where walls are faces and tops, a wall's face sits on its tile (a tall one rising a tile above it), and its top on the tile above the face, or on the wall itself where the wall is cut low.</summary>
    [TestMethod]
    [DynamicData(nameof(ThreeQuarterCases))]
    public void WallFacesAndTops_SitOnTheirWalls(Scene scene, View view, CameraSetting cameraSetting)
    {
        var (recording, camera, walls) = Record(scene, view, cameraSetting);
        var faces = walls.Where(static wall => wall.Value == Wall).Select(wall => Footprint(camera, wall.Key.X, wall.Key.Y)).ToHashSet();
        var tallFaces = walls.Where(static wall => wall.Value == TallWall).Select(wall => Footprint(camera, wall.Key.X, wall.Key.Y - 1, 1, 2)).ToHashSet();
        var tops = walls.Select(wall => Footprint(camera, wall.Key.X, wall.Key.Y - (wall.Value == TallWall ? 2 : 1))).ToHashSet();
        var loweredTops = walls.Select(wall => Footprint(camera, wall.Key.X, wall.Key.Y)).ToHashSet();

        foreach (var face in SpritesNamed(recording, Wall))
        {
            Assert.Contains(face.Bounds, faces, $"A wall face at {face.Bounds} sits on no wall.");
        }

        foreach (var face in SpritesNamed(recording, TallWall))
        {
            Assert.Contains(face.Bounds, tallFaces, $"A tall wall face at {face.Bounds} sits on no tall wall.");
        }

        var drawnTops = SpritesNamed(recording, WallTop).ToList();
        Assert.AreEqual(walls.Count > 0, drawnTops.Count > 0, "Walls in view show their tops.");
        foreach (var top in drawnTops)
        {
            Assert.IsTrue(tops.Contains(top.Bounds) || loweredTops.Contains(top.Bounds), $"A wall top at {top.Bounds} sits above no wall.");
        }
    }

    /// <summary>Where walls are slabs on their open sides, a wall is its cell filled black, its ground's shape, and no face or top is drawn.</summary>
    [TestMethod]
    [DynamicData(nameof(IsometricCases))]
    public void Walls_AreBlackCells_WithNoFaceOrTop(Scene scene, View view, CameraSetting cameraSetting)
    {
        var (recording, camera, walls) = Record(scene, view, cameraSetting);
        var region = new TileRegion();
        camera.FillGridRegion(TileOverscan.None, region);

        Assert.IsEmpty(recording.Draws.Where(static draw => NameOf(draw) is Wall or TallWall or WallTop).ToList());
        var cells = recording.Draws.Where(IsWallCell).Select(static draw => draw.Bounds).ToHashSet();
        foreach (var wall in walls.Keys.Where(wall => region.Contains(wall.X, wall.Y)))
        {
            Assert.Contains(Footprint(camera, wall.X, wall.Y), cells, $"The wall at {wall} is its black cell.");
        }
    }

    /// <summary>What stands in front of something covers it: a tall wall in front of a watched hero stays standing, drawn over them and faded; the wall hiding the player is cut low, its top lowered onto its own tile and its face not drawn.</summary>
    [TestMethod]
    [DynamicData(nameof(ThreeQuarterCameraSettings))]
    public void WallRoom_WhatStandsInFront_CoversAndFades(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.WallRoom, view, cameraSetting);

        SpriteStandingOn(recording, camera, Hero, 25, 25);
        Assert.IsFalse(SpritesNamed(recording, WallTop).Any(top => top.Bounds == Footprint(camera, 25, 25)), "No top is left over the player.");
        Assert.AreEqual(255, (int)Single(recording, WallTop, Footprint(camera, 25, 26)).Color.A, "The wall in front of the player shows its lowered top.");
        var hidden = SpriteStandingOn(recording, camera, Hero, 24, 28);
        var faceInFront = Single(recording, TallWall, Footprint(camera, 24, 28, 1, 2));
        var topInFront = Single(recording, WallTop, Footprint(camera, 24, 27));
        var faceInFrontOfNoOne = Single(recording, TallWall, Footprint(camera, 28, 28, 1, 2));

        AssertCovers(faceInFront, hidden);
        AssertCovers(topInFront, hidden);
        Assert.IsLessThan(255, (int)faceInFront.Color.A, "The face in front of a watched hero is faded.");
        Assert.IsLessThan(255, (int)topInFront.Color.A, "The top in front of a watched hero is faded.");
        Assert.AreEqual(255, (int)faceInFrontOfNoOne.Color.A, "A face in front of no one isn't faded.");
    }

    [TestMethod]
    public void ALargeCreaturePartlyOnScreen_IsDrawn_AtEveryEdgeInIsometric()
    {
        var missed = new List<string>();
        for (var centreY = 12; centreY <= 38; centreY++)
        {
            for (var centreX = 12; centreX <= 38; centreX++)
            {
                var (recording, camera, _) = Record(Scene.LargeCreatureBesideWalls, View.Isometric, CameraSetting.GameScale, cameraOver: map =>
                {
                    var centred = new TileMapCamera(new MapViewTileArea(map), new IsometricProjection(), TileScaleOf(CameraSetting.GameScale));
                    centred.Initialize(ViewSizeAt(TileScaleOf(CameraSetting.GameScale)));
                    centred.CenterOn(new Point(centreX, centreY));
                    return centred;
                });
                var footprint = Footprint(camera, 23, 24, 3, 3);
                var screen = new Rectangle(0, 0, (int)camera.ViewSize.X, (int)camera.ViewSize.Y);
                if (footprint.Intersects(screen) && !SpritesNamed(recording, Brute).Any())
                {
                    missed.Add($"centre ({centreX}, {centreY}) footprint {footprint}");
                }
            }
        }

        Assert.IsEmpty(missed, string.Join("; ", missed.Take(8)));
    }

    /// <summary>Each occupant stands on its footprint -- bottom on its bottom edge (in isometric the diamond's centre), centred across -- with its marks on it, after it: its health bar and what it charges at the top of what is drawn, or of its footprint if that is higher.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void LargeCreatures_StandOnTheirFootprints_UnderTheirMarks(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, walls) = Record(Scene.LargeCreatureBesideWalls, view, cameraSetting);

        var brute = SpriteStandingOn(recording, camera, Brute, 23, 24, 3, 3);
        if (camera.Projection.UprightSpritesFillTheirGround)
        {
            Assert.AreEqual(Footprint(camera, 23, 24, 3, 3), brute.Bounds, "A sprite the footprint's size fills it.");
        }

        var carcass = SpriteStandingOn(recording, camera, Carcass, 27, 25, 2, 2);
        Assert.AreEqual(SpriteDrawMode.Desaturate, carcass.Style.Mode, "A corpse is drawn without colour.");
        var chest = SpriteStandingOn(recording, camera, Chest, 28, 22);

        var bruteFootprint = Footprint(camera, 23, 24, 3, 3);
        var cueTop = (int)MapEntityLayout.CueTop(brute.Bounds.Top, bruteFootprint.Top);
        AssertDrawnAfterAndInside(recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.Fill && draw.Bounds.Height <= 4 && draw.Order > 0), brute, bruteFootprint, cueTop, "health bar");
        var aroundTheBrute = bruteFootprint;
        aroundTheBrute.Inflate(1, 1);
        Assert.IsTrue(recording.Draws.Any(draw => draw.Kind == RecordedDrawKind.TurnedFill && draw.Order > brute.Order && aroundTheBrute.Contains(draw.PositionPoint)), "The dodge glow is on the dodging creature's ground.");
        var charging = SpritesNamed(recording, Fireball).Single();
        Assert.IsGreaterThan(brute.Order, charging.Order);
        Assert.IsLessThanOrEqualTo(1, Math.Abs(cueTop - charging.Bounds.Bottom), "What a creature charges is shown on top of it.");
        Assert.IsTrue(bruteFootprint.Left <= charging.Bounds.Left && charging.Bounds.Right <= bruteFootprint.Right);

        var lootBag = SpritesNamed(recording, LootBag).Single(bag => Footprint(camera, 28, 22).Contains(bag.Bounds));
        Assert.IsGreaterThan(chest.Order, lootBag.Order, "The loot mark is drawn over its container.");

        var glyph = recording.Draws.Single(static draw => draw.Kind == RecordedDrawKind.Text && draw.Text == "G");
        Assert.IsLessThanOrEqualTo(0.5f, Vector2.Distance(camera.FootprintOnScreen(new Point(25, 28), new Point(2, 2)).GroundPoint, glyph.Style.GroundPoint), "A creature with no sprite shows its glyph, lit at its own footprint's ground point.");
        Assert.IsGreaterThan(SpritesNamed(recording, Floor).Max(static floor => floor.Order), glyph.Order);

        Assert.IsTrue(walls.ContainsKey(new Point(26, 23)));
        if (camera.Projection.UprightSpritesFillTheirGround)
        {
            Single(recording, TallWall, Footprint(camera, 26, 22, 1, 2));
        }
    }

    /// <summary>Tiny occupants share their tile's small grid, none outside it; a phasing one stands on its footprint, see-through.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void TinyAndPhasing_StayOnTheirTiles(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.TinyOccupants, view, cameraSetting);

        var crowdedTile = Footprint(camera, 24, 24);
        var crowd = recording.Draws.Where(draw => (NameOf(draw) == Imp || draw.Text == "i") && crowdedTile.Contains(draw.Kind == RecordedDrawKind.Text ? draw.PositionPoint : draw.Bounds.Center)).ToList();
        Assert.IsTrue(crowd.Count is > 1 and <= 9, $"A tile shows at most nine tiny occupants, here {crowd.Count}.");
        Assert.IsTrue(SpritesNamed(recording, Imp).Where(imp => crowdedTile.Contains(FeetOf(imp))).All(imp => StaysOn(camera, crowdedTile, imp)), "A tiny occupant stays on its tile.");
        var alone = SpritesNamed(recording, Imp).Single(imp => Footprint(camera, 26, 24).Contains(FeetOf(imp)));
        Assert.IsTrue(StaysOn(camera, Footprint(camera, 26, 24), alone));
        Assert.IsLessThan(Footprint(camera, 26, 24).Width, alone.Bounds.Width, "A tiny occupant is drawn small even alone.");

        var corpseMarks = recording.Draws.Where(static draw => draw.Color == new Color(200, 30, 30) * 0.8f).ToList();
        Assert.HasCount(2, corpseMarks, "Only the dead tiny occupant is crossed out.");
        Assert.IsTrue(corpseMarks.All(mark => Footprint(camera, 27, 25).Contains(new Point((int)((mark.Position.X + mark.TurnedEnd.X) / 2f), (int)((mark.Position.Y + mark.TurnedEnd.Y) / 2f)))));

        var phasingHero = SpriteStandingOn(recording, camera, Hero, 25, 26);
        var phasingBrute = SpriteStandingOn(recording, camera, Brute, 23, 27, 2, 2);
        Assert.IsLessThan(255, (int)phasingHero.Color.A);
        Assert.IsLessThan(255, (int)phasingBrute.Color.A);
    }

    /// <summary>Only a shadow shows what flies over the ground, one per tile it covers -- after what stands in its row where upright sprites fill their ground, under what stands on it where they stand on it --; what is underground shows nothing without a sense of it.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void Flyers_CastShadows_OnTheirTiles(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.FlyingShadow, view, cameraSetting);

        var shadows = recording.Draws.Where(static draw => draw.Style.Mode == SpriteDrawMode.Shadow).ToList();
        Point[] flyingTiles = [new(24, 24), new(25, 25), new(26, 25), new(25, 26), new(26, 26)];
        CollectionAssert.AreEquivalent(flyingTiles.Select(tile => Footprint(camera, tile.X, tile.Y)).ToList(), shadows.Select(static shadow => shadow.Bounds).ToList());
        Assert.IsTrue(shadows.All(static draw => draw.Kind == RecordedDrawKind.Fill));
        Assert.IsEmpty(SpritesNamed(recording, Bat).ToList(), "A flyer isn't drawn while the ground is shown.");

        var heroUnderTheBat = SpriteStandingOn(recording, camera, Hero, 25, 25);
        var shadowOnTheHero = shadows.Single(shadow => shadow.Bounds == Footprint(camera, 25, 25));
        if (camera.Projection.UprightSpritesFillTheirGround)
        {
            Assert.IsGreaterThan(heroUnderTheBat.Order, shadowOnTheHero.Order, "A shadow falls on what stands in its row.");
        }
        else
        {
            Assert.IsLessThan(heroUnderTheBat.Order, shadowOnTheHero.Order, "A shadow lies under what stands on its tile.");
        }

        Assert.IsFalse(recording.Draws.Any(static draw => draw.Kind == RecordedDrawKind.Text && draw.Text is "v" or "^"));
        Assert.IsFalse(recording.Draws.Any(static draw => draw.Style.Mode == SpriteDrawMode.Churn));
    }

    /// <summary>The floor over what is felt moving underneath is drawn again, broken up, on each of its seen tiles that has a floor: over the floor and under whoever stands there. The creature itself is never drawn.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void WhatIsFeltBelow_ChurnsTheSeenFloorOverIt(View view, CameraSetting cameraSetting)
    {
        IMapSight Sight(FakeMapView map)
        {
            var felt = map.AddBlocking(25, 25, new Vector2Byte(2, 2), layer: (int)MapLayer.UnderGround);
            map.SetVisual(felt, Visual(Brute));
            map.SetVisual(map.AddBlocking(23, 23, layer: (int)MapLayer.UnderGround), Visual(Imp));
            var hero = map.GetBlockingEntityId(new Vector3Int(25, 25, Ground));
            return new TestMapSight([hero], static tile => tile is not { X: 25, Y: 26 }) { FeltBelow = [felt] };
        }

        var (recording, camera, _) = Record(Scene.FlyingShadow, view, cameraSetting, sightOver: Sight);

        var churned = recording.Draws.Where(static draw => draw.Style.Mode == SpriteDrawMode.Churn).ToList();
        CollectionAssert.AreEquivalent(
            new[] { Footprint(camera, 25, 25), Footprint(camera, 26, 25) },
            churned.Select(static draw => draw.Bounds).ToList(),
            "Not the wall at (26, 26), nor the unseen (25, 26), nor over the imp that isn't felt.");
        Assert.IsTrue(churned.All(static draw => NameOf(draw) == Floor && draw.Style is { Glow: SpriteGlow.AtPixel, LitByLight: true }));
        var plainFloors = SpritesNamed(recording, Floor).Where(static draw => draw.Style.Mode == SpriteDrawMode.Plain);
        Assert.IsGreaterThan(plainFloors.Max(static draw => draw.Order), churned.Min(static draw => draw.Order));
        Assert.IsLessThan(SpriteStandingOn(recording, camera, Hero, 25, 25).Order, churned.Max(static draw => draw.Order));
        Assert.IsEmpty(SpritesNamed(recording, Brute).ToList());
    }

    /// <summary>What is felt overhead rings around where it stands, once however many tiles it covers, over everything drawn and unlit, on tiles the player can't see too; the creature itself is never drawn.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void WhatIsFeltAbove_RingsOverEverything_SeenOrNot(View view, CameraSetting cameraSetting)
    {
        IMapSight Sight(FakeMapView map)
        {
            var felt = map.AddBlocking(25, 28, new Vector2Byte(2, 2), layer: Ground);
            map.SetVisual(felt, Visual(Brute));
            map.SetVisual(map.AddBlocking(23, 23, layer: Ground), Visual(Imp));
            return new TestMapSight([], static _ => false) { FeltAbove = [felt] };
        }

        var (recording, camera, _) = Record(Scene.FlyingShadow, view, cameraSetting, sightOver: Sight, shownLayer: (int)MapLayer.UnderGround);

        var rings = recording.Draws.Single(static draw => draw.Style.Mode == SpriteDrawMode.SoundWaves);
        Assert.AreEqual(Tremors.RingsAround(camera.FootprintOnScreen(new Point(25, 28), new Point(2, 2))), rings.Bounds);
        Assert.AreEqual(recording.Draws.Count - 1, rings.Order);
        Assert.IsTrue(rings.Style is { Glow: SpriteGlow.None, LitByLight: false });
        Assert.IsEmpty(SpritesNamed(recording, Brute).ToList());

        var (onGround, _, _) = Record(Scene.FlyingShadow, view, cameraSetting, sightOver: Sight);
        Assert.IsFalse(onGround.Draws.Any(static draw => draw.Style.Mode == SpriteDrawMode.SoundWaves));
    }

    /// <summary>What a flyer makes out on Ground is drawn small and blurred around the point it stands on, over the dimmed floor and under the flyers; what it doesn't make out isn't drawn, and nothing is from any other layer.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void WhatIsMadeOutBelow_IsSmallAndBlurred_UnderTheFlyers(View view, CameraSetting cameraSetting)
    {
        IMapSight Sight(FakeMapView map)
        {
            var below = map.AddBlocking(25, 28, new Vector2Byte(2, 2), layer: Ground);
            map.SetVisual(below, Visual(Brute));
            map.SetVisual(map.AddBlocking(23, 23, layer: Ground), Visual(Imp));
            return new TestMapSight([], static _ => true) { MadeOutBelow = [below] };
        }

        var (recording, camera, _) = Record(Scene.FlyingShadow, view, cameraSetting, sightOver: Sight, shownLayer: (int)MapLayer.Flying);

        var small = recording.Draws.Single(static draw => draw.Style.Mode == SpriteDrawMode.Blur);
        Assert.AreEqual(Brute, NameOf(small));
        Assert.IsTrue(small.Style is { Glow: SpriteGlow.LightOnlyAtGroundPoint, LitByLight: true });
        Assert.IsEmpty(SpritesNamed(recording, Imp).ToList());
        var wash = recording.Draws.Single(draw => draw.Kind == RecordedDrawKind.Fill && draw.Bounds == camera.GridScreenBounds && draw.Color.A is > 0 and < 255);
        Assert.IsGreaterThan(wash.Order, small.Order);

        var (onGround, _, _) = Record(Scene.FlyingShadow, view, cameraSetting, sightOver: static map =>
        {
            map.SetVisual(map.AddBlocking(25, 28, new Vector2Byte(2, 2), layer: Ground), Visual(Brute));
            return FullMapSight.Instance;
        });
        var full = SpritesNamed(onGround, Brute).First(static draw => draw.Style.Mode != SpriteDrawMode.Silhouette);
        var standsOn = camera.FootprintOnScreen(new Point(25, 28), new Point(2, 2)).GroundAnchor;
        Assert.AreEqual(full.Bounds.Width * BirdsEyeView.Scale, small.Bounds.Width, 1.5f);
        Assert.AreEqual(full.Bounds.Height * BirdsEyeView.Scale, small.Bounds.Height, 1.5f);
        Assert.AreEqual(standsOn.X + (full.Bounds.X - standsOn.X) * BirdsEyeView.Scale, small.Bounds.X, 1.5f);
        Assert.AreEqual(standsOn.Y + (full.Bounds.Y - standsOn.Y) * BirdsEyeView.Scale, small.Bounds.Y, 1.5f);
        Assert.IsFalse(onGround.Draws.Any(static draw => draw.Style.Mode == SpriteDrawMode.Blur));
    }

    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void Flyers_AreDrawnOverWhatIsMadeOutBelow(View view, CameraSetting cameraSetting)
    {
        var (recording, _, _) = Record(Scene.FlyingShadow, view, cameraSetting, sightOver: static map =>
        {
            var below = map.AddBlocking(24, 24, layer: Ground);
            map.SetVisual(below, Visual(Brute));
            return new SightMakingOutBelow(below);
        }, shownLayer: (int)MapLayer.Flying);

        var small = recording.Draws.Single(static draw => draw.Style.Mode == SpriteDrawMode.Blur);
        var flyers = SpritesNamed(recording, Bat).ToList();
        Assert.HasCount(2, flyers);
        Assert.IsTrue(flyers.All(flyer => flyer.Order > small.Order));
    }

    /// <summary>A sight that sees everything on the layer shown and makes out one entity below it.</summary>
    private sealed class SightMakingOutBelow(int entityBelow) : IMapSight
    {
        public int Version => 0;

        public float SeenLightLevel => 0f;

        public MapTileSight At(int x, int y, int layer) => MapTileSight.FullyLit;

        public bool CanSee(int entityId) => true;

        public bool MakesOutGroundFromAbove => true;

        public bool MakesOutBelow(int entityId) => entityId == entityBelow;
    }

    /// <summary>A view of the Flying layer has Ground's floor under it, dimmed by one wash over the whole view, with walls black and nothing of Ground's creatures, and its own flyers undimmed.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void TheFlyingLayer_ShowsGroundsFloorDimmed_UnderItsFlyers(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.FlyingShadow, view, cameraSetting, shownLayer: (int)MapLayer.Flying);

        var floors = SpritesNamed(recording, Floor).ToList();
        Assert.IsNotEmpty(floors);
        Assert.IsFalse(floors.Any(floor => floor.Bounds == Footprint(camera, 26, 26)), "A wall shows as black, not as floor.");
        Assert.IsEmpty(SpritesNamed(recording, Wall).ToList());
        Assert.IsEmpty(SpritesNamed(recording, WallTop).ToList());
        Assert.IsEmpty(SpritesNamed(recording, Hero).ToList());

        var wash = recording.Draws.Single(draw => draw.Kind == RecordedDrawKind.Fill && draw.Bounds == camera.GridScreenBounds && draw.Color.A is > 0 and < 255);
        Assert.IsTrue(floors.All(floor => floor.Order < wash.Order));
        var flyers = SpritesNamed(recording, Bat).ToList();
        Assert.HasCount(2, flyers);
        Assert.IsTrue(flyers.All(flyer => flyer.Order > wash.Order));
        Assert.IsFalse(recording.Draws.Any(static draw => draw.Style.Mode == SpriteDrawMode.Shadow));
    }

    /// <summary>A ground mark is under its tiles: after the floors and wall faces, before the walls' tops and whoever stands there.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void GroundMarks_LieUnderWhatStands(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.GroundMarks, view, cameraSetting);

        var rings = recording.Draws.Where(static draw => draw.Texture == GroundRing).ToList();
        Assert.HasCount(3, rings);
        (Rectangle Footprint, Color Color)[] marks = [(Footprint(camera, 23, 25, 2, 2), MarkColor), (Footprint(camera, 27, 26), MarkColor), (Footprint(camera, 25, 24), Color.Red)];
        for (var index = 0; index < marks.Length; index++)
        {
            Assert.IsTrue(marks[index].Footprint.Contains(rings[index].PositionPoint), $"Ground mark {index} lies on its footprint.");
            Assert.AreEqual(marks[index].Color, rings[index].Color);
        }

        var firstRing = rings.Min(static ring => ring.Order);
        var lastRing = rings.Max(static ring => ring.Order);
        Assert.IsTrue(recording.Draws.Where(static draw => NameOf(draw) is Floor or Wall).All(draw => draw.Order < firstRing), "Floors and wall faces are under the marks.");
        Assert.IsTrue(recording.Draws.Where(static draw => NameOf(draw) is WallTop or Brute).All(draw => draw.Order > lastRing), "Wall tops and creatures are over the marks.");
        SpriteStandingOn(recording, camera, Brute, 23, 25, 2, 2);
    }

    /// <summary>What auras cover is one draw over just their tiles: after the floors and wall faces, before the ground marks, the walls' tops and whoever stands there. No aura, no draw.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void AnAurasArea_LiesOnTheGround_UnderTheMarksAndWhatStands(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.GroundMarks, view, cameraSetting, addAuras: static field => field.AddSource(new Vector3Int(24, 25, Ground), new AuraSourceComponent(TestAuras.PoisonId, power: 4, size: 1)));

        var area = recording.Draws.Single(static draw => draw.Style.Mode == SpriteDrawMode.AreaIndicator);
        Assert.IsTrue(area.Style is { Glow: SpriteGlow.None, LitByLight: false });
        Assert.IsTrue(recording.Draws.Where(static draw => NameOf(draw) is Floor or Wall).All(draw => draw.Order < area.Order));
        Assert.IsTrue(recording.Draws.Where(static draw => draw.Texture == GroundRing || NameOf(draw) is WallTop or Brute).All(draw => draw.Order > area.Order));
        var tiles = Rectangle.Union(Rectangle.Union(Footprint(camera, 23, 25), Footprint(camera, 25, 25)), Rectangle.Union(Footprint(camera, 24, 24), Footprint(camera, 24, 26)));
        Assert.IsLessThanOrEqualTo(1, Math.Abs(tiles.Left - area.Position.X), "Its left is its tiles'.");
        Assert.IsLessThanOrEqualTo(1, Math.Abs(tiles.Right - area.TurnedEnd.X), "Its right is its tiles'.");
        Assert.IsLessThanOrEqualTo(1, Math.Abs((tiles.Top + tiles.Bottom) / 2f - area.Position.Y), "It is centred down them.");

        var (withoutAuras, _, _) = Record(Scene.GroundMarks, view, cameraSetting);
        Assert.IsFalse(withoutAuras.Draws.Any(static draw => draw.Style.Mode == SpriteDrawMode.AreaIndicator));
        Assert.IsTrue(withoutAuras.Draws.Where(static draw => NameOf(draw) is Floor or Wall).All(static draw => draw.Style.Glow is SpriteGlow.None or SpriteGlow.LightOnlyAtGroundPoint), "The ground and walls don't read the glow.");
    }

    /// <summary>An aura colours the ground, never what is on it: creatures, corpses, items and fixtures keep their own colours, in the light of the ground they stand on.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void WhatStandsInAnAurasArea_KeepsItsOwnColours_InItsTilesLight(View view, CameraSetting cameraSetting)
    {
        var (recording, _, _) = Record(Scene.LargeCreatureBesideWalls, view, cameraSetting, addAuras: static field => field.AddSource(new Vector3Int(25, 25, Ground), new AuraSourceComponent(TestAuras.PoisonId, power: 9, size: 8)));

        Assert.IsTrue(recording.Draws.Any(static draw => draw.Style.Mode == SpriteDrawMode.AreaIndicator));
        var standing = recording.Draws.Where(static draw => NameOf(draw) is Brute or Carcass or Chest || draw.Text == "G").ToList();
        Assert.IsGreaterThanOrEqualTo(4, standing.Count);
        Assert.IsTrue(standing.All(static draw => draw.Style is { Glow: SpriteGlow.LightOnlyAtGroundPoint, LitByLight: true } && draw.Style.GroundPoint != default));
    }

    /// <summary>A line runs from one footprint's centre to the next on the ground, and an outline's four edges lie on its footprint; both are drawn unlit, after the floors and wall faces and before the walls' tops and whoever stands there.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void GroundLinesAndOutlines_JoinFootprintCentres_AndEdgeTheirFootprint_UnderWhatStands(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.GroundLines, view, cameraSetting);

        var lines = recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.TurnedFill && draw.Color == LineColor).ToList();
        Assert.HasCount(2, lines);
        Vector2[] centres = [camera.TileToScreen(new Vector2(22.5f, 25.5f)), camera.TileToScreen(new Vector2(24.5f, 25.5f)), camera.TileToScreen(new Vector2(25.5f, 26.5f))];
        for (var index = 0; index < lines.Count; index++)
        {
            Assert.IsLessThanOrEqualTo(0.5f, DistanceToSegment(centres[index], lines[index]), $"Line {index} starts on its footprint's centre.");
            Assert.IsLessThanOrEqualTo(0.5f, DistanceToSegment(centres[index + 1], lines[index]), $"Line {index} ends on the next footprint's centre.");
        }

        var edges = recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.TurnedFill && draw.Color == OutlineColor).ToList();
        Assert.HasCount(4, edges);
        var footprint = Footprint(camera, 25, 26, 2, 2);
        footprint.Inflate(2, 2);
        Assert.IsTrue(edges.All(edge => footprint.Contains(edge.PositionPoint) && footprint.Contains(new Point((int)edge.TurnedEnd.X, (int)edge.TurnedEnd.Y))), "Every edge lies on the outlined footprint.");
        for (var index = 0; index < edges.Count; index++)
        {
            var next = edges[(index + 1) % edges.Count];
            Assert.IsLessThanOrEqualTo(MapGroundLines.ThicknessFor(camera.CurrentTileSize), Vector2.Distance(edges[index].TurnedEnd, next.Position), $"Edge {index} meets the next.");
        }

        var marks = lines.Concat(edges).ToList();
        Assert.IsTrue(marks.All(static mark => !mark.Style.LitByLight), "Marks are never darkened.");
        var first = marks.Min(static mark => mark.Order);
        var last = marks.Max(static mark => mark.Order);
        Assert.IsTrue(recording.Draws.Where(static draw => NameOf(draw) is Floor or Wall).All(draw => draw.Order < first), "Floors and wall faces are under the marks.");
        Assert.IsTrue(recording.Draws.Where(static draw => NameOf(draw) is WallTop or Brute).All(draw => draw.Order > last), "Wall tops and creatures are over the marks.");
    }

    private static float DistanceToSegment(Vector2 point, RecordedDraw segment)
    {
        var span = segment.TurnedEnd - segment.Position;
        var along = Math.Clamp(Vector2.Dot(point - segment.Position, span) / span.LengthSquared(), 0f, 1f);
        return Vector2.Distance(point, segment.Position + span * along);
    }

    /// <summary>What stands in the world -- floors, walls and their tops, creatures, corpses, a glyph, shadows -- is drawn in the light; the cues drawn over it -- silhouettes, health bars, loot and charging badges, ground rings, the dodge glow -- never are.</summary>
    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void TheWorldIsDrawnInTheLight_AndTheCuesOverItAreNot(Scene scene, View view, CameraSetting cameraSetting)
    {
        var (recording, _, _) = Record(scene, view, cameraSetting);
        string[] cues = [LootBag, Fireball];

        var world = recording.Draws.Where(draw => draw.Kind == RecordedDrawKind.Sprite && NameOf(draw) is { Length: > 0 } name && draw.Style.Mode != SpriteDrawMode.Silhouette && !cues.Contains(name)).ToList();
        Assert.IsNotEmpty(world);
        Assert.IsTrue(world.All(static draw => draw.Style.LitByLight), $"Unlit: {string.Join(", ", world.Where(static draw => !draw.Style.LitByLight).Select(NameOf).Distinct())}.");
        Assert.IsTrue(recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.Text && draw.Text == "G").All(static draw => draw.Style.LitByLight), "A creature's glyph is in the light.");

        var cueDraws = recording.Draws.Where(draw =>
            (draw.Kind == RecordedDrawKind.Sprite && cues.Contains(NameOf(draw))) ||
            draw.Texture == GroundRing ||
            draw.Kind == RecordedDrawKind.TurnedFill ||
            (draw.Kind == RecordedDrawKind.Fill && draw.Order > 0 && draw.Bounds.Height <= 4));
        Assert.IsTrue(cueDraws.All(static draw => !draw.Style.LitByLight), "No cue is darkened.");
    }

    /// <summary>An entity the sight can't see -- no tile of its footprint seen -- is not drawn, nor any of its marks, while the ground under it is.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void AnEntityTheSightCannotSee_IsNotDrawn_NorItsMarks(View view, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.LargeCreatureBesideWalls, view, cameraSetting, sightOver: static map => new SightSeeingOnly(map.GetBlockingEntityId(new Vector3Int(28, 22, Ground))));

        Assert.IsEmpty(SpritesNamed(recording, Brute), "The brute isn't seen.");
        Assert.IsEmpty(SpritesNamed(recording, Carcass), "Nor is the carcass.");
        Assert.IsEmpty(SpritesNamed(recording, Fireball), "Nor what the brute charges.");
        Assert.IsFalse(recording.Draws.Any(static draw => draw.Kind == RecordedDrawKind.TurnedFill), "Nor its dodge glow.");
        Assert.IsFalse(recording.Draws.Any(static draw => draw.Kind == RecordedDrawKind.Text && draw.Text == "G"), "Nor the glyph-only creature.");
        SpriteStandingOn(recording, camera, Chest, 28, 22);
        Assert.IsNotEmpty(SpritesNamed(recording, Floor).Where(floor => Footprint(camera, 23, 24, 3, 3).Contains(floor.Bounds)), "The ground under what isn't seen is still drawn.");
    }

    /// <summary>A sight that sees every tile and only one entity.</summary>
    private sealed class SightSeeingOnly(int entityId) : IMapSight
    {
        public int Version => 0;

        public float SeenLightLevel => Game.Modules.Sight.LightField.DefaultSeenLightLevel;

        public MapTileSight At(int x, int y, int layer) => MapTileSight.FullyLit;

        public bool CanSee(int seenEntityId) => seenEntityId == entityId;
    }

    private static Rectangle Footprint(TileMapCamera camera, int x, int y, int columns = 1, int rows = 1) =>
        camera.FootprintOnScreen(new Point(x, y), new Point(columns, rows)).Bounds;

    /// <summary>The one sprite named spriteName standing on the footprint: its bottom on the footprint's bottom edge (in isometric, on the diamond's centre), centred across it.</summary>
    private static RecordedDraw SpriteStandingOn(MapDrawRecording recording, TileMapCamera camera, string spriteName, int x, int y, int columns = 1, int rows = 1)
    {
        var footprint = Footprint(camera, x, y, columns, rows);
        var standing = SpritesNamed(recording, spriteName)
            .Where(draw => draw.Style.Mode != SpriteDrawMode.Silhouette && Math.Abs(draw.Bounds.Bottom - StandingLineOf(camera, footprint)) <= 1 && Math.Abs(draw.Bounds.Center.X - footprint.Center.X) <= 1)
            .ToList();
        Assert.HasCount(1, standing, $"One {spriteName} stands on {footprint}.");
        return standing[0];
    }

    private static Point FeetOf(RecordedDraw draw) => new(draw.Bounds.Center.X, draw.Bounds.Bottom - 1);

    /// <summary>Whether a tiny occupant keeps to its tile: inside it where upright sprites fill their ground, and where they stand on it, its feet on the tile and no wider than it.</summary>
    private static bool StaysOn(TileMapCamera camera, Rectangle tile, RecordedDraw draw) =>
        camera.Projection.UprightSpritesFillTheirGround ? tile.Contains(draw.Bounds) : tile.Contains(FeetOf(draw)) && draw.Bounds.Left >= tile.Left && draw.Bounds.Right <= tile.Right;

    private static int StandingLineOf(TileMapCamera camera, Rectangle footprint) =>
        camera.Projection.UprightSpritesFillTheirGround ? footprint.Bottom : footprint.Center.Y;

    private static RecordedDraw Single(MapDrawRecording recording, string spriteName, Rectangle bounds)
    {
        var found = SpritesNamed(recording, spriteName).Where(draw => draw.Bounds == bounds).ToList();
        Assert.HasCount(1, found, $"One {spriteName} at {bounds}.");
        return found[0];
    }

    private static void AssertCovers(RecordedDraw front, RecordedDraw behind)
    {
        Assert.IsTrue(front.Bounds.Intersects(behind.Bounds), $"{NameOf(front)} at {front.Bounds} reaches over {NameOf(behind)} at {behind.Bounds}.");
        Assert.IsGreaterThan(behind.Order, front.Order, $"{NameOf(front)} is drawn after the {NameOf(behind)} it covers.");
    }

    private static void AssertDrawnAfterAndInside(IEnumerable<RecordedDraw> marks, RecordedDraw owner, Rectangle footprint, int top, string what)
    {
        var mark = marks.First(draw => Math.Abs(draw.Bounds.Top - top) <= 1 && footprint.Left <= draw.Bounds.Left && draw.Bounds.Right <= footprint.Right);
        Assert.IsGreaterThan(owner.Order, mark.Order, $"The {what} is drawn after its owner.");
    }

    private static IEnumerable<RecordedDraw> SpritesNamed(MapDrawRecording recording, string spriteName) =>
        recording.Draws.Where(draw => draw.Kind == RecordedDrawKind.Sprite && NameOf(draw) == spriteName);

    /// <summary>Which of the scene's sprites a draw took its pixels from, by the cell it read.</summary>
    private static string NameOf(RecordedDraw draw)
    {
        if (draw.Texture != SheetPath || draw.Source is not { } source)
        {
            return string.Empty;
        }


        return (source.X / CellPixels) switch
        {
            0 => Floor,
            1 => Wall,
            2 => WallTop,
            3 => TallWall,
            4 => Hero,
            5 => Brute,
            8 => Carcass,
            10 => Imp,
            11 => Bat,
            12 => LootBag,
            13 => Chest,
            14 => Fireball,
            _ => string.Empty,
        };
    }

    [TestMethod]
    [DynamicData(nameof(ScenesInEachView))]
    public void SwitchingTheProjection_DrawsWhatStartingWithItDraws(Scene scene, View view)
    {
        var startedWithIt = Record(scene, view, CameraSetting.GameScale, map => CameraFor(map, ProjectionOf(OtherThan(view))), drawsBeforeSwitch: false).Recording.Text;
        var switchedToIt = Record(scene, view, CameraSetting.GameScale, map => CameraFor(map, ProjectionOf(view)), drawsBeforeSwitch: true).Recording.Text;

        Assert.AreEqual(startedWithIt, switchedToIt);
    }

    private static View OtherThan(View view) => view == View.Isometric ? View.ThreeQuarter : View.Isometric;

    public static IEnumerable<object[]> CameraSettings =>
        from view in Enum.GetValues<View>()
        from cameraSetting in Enum.GetValues<CameraSetting>()
        select new object[] { view, cameraSetting };

    public static IEnumerable<object[]> ThreeQuarterCameraSettings => CameraSettings.Where(static values => (View)values[0] == View.ThreeQuarter);

    public static IEnumerable<object[]> ScenesInEachView =>
        from scene in Enum.GetValues<Scene>()
        from view in Enum.GetValues<View>()
        select new object[] { scene, view };

    public static IEnumerable<object[]> Cases =>
        from scene in Enum.GetValues<Scene>()
        from view in Enum.GetValues<View>()
        from cameraSetting in Enum.GetValues<CameraSetting>()
        select new object[] { scene, view, cameraSetting };

    public static IEnumerable<object[]> ThreeQuarterCases => Cases.Where(static values => (View)values[1] == View.ThreeQuarter);

    public static IEnumerable<object[]> IsometricCases => Cases.Where(static values => (View)values[1] == View.Isometric);

    private static ITileProjection ProjectionOf(View view) => view == View.Isometric ? new IsometricProjection() : new ThreeQuarterProjection();

    private static int TileScaleOf(CameraSetting cameraSetting) => cameraSetting switch
    {
        CameraSetting.DoubleScale => 128,
        CameraSetting.HalfScale => 32,
        _ => 64,
    };

    /// <summary>A view twelve tiles across at the camera's scale, so every scene's tiles show in either view.</summary>
    private static Vector2 ViewSizeAt(int tileScale) => new(ViewTiles * tileScale, ViewTiles * tileScale);

    /// <summary>A wall's cell drawn where walls have no face (isometric): its ground filled black, unlit.</summary>
    private static bool IsWallCell(RecordedDraw draw) => draw.Kind == RecordedDrawKind.Text || (draw.Kind == RecordedDrawKind.Fill && draw.Color == Color.Black && draw.Style.Mode == SpriteDrawMode.Plain);

    private static (MapDrawRecording Recording, TileMapCamera Camera, Dictionary<Point, string> Walls) Record(Scene scene, View view, CameraSetting cameraSetting, Func<FakeMapView, TileMapCamera>? cameraOver = null, bool drawsBeforeSwitch = false, Func<FakeMapView, IMapSight>? sightOver = null, MapEntityMotion? motion = null, int shownLayer = Ground, Action<AuraField>? addAuras = null)
    {
        var sprites = new SpriteManifestResolver(SpriteManifest.FromEntries(Entries(), TestSpriteSheets.Of(TestSpriteSheets.Sheet(SheetPath)), new ThreeQuarterProjection().PlacementRules));
        var sheetTexture = MapDrawRecording.TextureStandIn();
        sprites.TryGetFirst(SpriteManifestEntry.IdFor(Floor), out var anySprite);
        anySprite.Sheet.Texture = sheetTexture;
        var groundRingTexture = MapDrawRecording.TextureStandIn();

        var map = new FakeMapView();
        var watched = new List<int>();
        var groundMarks = new List<MapGroundMark>();
        var walls = new Dictionary<Point, string>();
        Build(scene, map, watched, groundMarks, walls);

        var camera = cameraOver is null ? CameraFor(map, view, cameraSetting) : cameraOver(map);
        var auras = TestAuras.GlowOnlyCatalog();
        var auraField = new AuraField(TestWorlds.Create(new Map(new Vector3Int(64, 64, 3))), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus());
        addAuras?.Invoke(auraField);
        var auraView = TestAuraViews.Over(auraField, auras);
        var renderer = new MapRenderer(map, auraView, sightOver?.Invoke(map) ?? FullMapSight.Instance, motion ?? MapEntityMotion.None, camera, new UiRenderService(), TestFonts.Shared, new SpriteSheetService(null, "Spritesheets", sprites));

        var recording = new MapDrawRecording();
        recording.NameTexture(sheetTexture, SheetPath);
        recording.NameTexture(groundRingTexture, GroundRing);
        if (drawsBeforeSwitch)
        {
            renderer.DrawInto(new MapDrawRecording(), Ground, watched, groundMarks, groundRingTexture);
            camera.SetProjection(ProjectionOf(OtherThan(view)));
        }

        recording.Add($"Camera scroll ({camera.CurrentScrollPosition.X}, {camera.CurrentScrollPosition.Y}) tile ({camera.CurrentTileSize.X}, {camera.CurrentTileSize.Y}) grid {camera.TileColumns}x{camera.TileRows} offset {MapDrawRecording.Format(camera.RenderPixelOffset)}");
        renderer.DrawInto(recording, shownLayer, watched, groundMarks, groundRingTexture);
        return (recording, camera, walls);
    }

    private static TileMapCamera CameraFor(FakeMapView map, ITileProjection projection)
    {
        var camera = new TileMapCamera(new MapViewTileArea(map), projection, TileScaleOf(CameraSetting.GameScale));
        camera.Initialize(ViewSizeAt(TileScaleOf(CameraSetting.GameScale)));
        camera.CenterOn(new Point(ViewCentre.X, ViewCentre.Y));
        return camera;
    }

    private static TileMapCamera CameraFor(FakeMapView map, View view, CameraSetting cameraSetting)
    {
        var camera = new TileMapCamera(new MapViewTileArea(map), ProjectionOf(view), TileScaleOf(cameraSetting));
        camera.Initialize(ViewSizeAt(TileScaleOf(cameraSetting)));

        camera.CenterOn(new Point(ViewCentre.X, ViewCentre.Y));
        if (cameraSetting == CameraSetting.MidDrag)
        {
            camera.BeginDrag();
            camera.ScrollBy(camera.ApplyDrag(new Vector2(-50, -20)));
        }

        return camera;
    }

    private static void Build(Scene scene, FakeMapView map, List<int> watched, List<MapGroundMark> groundMarks, Dictionary<Point, string> walls)
    {
        map.AddFloors(0, 0, 60, 60, Floor);
        void AddWall(int x, int y, string spriteName)
        {
            map.AddWall(x, y, spriteName);
            walls[new Point(x, y)] = spriteName;
        }


        switch (scene)
        {
            case Scene.WallRoom:
                for (var x = 20; x <= 30; x++)
                {
                    AddWall(x, 22, Wall);
                    AddWall(x, 29, TallWall);
                }

                for (var y = 23; y <= 28; y++)
                {
                    AddWall(20, y, Wall);
                    AddWall(30, y, Wall);
                }

                AddWall(25, 26, Wall);
                var player = map.AddBlocking(25, 25, layer: Ground);
                map.SetVisual(player, Visual(Hero));
                map.PlayerEntityId = player;
                watched.Add(player);
                var behindTheTallWall = map.AddBlocking(24, 28, layer: Ground);
                map.SetVisual(behindTheTallWall, Visual(Hero));
                watched.Add(behindTheTallWall);
                break;

            case Scene.LargeCreatureBesideWalls:
                for (var y = 20; y <= 30; y++)
                {
                    AddWall(22, y, Wall);
                }

                AddWall(26, 23, TallWall);
                var brute = map.AddBlocking(23, 24, new Vector2Byte(3, 3), layer: Ground);
                map.SetVisual(brute, Visual(Brute));
                map.SetStatus(brute, new EntityStatusView(0.4f, IsContainer: false, LootBagState.None, IsDodging: true));
                map.SetChargingAction(brute, new ChargingActionView(SpriteManifestEntry.IdFor(Fireball), "*", Color.Orange));
                var carcass = map.AddNonBlocking(27, 25, new Vector2Byte(2, 2), NonBlockingKind.None, isDead: true, layer: Ground);
                map.SetVisual(carcass, Visual(Carcass) with { IsDead = true });
                map.SetStatus(carcass, new EntityStatusView(null, IsContainer: false, LootBagState.Looted, IsDodging: false));
                var chest = map.AddBlocking(28, 22, layer: Ground);
                map.SetVisual(chest, Visual(Chest));
                map.SetStatus(chest, new EntityStatusView(null, IsContainer: true, LootBagState.Unlooted, IsDodging: false));
                var glyphOnly = map.AddBlocking(25, 28, new Vector2Byte(2, 2), layer: Ground);
                map.SetVisual(glyphOnly, new EntityVisualView(null, 0, "G", Color.Green, IsDead: false));
                map.SetStatus(glyphOnly, new EntityStatusView(0.9f, IsContainer: false, LootBagState.None, IsDodging: false));
                break;

            case Scene.TinyOccupants:
                for (var index = 0; index < 11; index++)
                {
                    map.SetVisual(map.AddNonBlocking(24, 24, new Vector2Byte(1, 1), NonBlockingKind.Tiny, layer: Ground), index % 2 == 0 ? Visual(Imp) : new EntityVisualView(null, 0, "i", Color.Pink, IsDead: false));
                }

                map.SetVisual(map.AddNonBlocking(26, 24, new Vector2Byte(1, 1), NonBlockingKind.Tiny, layer: Ground), Visual(Imp));
                map.SetVisual(map.AddNonBlocking(27, 25, new Vector2Byte(1, 1), NonBlockingKind.Tiny, isDead: true, layer: Ground), Visual(Imp));
                map.SetVisual(map.AddNonBlocking(25, 26, new Vector2Byte(1, 1), NonBlockingKind.Phasing, layer: Ground), Visual(Hero));
                map.SetVisual(map.AddNonBlocking(23, 27, new Vector2Byte(2, 2), NonBlockingKind.Phasing, layer: Ground), Visual(Brute));
                break;

            case Scene.FlyingShadow:
                AddWall(26, 26, Wall);
                map.SetVisual(map.AddBlocking(24, 24, layer: (int)MapLayer.Flying), Visual(Bat));
                map.SetVisual(map.AddBlocking(25, 25, new Vector2Byte(2, 2), layer: (int)MapLayer.Flying), Visual(Bat));
                map.SetVisual(map.AddBlocking(25, 25, layer: Ground), Visual(Hero));
                map.SetVisual(map.AddBlocking(22, 27, layer: (int)MapLayer.UnderGround), Visual(Imp));
                map.SetVisual(map.AddBlocking(22, 27, layer: Ground), Visual(Hero));
                break;

            case Scene.GroundMarks:
                AddWall(25, 23, Wall);
                var marked = map.AddBlocking(23, 25, new Vector2Byte(2, 2), layer: Ground);
                map.SetVisual(marked, Visual(Brute));
                groundMarks.Add(new MapGroundMark(new Point(23, 25), new Vector2Byte(2, 2), MarkColor));
                groundMarks.Add(new MapGroundMark(new Point(27, 26), new Vector2Byte(1, 1), MarkColor));
                groundMarks.Add(new MapGroundMark(new Point(25, 24), new Vector2Byte(1, 1), Color.Red));
                break;

            case Scene.GroundLines:
                AddWall(25, 23, Wall);
                map.SetVisual(map.AddBlocking(24, 25, layer: Ground), Visual(Brute));
                groundMarks.Add(MapGroundMark.Line(new Point(22, 25), new Point(24, 25), new Vector2Byte(1, 1), LineColor));
                groundMarks.Add(MapGroundMark.Line(new Point(24, 25), new Point(25, 26), new Vector2Byte(1, 1), LineColor));
                groundMarks.Add(MapGroundMark.Outline(new Point(25, 26), new Vector2Byte(2, 2), OutlineColor));
                break;
        }
    }

    private static EntityVisualView Visual(string spriteName) => new(SpriteManifestEntry.IdFor(spriteName), 0, "?", Color.White, IsDead: false);

    private static IEnumerable<SpriteManifestEntry> Entries()
    {
        var top = new SpriteManifestPart([.. Enumerable.Repeat<SpriteManifestCell?>(Cell(2, 0), 16)], Linking: SpriteLinking.Cardinal);
        var lootBag = new SpriteManifestEntry("LootBag", [Cell(12, 0)]) { Id = PresentationSpriteIds.LootBag };

        SpriteManifestEntry[] named =
        [
            new(Floor, [Cell(0, 0)]),
            new(Wall, [Cell(1, 0)], Top: top),
            new(TallWall, [Cell(3, 0, RowSpan: 2)], PixelsPerTile: 16, Top: top),
            new(Hero, [Cell(4, 0, RowSpan: 2)], PixelsPerTile: 16),
            new(Brute, [Cell(5, 0, ColumnSpan: 3, RowSpan: 3)], PixelsPerTile: 16),
            new(Carcass, [Cell(8, 0, ColumnSpan: 2, RowSpan: 2)], PixelsPerTile: 16),
            new(Imp, [Cell(10, 0)]),
            new(Bat, [Cell(11, 0)], PixelsPerTile: 16),
            new(Chest, [Cell(13, 0)], PixelsPerTile: 16),
            new(Fireball, [Cell(14, 0)]),
        ];

        return [.. named.Select(entry => entry with { Id = SpriteManifestEntry.IdFor(entry.Name) }), lootBag];
    }

    private static SpriteManifestCell Cell(int column, int row, int ColumnSpan = 1, int RowSpan = 1) =>
        TestSpriteSheets.Cell(SheetPath, column, row, ColumnSpan, RowSpan);
}
