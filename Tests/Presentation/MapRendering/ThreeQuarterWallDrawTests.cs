using Engine.Events;
using Engine.Math;
using Game.Content;
using Game.Modules.Core.Components;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Presentation.MapRendering;
using Presentation.Rendering;
using SpriteFormat;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

/// <summary>A 3/4 room of walls with faces and tops: what is cut low for the player, what fades, what shows through, which walls are shown and where torches hang -- what IsometricWallDrawTests checks of slabs.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ThreeQuarterWallDrawTests
{
    private const string SheetPath = "walls.png";
    private const int Ground = (int)MapLayer.Ground;
    private const int CellPixels = 16;
    private const int FirstRoomTile = 23;
    private const int LastRoomTile = 27;
    private const int FaceColumn = 0;
    private const int TopColumn = 1;
    private const int FloorColumn = 2;
    private const int HeroColumn = 3;
    private const int TorchColumn = 4;

    private readonly FakeMapView _map = new();
    private readonly List<int> _watched = [];
    private RoomSight _sight = new();
    private TileMapCamera _camera = null!;
    private MapRenderer? _renderer;
    private Texture2D _texture = null!;

    private void BuildRoom()
    {
        _map.AddFloors(0, 0, 60, 60, "floor");
        for (var along = FirstRoomTile - 1; along <= LastRoomTile + 1; along++)
        {
            _map.AddWall(along, FirstRoomTile - 1, "wall");
            _map.AddWall(along, LastRoomTile + 1, "wall");
            _map.AddWall(FirstRoomTile - 1, along, "wall");
            _map.AddWall(LastRoomTile + 1, along, "wall");
        }
    }

    private int AddHero(int x, int y, bool isPlayer)
    {
        var hero = _map.AddBlocking(x, y, layer: Ground);
        _map.SetVisual(hero, new EntityVisualView(SpriteManifestEntry.IdFor("hero"), 0, "?", Color.White, IsDead: false));
        _watched.Add(hero);
        if (isPlayer)
        {
            _map.PlayerEntityId = hero;
        }

        return hero;
    }

    private void AddTorch(int x, int y)
    {
        var torch = _map.AddNonBlocking(x, y, new Vector2Byte(1, 1), NonBlockingKind.None, layer: Ground);
        _map.SetVisual(torch, new EntityVisualView(BuiltInSpriteIds.WallTorch, 0, "!", Color.Orange, IsDead: false));
    }

    private List<RecordedDraw> Draw()
    {
        _renderer ??= CreateRenderer();
        var recording = new MapDrawRecording();
        recording.NameTexture(_texture, SheetPath);
        _renderer.DrawInto(recording, Ground, _watched, [], MapDrawRecording.TextureStandIn());
        return [.. recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.Sprite && draw.Texture == SheetPath)];
    }

    private MapRenderer CreateRenderer()
    {
        static SpriteManifestCell Cell(int column) => TestSpriteSheets.Cell(SheetPath, column, 0);
        var projection = new ThreeQuarterProjection();
        SpriteManifestEntry[] entries =
        [
            new("wall", [Cell(FaceColumn)], Top: new SpriteManifestPart([.. Enumerable.Repeat<SpriteManifestCell?>(Cell(TopColumn), 16)], Linking: SpriteLinking.Cardinal)) { Id = SpriteManifestEntry.IdFor("wall") },
            new("floor", [Cell(FloorColumn)]) { Id = SpriteManifestEntry.IdFor("floor") },
            new("hero", [Cell(HeroColumn)], PixelsPerTile: 16) { Id = SpriteManifestEntry.IdFor("hero") },
            new("torch", [Cell(TorchColumn)], PixelsPerTile: 16) { Id = BuiltInSpriteIds.WallTorch },
        ];
        var manifest = SpriteManifest.FromEntries(entries, TestSpriteSheets.Of(SheetPath), projection.PlacementRules);
        Assert.IsEmpty(manifest.Problems);
        var sprites = new SpriteManifestResolver(manifest);
        _texture = MapDrawRecording.TextureStandIn();
        sprites.TryGetFirst(SpriteManifestEntry.IdFor("floor"), out var anySprite);
        anySprite.Sheet.Texture = _texture;

        _camera = new TileMapCamera(new MapViewTileArea(_map), projection, 64);
        _camera.Initialize(new Vector2(1000, 800));
        _camera.CenterOn(new Point(25, 25));
        var auras = TestAuras.GlowOnlyCatalog();
        var auraView = TestAuraViews.Over(new Game.Modules.Auras.AuraField(TestWorlds.Create(new Map(new Vector3Int(64, 64, 1))), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus()), auras);
        return new MapRenderer(_map, auraView, _sight, MapEntityMotion.None, _camera, new UiRenderService(), TestFonts.Shared, new SpriteSheetService(null, "Spritesheets", sprites));
    }

    private List<RecordedDraw> On(List<RecordedDraw> draws, int column, int x, int y)
    {
        var tile = _camera.FootprintOnScreen(new Point(x, y), new Point(1, 1)).Bounds;
        return [.. draws.Where(draw => draw.Source!.Value.X / CellPixels == column && draw.Bounds == tile)];
    }

    [TestMethod]
    public void WhileThePlayerSeesTheRoom_ItsNearWallIsCut_AndItsFarOneStands()
    {
        BuildRoom();
        _sight.PlayerSeesTheRoom = true;

        var draws = Draw();

        Assert.HasCount(1, On(draws, TopColumn, 25, LastRoomTile + 1), "The near wall's top lies on its own tile.");
        Assert.IsEmpty(On(draws, TopColumn, 25, LastRoomTile), "Nothing covers the floor before it.");
        Assert.HasCount(1, On(draws, TopColumn, 25, FirstRoomTile - 2), "The far wall stands.");
        Assert.HasCount(1, On(draws, FaceColumn, 25, FirstRoomTile - 1), "Its face shows.");
    }

    [TestMethod]
    public void WithNoOneInTheRoom_ItsNearWallStands()
    {
        BuildRoom();

        Assert.HasCount(1, On(Draw(), TopColumn, 25, LastRoomTile));
    }

    [TestMethod]
    public void AWallHidingThePlayer_IsCut_AndStandsAgainOnceTheyHaveGone()
    {
        BuildRoom();
        var player = AddHero(25, LastRoomTile, isPlayer: true);
        var draws = Draw();
        Assert.IsEmpty(On(draws, TopColumn, 25, LastRoomTile));
        Assert.HasCount(1, On(draws, HeroColumn, 25, LastRoomTile), "Nothing covers them, so no silhouette.");

        _map.MoveBlocking(player, 25, FirstRoomTile);

        Assert.HasCount(1, On(Draw(), TopColumn, 25, LastRoomTile));
    }

    [TestMethod]
    public void AWallHidingAnotherWatchedEntity_Fades_AndTheyShowThroughIt()
    {
        BuildRoom();
        AddHero(25, LastRoomTile, isPlayer: false);

        var draws = Draw();

        var top = On(draws, TopColumn, 25, LastRoomTile);
        Assert.HasCount(2, top, "The top, then the mask it makes for the silhouette.");
        Assert.IsLessThan(255, (int)top[0].Color.A);
        Assert.AreEqual(SpriteDrawMode.SilhouetteMask, top[1].Style.Mode);
        var heroes = On(draws, HeroColumn, 25, LastRoomTile);
        Assert.HasCount(2, heroes);
        Assert.AreEqual(SpriteDrawMode.Silhouette, heroes[^1].Style.Mode);
    }

    [TestMethod]
    public void AWallNeverExplored_ShowsNoLivePiece()
    {
        BuildRoom();
        Assert.HasCount(1, On(Draw(), TopColumn, 25, LastRoomTile));

        _renderer = null;
        _sight = new RoomSight { Unexplored = new Point(25, LastRoomTile + 1) };
        var draws = Draw();

        Assert.IsEmpty(On(draws, TopColumn, 25, LastRoomTile));
        Assert.HasCount(1, On(draws, TopColumn, 26, LastRoomTile), "The wall beside it still shows.");
    }

    [TestMethod]
    public void ATorch_HangsOnTheFaceNorthOfIt_AndStandsOnItsTileElsewhere()
    {
        BuildRoom();
        AddTorch(25, FirstRoomTile);
        AddTorch(FirstRoomTile, 25);

        var draws = Draw();

        Assert.HasCount(1, On(draws, TorchColumn, 25, FirstRoomTile - 1), "On the north wall's face.");
        Assert.IsEmpty(On(draws, TorchColumn, 25, FirstRoomTile));
        Assert.HasCount(1, On(draws, TorchColumn, FirstRoomTile, 25), "A west wall turns no face to the viewer.");
    }

    [TestMethod]
    public void AWallCutLow_TakesTheTorchOnItAway()
    {
        BuildRoom();
        AddTorch(25, LastRoomTile + 2);
        Assert.HasCount(1, On(Draw(), TorchColumn, 25, LastRoomTile + 1));

        AddHero(25, LastRoomTile, isPlayer: true);

        Assert.IsEmpty(On(Draw(), TorchColumn, 25, LastRoomTile + 1));
    }

    private sealed class RoomSight : IMapSight
    {
        public bool PlayerSeesTheRoom { get; set; }

        public Point? Unexplored { get; init; }

        public int Version => 0;

        public float SeenLightLevel => 0.1f;

        public bool CanSee(int entityId) => true;

        public MapTileSight At(int x, int y, int layer) => Unexplored == new Point(x, y) ? MapTileSight.Unexplored : MapTileSight.FullyLit;

        public bool IsInPlayersView(int x, int y, int layer) =>
            PlayerSeesTheRoom && x is >= FirstRoomTile and <= LastRoomTile && y is >= FirstRoomTile and <= LastRoomTile;
    }
}
