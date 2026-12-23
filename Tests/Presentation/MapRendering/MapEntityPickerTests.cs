using Engine.Events;
using Engine.Math;
using Game.Modules.Core.Components;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Presentation.MapRendering;
using Presentation.Rendering;
using Presentation.UI.ColorPalettes;
using SpriteFormat;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

/// <summary>The pointer picks the entity whose sprite is drawn under it, and the player shows through what covers them.</summary>
public abstract class MapEntityPickerTests(ITileProjection projection)
{
    private const string SheetPath = "figures.png";
    private const int Ground = (int)MapLayer.Ground;
    private const int CreatureColumn = 1;
    private const int PlayerColumn = 2;

    private readonly FakeMapView _map = new();
    private readonly TestEntitySteps _steps = new();
    private MapEntityMotion _motion = null!;
    private IMapSight _sight = FullMapSight.Instance;
    private TileMapCamera _camera = null!;
    private Texture2D _texture = null!;
    private MapRenderer? _renderer;

    [TestInitialize]
    public void CreateMotion()
    {
        _motion = new MapEntityMotion(_steps);
        _map.AddFloors(0, 0, 60, 60, "floor");
    }

    private MapRenderer Renderer => _renderer ??= CreateRenderer();

    private int AddCreature(int x, int y, string sprite = "creature")
    {
        var creature = _map.AddBlocking(x, y, layer: Ground);
        _map.SetVisual(creature, new EntityVisualView(SpriteManifestEntry.IdFor(sprite), 0, "?", Color.White, IsDead: false));
        return creature;
    }

    private int AddPlayer(int x, int y) => _map.PlayerEntityId = AddCreature(x, y, "player");

    private MapRenderer CreateRenderer()
    {
        static SpriteManifestEntry Entry(string name, int column) => new(name, [TestSpriteSheets.Cell(SheetPath, column, 0)], PixelsPerTile: 8) { Id = SpriteManifestEntry.IdFor(name) };
        var manifest = SpriteManifest.FromEntries([Entry("floor", 0), Entry("creature", CreatureColumn), Entry("player", PlayerColumn)], TestSpriteSheets.Of(SheetPath), projection.PlacementRules);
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
        return new MapRenderer(_map, auraView, _sight, _motion, _camera, new UiRenderService(), TestFonts.Shared, new SpriteSheetService(null, "Spritesheets", sprites));
    }

    private List<RecordedDraw> DrawnFigures(params int[] watched)
    {
        var recording = new MapDrawRecording();
        var renderer = Renderer;
        recording.NameTexture(_texture, SheetPath);
        renderer.DrawInto(recording, Ground, [.. watched], [], MapDrawRecording.TextureStandIn());
        return [.. recording.Draws.Where(static draw => draw.Kind == RecordedDrawKind.Sprite && draw.Texture == SheetPath && ColumnOf(draw) != 0)];
    }

    private static int ColumnOf(RecordedDraw draw) => draw.Source!.Value.X / draw.Source.Value.Width;

    private bool TryPick(Point point, out MapEntityPick pick, MapPickTarget target = MapPickTarget.Anything) =>
        Renderer.EntityPicker.TryPick(point, Vector2.Zero, Ground, target, out pick);

    private static Point TopOf(Rectangle area) => new(area.Center.X, area.Top + 2);

    [TestMethod]
    public void TheTopOfATallSprite_PicksWhatStandsBelow_NotTheTileBehind()
    {
        var creature = AddCreature(25, 25);
        var top = TopOf(DrawnFigures().Single().Bounds);
        Assert.IsTrue(_camera.TryGetHoveredTile(top, Vector2.Zero, out var groundTile));
        Assert.AreNotEqual(new Point(25, 25), groundTile, "The sprite must reach over another tile for this to test anything.");

        Assert.IsTrue(TryPick(top, out var pick));

        Assert.AreEqual(creature, pick.EntityId);
        Assert.AreEqual(new Vector3Int(25, 25, Ground), pick.Tile);
    }

    /// <summary>A sprite standing at the map's edge reaches over ground that is off the map.</summary>
    [TestMethod]
    public void OffTheMap_ASpriteReachingOverIt_IsStillPicked()
    {
        var creature = AddCreature(0, 0);
        _ = Renderer;
        _camera.CenterOn(new Point(0, 0));
        var top = TopOf(DrawnFigures().Single().Bounds);
        Assert.IsFalse(_camera.TryGetHoveredTile(top, Vector2.Zero, out _));

        Assert.IsTrue(TryPick(top, out var pick));

        Assert.AreEqual(creature, pick.EntityId);
    }

    [TestMethod]
    public void BesideEverySprite_NothingIsPicked()
    {
        AddCreature(25, 25);
        var area = DrawnFigures().Single().Bounds;

        Assert.IsFalse(TryPick(new Point(area.Right + 2, area.Center.Y), out _));
        Assert.IsFalse(TryPick(new Point(area.Center.X, area.Top - 3), out _));
    }

    [TestMethod]
    public void WhereTwoSpritesOverlap_TheOneInFrontIsPicked()
    {
        AddCreature(25, 25);
        var inFront = AddCreature(26, 26);
        var draws = DrawnFigures();
        var overlap = Rectangle.Intersect(draws[0].Bounds, draws[1].Bounds);
        Assert.IsFalse(overlap.IsEmpty);

        Assert.IsTrue(TryPick(overlap.Center, out var pick));

        Assert.AreEqual(inFront, pick.EntityId);
    }

    [TestMethod]
    public void WhatThePlayerCannotSee_IsPickedThrough()
    {
        var behind = AddCreature(25, 25);
        AddCreature(26, 26);
        var overlap = Rectangle.Intersect(DrawnFigures()[0].Bounds, DrawnFigures()[1].Bounds);

        Renderer.Sight = new TestMapSight([behind]);

        Assert.IsTrue(TryPick(overlap.Center, out var pick));
        Assert.AreEqual(behind, pick.EntityId);
    }

    [TestMethod]
    public void APress_PicksThroughThePlayer()
    {
        var player = AddPlayer(25, 25);
        var center = DrawnFigures().Single().Bounds.Center;

        Assert.IsTrue(TryPick(center, out var pick));
        Assert.AreEqual(player, pick.EntityId);
        Assert.IsFalse(TryPick(center, out _, MapPickTarget.AnythingButPlayer));
    }

    [TestMethod]
    public void ASlidingCreature_IsPickedWhereItIsDrawn()
    {
        var creature = AddCreature(26, 25);
        _ = Renderer;
        _steps.Advance(TestEntitySteps.Move(creature, 25, 25, 26, 25, Ground));
        _motion.Update(FullMapSight.Instance, _camera);
        var sliding = DrawnFigures().Single().Bounds;

        Assert.IsTrue(TryPick(sliding.Center, out var pick));
        Assert.AreEqual(new Vector3Int(26, 25, Ground), pick.Tile);
    }

    [TestMethod]
    public void AGlyph_IsPickedByItsFootprint()
    {
        var creature = _map.AddBlocking(25, 25, new Vector2Byte(2, 2), Ground);
        _map.SetVisual(creature, new EntityVisualView(null, 0, "?", Color.White, IsDead: false));
        _ = Renderer;

        Assert.IsTrue(TryPick(ScreenPointOf(26.5f, 26.5f), out var pick));
        Assert.AreEqual(new Vector3Int(26, 26, Ground), pick.Tile);
        Assert.IsFalse(TryPick(ScreenPointOf(27.5f, 26.5f), out _));
    }

    [TestMethod]
    public void EachTinyOccupant_IsPickedInItsOwnPartOfTheTile()
    {
        int[] tinies = [.. Enumerable.Range(0, 4).Select(_ => _map.AddNonBlocking(25, 25, new Vector2Byte(1, 1), NonBlockingKind.Tiny, layer: Ground))];
        foreach (var tiny in tinies)
        {
            _map.SetVisual(tiny, new EntityVisualView(SpriteManifestEntry.IdFor("creature"), 0, "?", Color.White, IsDead: false));
        }

        _ = Renderer;

        Assert.IsTrue(TryPick(ScreenPointOf(25.5f, 25.16f), out var second));
        Assert.AreEqual(tinies[1], second.EntityId);
        Assert.IsTrue(TryPick(ScreenPointOf(25.16f, 25.5f), out var fourth));
        Assert.AreEqual(tinies[3], fourth.EntityId);
        Assert.IsFalse(TryPick(ScreenPointOf(25.83f, 25.83f), out _));
    }

    [TestMethod]
    public void ThePlayer_ShowsThroughWhatStandsInFront_AndOnlyThen()
    {
        var player = AddPlayer(25, 25);
        Assert.HasCount(1, DrawnFigures(player), "In the open they are drawn once.");

        AddCreature(26, 26);
        var draws = DrawnFigures(player);

        Assert.HasCount(3, draws);
        var silhouette = draws[^1];
        Assert.AreEqual(PlayerColumn, ColumnOf(silhouette));
        Assert.AreEqual(SpriteDrawMode.Silhouette, silhouette.Style.Mode);
        Assert.AreEqual(draws[0].Bounds, silhouette.Bounds);
        Assert.AreEqual(MapPointerPalette.PlayerSilhouetteColor * MapPointerPalette.SilhouetteOpacity, silhouette.Color);
    }

    private Point ScreenPointOf(float x, float y)
    {
        var point = _camera.TileToScreen(new Vector2(x, y));
        return new Point((int)MathF.Round(point.X), (int)MathF.Round(point.Y));
    }
}

[TestClass]
[DoNotParallelize]
public sealed class MapEntityPickerIsometricTests() : MapEntityPickerTests(new IsometricProjection());

[TestClass]
[DoNotParallelize]
public sealed class MapEntityPickerThreeQuarterTests() : MapEntityPickerTests(new ThreeQuarterProjection());
