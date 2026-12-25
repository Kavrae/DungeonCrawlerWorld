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

/// <summary>An isometric room of slab walls: which pieces stand around it, what they cover, which are cut for the player, and where its torches hang.</summary>
[TestClass]
[DoNotParallelize]
public sealed class IsometricWallDrawTests
{
    private const string SheetPath = "walls.png";
    private const int Ground = (int)MapLayer.Ground;
    private const int CellPixels = 16;
    private const int FirstRoomTile = 23;
    private const int LastRoomTile = 27;
    private const int FloorColumn = 10;
    private const int HeroColumn = 11;
    private const int TorchColumn = 12;
    private const int MirroredTorchColumn = 13;

    private readonly FakeMapView _map = new();
    private readonly List<int> _watched = [];
    private IMapSight _sight = new SightOfAdminMode { PlayerSeesTheRoom = true };
    private TileMapCamera _camera = null!;
    private MapRenderer? _renderer;
    private Texture2D _texture = null!;
    private SpriteSheet _sheet = null!;

    private void BuildRoom()
    {
        _map.AddFloors(0, 0, 60, 60, "floor");
        for (var along = FirstRoomTile - 1; along <= LastRoomTile + 1; along++)
        {
            _map.AddWall(along, FirstRoomTile - 1, "edges");
            _map.AddWall(along, LastRoomTile + 1, "edges");
            _map.AddWall(FirstRoomTile - 1, along, "edges");
            _map.AddWall(LastRoomTile + 1, along, "edges");
        }
    }

    private int AddHero(int x, int y, bool isPlayer, int size = 1)
    {
        var hero = _map.AddBlocking(x, y, new Vector2Byte((byte)size, (byte)size), layer: Ground);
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

    /// <summary>One frame, by the same renderer each time.</summary>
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
        SpriteManifestEntry[] entries =
        [
            new("edges", [.. Enumerable.Range(0, 6).Select(static slot => (SpriteManifestCell?)Cell(slot))], PixelsPerTile: 8, Linking: SpriteLinking.Edges) { Id = SpriteManifestEntry.IdFor("edges") },
            new("floor", [Cell(FloorColumn)]) { Id = SpriteManifestEntry.IdFor("floor") },
            new("hero", [Cell(HeroColumn)], PixelsPerTile: 16) { Id = SpriteManifestEntry.IdFor("hero") },
            new("torch", [Cell(TorchColumn)], PixelsPerTile: 16) { Id = BuiltInSpriteIds.WallTorch },
            new("mirrored torch", [Cell(MirroredTorchColumn)], PixelsPerTile: 16) { Id = PresentationSpriteIds.WallTorchMirrored },
        ];
        var manifest = SpriteManifest.FromEntries(entries, TestSpriteSheets.Of(SheetPath), new IsometricProjection().PlacementRules);
        Assert.IsEmpty(manifest.Problems);
        var sprites = new SpriteManifestResolver(manifest);
        _texture = MapDrawRecording.TextureStandIn();
        sprites.TryGetFirst(SpriteManifestEntry.IdFor("floor"), out var anySprite);
        anySprite.Sheet.Texture = _texture;
        _sheet = anySprite.Sheet;

        _camera = new TileMapCamera(new MapViewTileArea(_map), new IsometricProjection(), 64);
        _camera.Initialize(new Vector2(1000, 800));
        _camera.CenterOn(new Point(25, 25));
        var auras = TestAuras.GlowOnlyCatalog();
        var auraView = TestAuraViews.Over(new Game.Modules.Auras.AuraField(TestWorlds.Create(new Map(new Vector3Int(64, 64, 1))), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus()), auras);
        return new MapRenderer(_map, auraView, _sight, MapEntityMotion.None, _camera, new UiRenderService(), TestFonts.Shared, new SpriteSheetService(null, "Spritesheets", sprites));
    }

    private static int ColumnOf(RecordedDraw draw) => draw.Source!.Value.X / CellPixels;

    /// <summary>The pieces drawn with their pivot, the bottom centre of the picture, at the south corner (x, y).</summary>
    private List<RecordedDraw> PiecesStandingAt(List<RecordedDraw> draws, float x, float y)
    {
        var corner = _camera.TileToScreen(new Vector2(x, y));
        return [.. draws.Where(draw => ColumnOf(draw) < 6 && Math.Abs(draw.Bounds.Center.X - corner.X) <= 1.5f && Math.Abs(draw.Bounds.Bottom - corner.Y) <= 1.5f)];
    }

    [TestMethod]
    public void WithoutItsSheet_EveryFloorAndWall_ShowsItsGlyph()
    {
        _map.AddFloors(0, 0, 60, 60, "floor");
        _renderer = CreateRenderer();
        _sheet.Texture = null;
        var openGround = Glyphs();
        _map.AddWall(25, 25, "edges");
        _renderer.InvalidateTerrain();

        var withAWall = Glyphs();

        Assert.IsNotEmpty(openGround, "Floors show their glyphs.");
        Assert.HasCount(openGround.Count, withAWall, "The wall's glyph takes its floor's place.");
        Assert.IsEmpty(Draw(), "No sprite is drawn.");

        List<RecordedDraw> Glyphs()
        {
            var recording = new MapDrawRecording();
            _renderer!.DrawInto(recording, Ground, _watched, [], MapDrawRecording.TextureStandIn());
            return [.. recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.Text)];
        }
    }

    [TestMethod]
    public void ARoom_HasTallWallsOnItsFarSides_AndCutOnesOnItsNear()
    {
        BuildRoom();

        var draws = Draw();

        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXTall, ColumnOf(PiecesStandingAt(draws, 26, FirstRoomTile).Single()), "north wall");
        Assert.AreEqual(SpriteLinks.EdgeSlabAlongYTall, ColumnOf(PiecesStandingAt(draws, FirstRoomTile, 26).Single()), "west wall");
        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXCut, ColumnOf(PiecesStandingAt(draws, 26, LastRoomTile + 1.25f).Single()), "south wall");
        Assert.AreEqual(SpriteLinks.EdgeSlabAlongYCut, ColumnOf(PiecesStandingAt(draws, LastRoomTile + 1.25f, 26).Single()), "east wall");
        Assert.AreEqual(SpriteLinks.EdgePillarTall, ColumnOf(PiecesStandingAt(draws, FirstRoomTile, FirstRoomTile).Single()), "far corner");
        Assert.AreEqual(SpriteLinks.EdgePillarCut, ColumnOf(PiecesStandingAt(draws, LastRoomTile + 1.25f, LastRoomTile + 1.25f).Single()), "near corner");
    }

    [TestMethod]
    public void AWallInFrontOfThePlayer_IsCut_AndTheOneBehindStaysTall()
    {
        BuildRoom();
        AddHero(25, LastRoomTile, isPlayer: true);

        var draws = Draw();

        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXCut, ColumnOf(PiecesStandingAt(draws, 26, LastRoomTile + 2).Single()), "The outer face in front of the player is cut.");
        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXTall, ColumnOf(PiecesStandingAt(draws, 26, FirstRoomTile).Single()), "The room's far wall stays tall.");
        Assert.IsTrue(draws.Where(static draw => ColumnOf(draw) < 6).All(static draw => draw.Color.A == 255), "Nothing fades for the player.");
    }

    [TestMethod]
    public void ThePlayerAgainstTheFarWall_LeavesItTall()
    {
        BuildRoom();
        AddHero(25, FirstRoomTile, isPlayer: true);

        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXTall, ColumnOf(PiecesStandingAt(Draw(), 26, FirstRoomTile).Single()));
    }

    [TestMethod]
    public void AWallInFrontOfAnotherWatchedEntity_FadesInsteadOfBeingCut()
    {
        BuildRoom();
        _sight = new SightOfAdminMode();
        AddHero(25, LastRoomTile, isPlayer: false);

        var slab = PiecesStandingAt(Draw(), 26, LastRoomTile + 2).Single(static draw => !draw.IsOfASilhouette);

        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXTall, ColumnOf(slab));
        Assert.IsLessThan(255, (int)slab.Color.A);
    }

    [TestMethod]
    public void ATorch_HangsMirroredOnANorthWall_PlainOnAWestWall_AndStandsPlainElsewhere()
    {
        BuildRoom();
        AddTorch(25, FirstRoomTile);
        Assert.AreEqual(MirroredTorchColumn, TorchColumns().Single());

        AddTorch(FirstRoomTile, 25);
        AddTorch(25, 25);
        CollectionAssert.AreEquivalent(new[] { MirroredTorchColumn, TorchColumn, TorchColumn }, TorchColumns());

        int[] TorchColumns() => [.. Draw().Select(ColumnOf).Where(static column => column is TorchColumn or MirroredTorchColumn)];
    }

    [TestMethod]
    public void AWallCutForThePlayer_TakesTheTorchOnItAway()
    {
        BuildRoom();
        AddHero(25, LastRoomTile, isPlayer: true);
        AddTorch(25, LastRoomTile + 2);
        AddTorch(23, FirstRoomTile);

        Assert.HasCount(1, Draw().Where(static draw => ColumnOf(draw) is TorchColumn or MirroredTorchColumn).ToList());
    }

    [TestMethod]
    public void AWallFacingAnUnexploredTile_DoesNotShowThatSide()
    {
        BuildRoom();
        _sight = new UnexploredBeyondTheRoom();

        var draws = Draw();

        Assert.IsEmpty(PiecesStandingAt(draws, 26, LastRoomTile + 2), "The outer face, seen by no one.");
        Assert.HasCount(1, PiecesStandingAt(draws, 26, FirstRoomTile), "The room's own far wall.");
    }

    [TestMethod]
    public void AWallCutForThePlayer_IsTallAgain_OnceTheyTeleportAway()
    {
        BuildRoom();
        _sight = new SightOfAdminMode();
        var player = AddHero(25, LastRoomTile, isPlayer: true);
        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXCut, ColumnOf(PiecesStandingAt(Draw(), 26, LastRoomTile + 2).Single()));

        _map.MoveBlocking(player, 25, FirstRoomTile);

        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXTall, ColumnOf(PiecesStandingAt(Draw(), 26, LastRoomTile + 2).Single()));
    }

    [TestMethod]
    public void ARoomsNearWalls_AreCutWhileThePlayerSeesIt_AndTallOnceTheyHaveLeft()
    {
        BuildRoom();
        var sight = new SightOfAdminMode { PlayerSeesTheRoom = true };
        _sight = sight;
        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXCut, ColumnOf(PiecesStandingAt(Draw(), 26, LastRoomTile + 1.25f).Single()));

        sight.PlayerSeesTheRoom = false;
        var draws = Draw();

        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXTall, ColumnOf(PiecesStandingAt(draws, 26, LastRoomTile + 1.25f).Single()), "south wall");
        Assert.AreEqual(SpriteLinks.EdgeSlabAlongYTall, ColumnOf(PiecesStandingAt(draws, LastRoomTile + 1.25f, 26).Single()), "east wall");
        Assert.AreEqual(SpriteLinks.EdgePillarTall, ColumnOf(PiecesStandingAt(draws, LastRoomTile + 1.25f, LastRoomTile + 1.25f).Single()), "near corner");
    }

    /// <summary>Walls running past the player's side, drawn after them where they reach nearer the viewer, hide nothing: the west wall beside them, the north wall beside them.</summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void WallsBesideThePlayer_StayTall(int size)
    {
        BuildRoom();
        _sight = new SightOfAdminMode();
        AddHero(FirstRoomTile, FirstRoomTile, isPlayer: true, size);

        var draws = Draw();

        for (var tile = FirstRoomTile; tile <= LastRoomTile; tile++)
        {
            Assert.AreEqual(SpriteLinks.EdgeSlabAlongYTall, ColumnOf(PiecesStandingAt(draws, FirstRoomTile, tile + 1).Single()), $"west wall at {tile}");
            Assert.AreEqual(SpriteLinks.EdgeSlabAlongXTall, ColumnOf(PiecesStandingAt(draws, tile + 1, FirstRoomTile).Single()), $"north wall at {tile}");
        }
    }

    [TestMethod]
    public void AWallCutOnOneSide_IsCutOnTheOther()
    {
        BuildRoom();
        _sight = new SightOfAdminMode { PlayerSeesTheRoom = true };

        var draws = Draw();

        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXCut, ColumnOf(PiecesStandingAt(draws, 26, LastRoomTile + 1.25f).Single()), "the side facing the room");
        Assert.AreEqual(SpriteLinks.EdgeSlabAlongXCut, ColumnOf(PiecesStandingAt(draws, 26, LastRoomTile + 2).Single()), "the side facing away");
    }

    /// <summary>A wall below the view that no picture of it reaches is planned by the walk and then dropped; every wall of the room in view keeps all its pieces.</summary>
    [TestMethod]
    public void AWallWhollyBelowTheView_IsNotDrawn_AndOneInViewKeepsEveryPiece()
    {
        BuildRoom();
        var roomOnly = Draw().Count;
        var belowTheView = _camera.TilePositionAt(new Point((int)_camera.ViewSize.X / 2, (int)_camera.ViewSize.Y + 7 * _camera.CurrentTileSize.Y), Vector2.Zero);
        var wall = new Point((int)belowTheView.X, (int)belowTheView.Y);
        _map.AddWall(wall.X, wall.Y, "edges");

        var draws = Draw();

        Assert.HasCount(roomOnly, draws);
        Assert.IsNotEmpty(PiecesStandingAt(draws, 26, LastRoomTile + 2));
    }

    /// <summary>Everything shown lit, as Admin Mode does, whatever the player themselves sees.</summary>
    private sealed class SightOfAdminMode : IMapSight
    {
        public bool PlayerSeesTheRoom { get; set; }

        public int Version => 0;

        public float SeenLightLevel => 0.1f;

        public bool CanSee(int entityId) => true;

        public MapTileSight At(int x, int y, int layer) => MapTileSight.FullyLit;

        public bool IsInPlayersView(int x, int y, int layer) =>
            PlayerSeesTheRoom && x is >= FirstRoomTile and <= LastRoomTile && y is >= FirstRoomTile and <= LastRoomTile;
    }

    private sealed class UnexploredBeyondTheRoom : IMapSight
    {
        public int Version => 0;

        public float SeenLightLevel => 0.1f;

        public bool CanSee(int entityId) => true;

        public MapTileSight At(int x, int y, int layer) =>
            x is >= FirstRoomTile - 1 and <= LastRoomTile + 1 && y is >= FirstRoomTile - 1 and <= LastRoomTile + 1 ? MapTileSight.FullyLit : MapTileSight.Unexplored;
    }
}
