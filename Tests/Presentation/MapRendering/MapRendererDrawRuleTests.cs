using Tests.UIEngine.TileMaps;
using UIEngine.TileMaps;
using Engine.Events;
using Engine.Math;
using Game.Modules.Auras;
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
    private const string ShadowPiece = "shadow";
    private const string LootBag = "loot bag";
    private const string GroundRing = "ground ring";
    private const int CellPixels = 16;
    private const int ShadowRow = 6;

    private static readonly Vector2 ViewSize = new(360, 360);
    private static readonly Vector3Int ViewCentre = new(25, 25, Ground);
    private static readonly Color MarkColor = Color.Gold;
    private static readonly Color LineColor = Color.Crimson;
    private static readonly Color OutlineColor = Color.OrangeRed;

    public enum CameraSetting
    {
        GameScale,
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
    public void FloorsCoverTheView_FirstOfAll(Scene scene, CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(scene, cameraSetting);
        var floors = SpritesNamed(recording, Floor).ToList();
        var region = new TileRegion();
        camera.FillGridRegion(TileOverscan.None, region);

        var expected = new HashSet<Rectangle>();
        for (var y = region.MinY; y < region.MaxYExclusive; y++)
        {
            for (var x = region.RowMinX(y); x < region.RowMaxXExclusive(y); x++)
            {
                expected.Add(Footprint(camera, x, y));
            }
        }

        CollectionAssert.AreEquivalent(expected.ToList(), floors.Select(static floor => floor.Bounds).ToList());
        Assert.AreEqual(RecordedDrawKind.Fill, recording.Draws[0].Kind, "The background is drawn first.");
        var lastFloor = floors.Max(static floor => floor.Order);
        Assert.IsTrue(recording.Draws.Skip(1).Where(draw => draw.Order < lastFloor).All(draw => NameOf(draw) == Floor), "Nothing but floors is drawn before the last floor.");
    }

    /// <summary>A wall's face sits on its tile (a tall one rising a tile above it), and its top on the tile above the face.</summary>
    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void WallFacesAndTops_SitOnTheirWalls(Scene scene, CameraSetting cameraSetting)
    {
        var (recording, camera, walls) = Record(scene, cameraSetting);
        var faces = walls.Where(static wall => wall.Value == Wall).Select(wall => Footprint(camera, wall.Key.X, wall.Key.Y)).ToHashSet();
        var tallFaces = walls.Where(static wall => wall.Value == TallWall).Select(wall => Footprint(camera, wall.Key.X, wall.Key.Y - 1, 1, 2)).ToHashSet();
        var tops = walls.Select(wall => Footprint(camera, wall.Key.X, wall.Key.Y - (wall.Value == TallWall ? 2 : 1))).ToHashSet();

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
            Assert.Contains(top.Bounds, tops, $"A wall top at {top.Bounds} sits above no wall.");
        }
    }

    /// <summary>
    /// What stands in front of something covers it: the hero behind the tall wall is drawn before the wall's face and the top
    /// above it, both over it and both faded so it shows; the wall top on the player's own tile is drawn over the player, faded;
    /// a tall face in front of no one is not faded.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void WallRoom_WhatStandsInFront_CoversAndFades(CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.WallRoom, cameraSetting);

        var player = SpriteStandingOn(recording, camera, Hero, 25, 25);
        var hidden = SpriteStandingOn(recording, camera, Hero, 24, 28);
        var faceInFront = Single(recording, TallWall, Footprint(camera, 24, 28, 1, 2));
        var topInFront = Single(recording, WallTop, Footprint(camera, 24, 27));
        var topOverThePlayer = Single(recording, WallTop, Footprint(camera, 25, 25));
        var faceInFrontOfNoOne = Single(recording, TallWall, Footprint(camera, 28, 28, 1, 2));

        AssertCovers(faceInFront, hidden);
        AssertCovers(topInFront, hidden);
        AssertCovers(topOverThePlayer, player);
        Assert.IsLessThan(255, (int)faceInFront.Color.A, "The face in front of a watched hero is faded.");
        Assert.IsLessThan(255, (int)topInFront.Color.A, "The top in front of a watched hero is faded.");
        Assert.IsLessThan(255, (int)topOverThePlayer.Color.A, "The top over the player is faded.");
        Assert.AreEqual(255, (int)faceInFrontOfNoOne.Color.A, "A face in front of no one isn't faded.");
    }

    /// <summary>Each occupant stands on its footprint -- bottom on its bottom edge, centred across -- with its marks on it, after it.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void LargeCreatures_StandOnTheirFootprints_UnderTheirMarks(CameraSetting cameraSetting)
    {
        var (recording, camera, walls) = Record(Scene.LargeCreatureBesideWalls, cameraSetting);

        var brute = SpriteStandingOn(recording, camera, Brute, 23, 24, 3, 3);
        Assert.AreEqual(Footprint(camera, 23, 24, 3, 3), brute.Bounds, "A sprite the footprint's size fills it.");
        var carcass = SpriteStandingOn(recording, camera, Carcass, 27, 25, 2, 2);
        Assert.AreEqual(SpriteDrawMode.Desaturate, carcass.Style.Mode, "A corpse is drawn without colour.");
        var chest = SpriteStandingOn(recording, camera, Chest, 28, 22);

        var bruteFootprint = Footprint(camera, 23, 24, 3, 3);
        AssertDrawnAfterAndInside(recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.Fill && draw.Bounds.Height <= 4 && draw.Order > 0), brute, bruteFootprint, "health bar");
        var dodge = recording.Draws.Single(static draw => draw.Kind == RecordedDrawKind.Fill && draw.Style.Mode == SpriteDrawMode.FadeInward);
        Assert.AreEqual(bruteFootprint, dodge.Bounds, "The dodge glow is around the dodging creature.");
        Assert.IsGreaterThan(brute.Order, dodge.Order);
        var charging = SpritesNamed(recording, Fireball).Single();
        Assert.IsGreaterThan(brute.Order, charging.Order);
        Assert.AreEqual(bruteFootprint.Top, charging.Bounds.Bottom, "What a creature charges is shown on top of it.");
        Assert.IsTrue(bruteFootprint.Left <= charging.Bounds.Left && charging.Bounds.Right <= bruteFootprint.Right);

        var lootBag = SpritesNamed(recording, LootBag).Single(bag => Footprint(camera, 28, 22).Contains(bag.Bounds));
        Assert.IsGreaterThan(chest.Order, lootBag.Order, "The loot mark is drawn over its container.");

        var glyph = recording.Draws.Single(static draw => draw.Kind == RecordedDrawKind.Text && draw.Text == "G");
        Assert.AreEqual(camera.FootprintOnScreen(new Point(25, 28), new Point(2, 2)).GroundRowY, glyph.Style.GroundRowY, 0.5f, "A creature with no sprite shows its glyph, lit along its own footprint's ground row.");
        Assert.IsGreaterThan(SpritesNamed(recording, Floor).Max(static floor => floor.Order), glyph.Order);

        Assert.IsTrue(walls.ContainsKey(new Point(26, 23)));
        Single(recording, TallWall, Footprint(camera, 26, 22, 1, 2));
    }

    /// <summary>Tiny occupants share their tile's small grid, none outside it; a phasing one stands on its footprint, see-through.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void TinyAndPhasing_StayOnTheirTiles(CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.TinyOccupants, cameraSetting);

        var crowdedTile = Footprint(camera, 24, 24);
        var crowd = recording.Draws.Where(draw => (NameOf(draw) == Imp || draw.Text == "i") && crowdedTile.Contains(draw.Kind == RecordedDrawKind.Text ? draw.PositionPoint : draw.Bounds.Center)).ToList();
        Assert.IsTrue(crowd.Count is > 1 and <= 9, $"A tile shows at most nine tiny occupants, here {crowd.Count}.");
        Assert.IsTrue(SpritesNamed(recording, Imp).Where(imp => crowdedTile.Intersects(imp.Bounds)).All(imp => crowdedTile.Contains(imp.Bounds)), "A tiny occupant stays inside its tile.");
        var alone = SpritesNamed(recording, Imp).Single(imp => imp.Bounds.Intersects(Footprint(camera, 26, 24)));
        Assert.IsTrue(Footprint(camera, 26, 24).Contains(alone.Bounds));
        Assert.IsLessThan(Footprint(camera, 26, 24).Width, alone.Bounds.Width, "A tiny occupant is drawn small even alone.");

        var phasingHero = SpriteStandingOn(recording, camera, Hero, 25, 26);
        var phasingBrute = SpriteStandingOn(recording, camera, Brute, 23, 27, 2, 2);
        Assert.IsLessThan(255, (int)phasingHero.Color.A);
        Assert.IsLessThan(255, (int)phasingBrute.Color.A);
    }

    /// <summary>Only a shadow shows what flies over the ground, one per tile it covers, after what stands in its row; what is underground shows as a mark on its tile.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void Flyers_CastShadows_OnTheirTiles(CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.FlyingShadow, cameraSetting);

        var shadows = recording.Draws.Where(static draw => NameOf(draw) == ShadowPiece).ToList();
        Point[] flyingTiles = [new(24, 24), new(25, 25), new(26, 25), new(25, 26), new(26, 26)];
        CollectionAssert.AreEquivalent(flyingTiles.Select(tile => Footprint(camera, tile.X, tile.Y)).ToList(), shadows.Select(static shadow => shadow.Bounds).ToList());
        Assert.IsTrue(shadows.All(static shadow => shadow.Style.Mode == SpriteDrawMode.Shadow));
        Assert.IsEmpty(SpritesNamed(recording, Bat).ToList(), "A flyer isn't drawn while the ground is shown.");

        var heroUnderTheBat = SpriteStandingOn(recording, camera, Hero, 25, 25);
        var shadowOnTheHero = shadows.Single(shadow => shadow.Bounds == Footprint(camera, 25, 25));
        Assert.IsGreaterThan(heroUnderTheBat.Order, shadowOnTheHero.Order, "A shadow falls on what stands in its row.");

        var heroOverTheImp = SpriteStandingOn(recording, camera, Hero, 22, 27);
        var belowMark = recording.Draws.Single(static draw => draw.Kind == RecordedDrawKind.Text && draw.Text == "v");
        Assert.IsTrue(Footprint(camera, 22, 27).Contains(belowMark.PositionPoint));
        Assert.IsGreaterThan(heroOverTheImp.Order, belowMark.Order);
    }

    /// <summary>A ground mark is under its tiles: after the floors and wall faces, before the walls' tops and whoever stands there.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void GroundMarks_LieUnderWhatStands(CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.GroundMarks, cameraSetting);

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

    /// <summary>A line runs from one footprint's centre to the next on the ground, and an outline's four edges lie on its footprint; both are drawn unlit, after the floors and wall faces and before the walls' tops and whoever stands there.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void GroundLinesAndOutlines_JoinFootprintCentres_AndEdgeTheirFootprint_UnderWhatStands(CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.GroundLines, cameraSetting);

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

    /// <summary>What stands in the world -- floors, walls and their tops, creatures, corpses, a glyph, shadows -- is drawn in the light; the cues drawn over it -- health bars, loot and charging badges, ground rings, the dodge glow -- never are.</summary>
    [TestMethod]
    [DynamicData(nameof(Cases))]
    public void TheWorldIsDrawnInTheLight_AndTheCuesOverItAreNot(Scene scene, CameraSetting cameraSetting)
    {
        var (recording, _, _) = Record(scene, cameraSetting);
        string[] cues = [LootBag, Fireball];

        var world = recording.Draws.Where(draw => draw.Kind == RecordedDrawKind.Sprite && NameOf(draw) is { Length: > 0 } name && !cues.Contains(name)).ToList();
        Assert.IsNotEmpty(world);
        Assert.IsTrue(world.All(static draw => draw.Style.LitByLight), $"Unlit: {string.Join(", ", world.Where(static draw => !draw.Style.LitByLight).Select(NameOf).Distinct())}.");
        Assert.IsTrue(recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.Text && draw.Text == "G").All(static draw => draw.Style.LitByLight), "A creature's glyph is in the light.");

        var cueDraws = recording.Draws.Where(draw =>
            (draw.Kind == RecordedDrawKind.Sprite && cues.Contains(NameOf(draw))) ||
            draw.Texture == GroundRing ||
            (draw.Kind == RecordedDrawKind.Fill && draw.Order > 0 && (draw.Bounds.Height <= 4 || draw.Style.Mode == SpriteDrawMode.FadeInward)));
        Assert.IsTrue(cueDraws.All(static draw => !draw.Style.LitByLight), "No cue is darkened.");
    }

    /// <summary>An entity the sight can't see -- no tile of its footprint seen -- is not drawn, nor any of its marks, while the ground under it is.</summary>
    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void AnEntityTheSightCannotSee_IsNotDrawn_NorItsMarks(CameraSetting cameraSetting)
    {
        var (recording, camera, _) = Record(Scene.LargeCreatureBesideWalls, cameraSetting, sightOver: static map => new SightSeeingOnly(map.GetBlockingEntityId(new Vector3Int(28, 22, Ground))));

        Assert.IsEmpty(SpritesNamed(recording, Brute), "The brute isn't seen.");
        Assert.IsEmpty(SpritesNamed(recording, Carcass), "Nor is the carcass.");
        Assert.IsEmpty(SpritesNamed(recording, Fireball), "Nor what the brute charges.");
        Assert.IsFalse(recording.Draws.Any(static draw => draw.Kind == RecordedDrawKind.Fill && draw.Style.Mode == SpriteDrawMode.FadeInward), "Nor its dodge glow.");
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

    /// <summary>The one sprite named spriteName standing on the footprint: its bottom on the footprint's bottom edge, centred across it.</summary>
    private static RecordedDraw SpriteStandingOn(MapDrawRecording recording, TileMapCamera camera, string spriteName, int x, int y, int columns = 1, int rows = 1)
    {
        var footprint = Footprint(camera, x, y, columns, rows);
        var standing = SpritesNamed(recording, spriteName)
            .Where(draw => draw.Bounds.Bottom == footprint.Bottom && Math.Abs(draw.Bounds.Center.X - footprint.Center.X) <= 1)
            .ToList();
        Assert.HasCount(1, standing, $"One {spriteName} stands on {footprint}.");
        return standing[0];
    }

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

    private static void AssertDrawnAfterAndInside(IEnumerable<RecordedDraw> marks, RecordedDraw owner, Rectangle footprint, string what)
    {
        var mark = marks.First(draw => draw.Bounds.Top == footprint.Top && footprint.Left <= draw.Bounds.Left && draw.Bounds.Right <= footprint.Right);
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

        if (source.Y / CellPixels == ShadowRow)
        {
            return ShadowPiece;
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
    [DynamicData(nameof(Scenes))]
    public void SwitchingTheProjection_DrawsWhatStartingWithItDraws(Scene scene)
    {
        var startedWithIt = Record(scene, CameraSetting.GameScale, map => CameraFor(map, new StretchedThreeQuarterProjection()), drawsBeforeSwitch: false).Recording.Text;
        var switchedToIt = Record(scene, CameraSetting.GameScale, map => CameraFor(map, GameMapView.Projection), drawsBeforeSwitch: true).Recording.Text;

        Assert.AreEqual(startedWithIt, switchedToIt);
    }

    public static IEnumerable<object[]> CameraSettings => Enum.GetValues<CameraSetting>().Select(cameraSetting => new object[] { cameraSetting });

    public static IEnumerable<object[]> Scenes => Enum.GetValues<Scene>().Select(scene => new object[] { scene });

    public static IEnumerable<object[]> Cases =>
        from scene in Enum.GetValues<Scene>()
        from cameraSetting in Enum.GetValues<CameraSetting>()
        select new object[] { scene, cameraSetting };

    private static (MapDrawRecording Recording, TileMapCamera Camera, Dictionary<Point, string> Walls) Record(Scene scene, CameraSetting cameraSetting, Func<FakeMapView, TileMapCamera>? cameraOver = null, bool drawsBeforeSwitch = false, Func<FakeMapView, IMapSight>? sightOver = null)
    {
        var sprites = new SpriteManifestResolver(SpriteManifest.FromEntries(Entries(), TestSpriteSheets.Of(TestSpriteSheets.Sheet(SheetPath)), ThreeQuarterProjection.ViewReachBox));
        var sheetTexture = MapDrawRecording.TextureStandIn();
        sprites.TryGetFirst(SpriteManifestEntry.IdFor(Floor), out var anySprite);
        anySprite.Sheet.Texture = sheetTexture;
        var groundRingTexture = MapDrawRecording.TextureStandIn();

        var map = new FakeMapView();
        var watched = new List<int>();
        var groundMarks = new List<MapGroundMark>();
        var walls = new Dictionary<Point, string>();
        Build(scene, map, watched, groundMarks, walls);

        var camera = cameraOver is null ? CameraFor(map, cameraSetting) : cameraOver(map);
        var auras = TestAuras.GlowOnlyCatalog();
        var auraView = TestAuraViews.Over(new AuraField(TestWorlds.Create(new Map(new Vector3Int(64, 64, 1))), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus()), auras);
        var renderer = new MapRenderer(map, auraView, sightOver?.Invoke(map) ?? FullMapSight.Instance, camera, new UiRenderService(), TestFonts.Shared, new SpriteSheetService(null, "Spritesheets", sprites));

        var recording = new MapDrawRecording();
        recording.NameTexture(sheetTexture, SheetPath);
        recording.NameTexture(groundRingTexture, GroundRing);
        if (drawsBeforeSwitch)
        {
            renderer.DrawInto(new MapDrawRecording(), Ground, watched, groundMarks, groundRingTexture);
            camera.SetProjection(new StretchedThreeQuarterProjection());
        }

        recording.Add($"Camera scroll ({camera.CurrentScrollPosition.X}, {camera.CurrentScrollPosition.Y}) tile ({camera.CurrentTileSize.X}, {camera.CurrentTileSize.Y}) grid {camera.TileColumns}x{camera.TileRows} offset {MapDrawRecording.Format(camera.RenderPixelOffset)}");
        renderer.DrawInto(recording, Ground, watched, groundMarks, groundRingTexture);
        return (recording, camera, walls);
    }

    private static TileMapCamera CameraFor(FakeMapView map, ITileProjection projection)
    {
        var camera = new TileMapCamera(new MapViewTileArea(map), projection, GameMapView.TileScale);
        camera.Initialize(ViewSize);
        camera.CenterOn(new Point(ViewCentre.X, ViewCentre.Y));
        return camera;
    }

    private static TileMapCamera CameraFor(FakeMapView map, CameraSetting cameraSetting)
    {
        var camera = GameMapView.CameraOver(map);
        camera.Initialize(ViewSize);
        if (cameraSetting == CameraSetting.HalfScale)
        {
            camera.SetTileScale(18);
        }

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
        var shadows = new SpriteManifestEntry("Shadows", [.. Enumerable.Range(0, 16).Select(index => (SpriteManifestCell?)Cell(index, 6))], Linking: SpriteLinking.Cardinal) { Id = PresentationSpriteIds.Shadows };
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

        return [.. named.Select(entry => entry with { Id = SpriteManifestEntry.IdFor(entry.Name) }), shadows, lootBag];
    }

    private static SpriteManifestCell Cell(int column, int row, int ColumnSpan = 1, int RowSpan = 1) =>
        TestSpriteSheets.Cell(SheetPath, column, row, ColumnSpan, RowSpan);
}
