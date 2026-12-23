using Engine.Math;
using Game.Terrain;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using SpriteFormat;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.TileMaps;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Presentation.UI.Details;

/// <summary>A 3x3 patch of a terrain as the map draws it: a floor's tiles each with its own variant, a structure's joined into one block over a dark floor, faces along its open south edge and every top raised above its face, or slabs on its open sides where the game's view draws walls as those.</summary>
/// <remarks>
/// Every tile is laid out by the game's projection (GameMapView) and drawn with SpriteFit.Fill, its sprite placed in tiles as the map places it (SpritePlacementMath). A
/// structure's masks are worked out from its neighbours inside the block, as MapTerrainCells works them out on the map.
/// A terrain with no sprite, or a sprite the manifest lacks, draws its glyph in each tile.
/// </remarks>
public sealed class TerrainSampleElement(ElementServices services, SpriteSheetService spriteSheetService) : Element(services)
{
    public const int SampleTiles = 3;

    private static readonly Color UnderStructureColor = new(40, 36, 32);

    private readonly TileWallLayout _edgePieces = new();

    /// <summary>Whether the game's view draws walls as slabs, and so only from an Edges set; otherwise only from faces and tops. A wall with the other kind draws its glyph, as on the map.</summary>
    private static bool DrawsSlabs => GameMapView.Projection.WallStyle == TileWallStyle.SlabsOnOpenSides;

    private TerrainDefinition? _terrain;
    private TerrainSpriteSet? _sprites;
    private int _resolvedForSpritesVersion;
    private FontStashTextMeasurer _glyphMeasurer = null!;

    /// <summary>How many rows a structure's tops stand above the block: its face's height, one for the slabs behind a block drawn as those, none for a floor.</summary>
    public static int RaisedRowsOf(TerrainDefinition terrain, SpriteSheetService spriteSheetService) =>
        !terrain.BlocksMovement || terrain.SpriteId is not { } name || !spriteSheetService.Sprites.TryGetTerrainSprites(name, out var sprites) ? 0
        : DrawsSlabs ? (sprites.FaceLinking == SpriteLinking.Edges ? 1 : 0)
        : sprites.HasTop ? sprites.TopRaisedRows
        : 0;

    /// <summary>The size the patch draws at, tilePixels a tile.</summary>
    public static Vector2 SizeAt(TerrainDefinition terrain, SpriteSheetService spriteSheetService, float tilePixels) =>
        PatchOnScreen(GameMapView.Projection.TransformFor(tilePixels), RaisedRowsOf(terrain, spriteSheetService)).Size;

    /// <summary>The patch as transform draws it: its tiles, and the rows its tops are raised into.</summary>
    private static TileFootprintScreen PatchOnScreen(TileScreenTransform transform, int raisedRows) =>
        GameMapView.Projection.FootprintOnScreen(transform, new Point(0, -raisedRows), new Point(SampleTiles, SampleTiles + raisedRows));

    public void Configure(TerrainDefinition terrain, float tilePixels)
    {
        _terrain = terrain;
        ResolveSprites(terrain);
        _glyphMeasurer = FontService.GetTextMeasurer(FontService.GetFont(System.Math.Max(8, (int)(tilePixels * FontChrome.IconGlyphFontFraction))));
    }

    /// <summary>Looks terrain's sprites up in the manifest as it is now, noting its version, so a replaced manifest (an editor's held edits) is looked up again before the next draw.</summary>
    private void ResolveSprites(TerrainDefinition terrain)
    {
        _sprites = terrain.SpriteId is { } name && spriteSheetService.Sprites.TryGetTerrainSprites(name, out var sprites) ? sprites : null;
        _resolvedForSpritesVersion = spriteSheetService.SpritesVersion;
    }

    public override void DrawContent(GameTime gameTime)
    {
        if (_terrain is not { } terrain)
        {
            return;
        }

        if (_resolvedForSpritesVersion != spriteSheetService.SpritesVersion)
        {
            ResolveSprites(terrain);
        }

        var raisedRows = RaisedRowsOf(terrain, spriteSheetService);
        var projection = GameMapView.Projection;
        var patchAtOnePixel = PatchOnScreen(projection.TransformFor(1f), raisedRows);
        var scaled = projection.TransformFor(MathF.Min(ContentSize.X / patchAtOnePixel.Size.X, ContentSize.Y / patchAtOnePixel.Size.Y));
        var transform = scaled.Translated(-PatchOnScreen(scaled, raisedRows).TopLeft);
        var batch = Render.Batch;

        if (!terrain.BlocksMovement)
        {
            for (var y = 0; y < SampleTiles; y++)
            {
                for (var x = 0; x < SampleTiles; x++)
                {
                    var sprite = _sprites is { } floorSprites && floorSprites.TryGetFace(SeedOf(x, y), null, out var floorPiece) ? floorPiece : (SpriteView?)null;
                    DrawPiece(batch, sprite, terrain, TileOnScreen(transform, x, y), isFloor: true);
                }
            }

            return;
        }

        projection.FillGround(batch, projection.FootprintOnScreen(transform, Point.Zero, new Point(SampleTiles, SampleTiles)), UnderStructureColor, SpriteDrawStyle.Plain);
        if (DrawsSlabs && _sprites is { FaceLinking: SpriteLinking.Edges } edgeSprites)
        {
            DrawEdgesBlock(batch, edgeSprites, transform);
            return;
        }

        var wallSprites = DrawsSlabs || _sprites is { FaceLinking: SpriteLinking.Edges } ? null : _sprites;
        var hasTop = wallSprites is { HasTop: true };
        for (var y = 0; y < SampleTiles; y++)
        {
            for (var x = 0; x < SampleTiles; x++)
            {
                if (hasTop && y < SampleTiles - 1)
                {
                    continue;
                }

                var sprite = wallSprites is { } faceSprites && faceSprites.TryGetFace(SeedOf(x, y), faceSprites.FaceLinking == SpriteLinking.None ? null : HorizontalMaskAt(x), out var face) ? face : (SpriteView?)null;
                DrawPiece(batch, sprite, terrain, TileOnScreen(transform, x, y));
            }
        }

        if (wallSprites is not { HasTop: true } topSprites)
        {
            return;
        }

        for (var y = 0; y < SampleTiles; y++)
        {
            for (var x = 0; x < SampleTiles; x++)
            {
                if (topSprites.TryGetTop(SeedOf(x, y), CardinalMaskAt(x, y), out var top))
                {
                    DrawPiece(batch, top, terrain, TileOnScreen(transform, x, y - raisedRows));
                }
            }
        }
    }

    /// <summary>The block's slabs, back to front, as the map draws them (MapDrawOrder).</summary>
    private void DrawEdgesBlock(SpriteEffectBatch batch, TerrainSpriteSet sprites, TileScreenTransform transform)
    {
        _edgePieces.Clear();
        for (var y = 0; y < SampleTiles; y++)
        {
            for (var x = 0; x < SampleTiles; x++)
            {
                _edgePieces.AddWall(GameMapView.Projection, x, y, CardinalMaskAt(x, y) | (SpriteEdgeSlabs.FullyJoined & ~(SpriteLinks.North | SpriteLinks.East | SpriteLinks.South | SpriteLinks.West)), sprites.EdgeThicknessTiles);
            }
        }

        _edgePieces.SortBackToFront();
        var tileWidth = TileOnScreen(transform, 0, 0).TileScreenSize.X;
        foreach (ref readonly var piece in _edgePieces.Pieces)
        {
            if (TileWallSlab.For(sprites, SeedOf(piece.WallX, piece.WallY), piece) is not { } slab)
            {
                continue;
            }

            var sprite = piece.IsNearSide ? slab.CutSprite : slab.TallSprite;
            var (topLeft, size) = TileWallSlab.RectangleOf(sprite, transform.ToScreen(piece.PivotTile), tileWidth);
            SpriteOrGlyphRenderer.Draw(batch, spriteSheetService, sprite, _glyphMeasurer, string.Empty, Color.White, topLeft, size, SpriteFit.Fill, Color.White);
        }
    }

    private static TileFootprintScreen TileOnScreen(TileScreenTransform transform, int x, int y) =>
        GameMapView.Projection.FootprintOnScreen(transform, new Point(x, y), new Point(1, 1));

    private void DrawPiece(SpriteEffectBatch batch, SpriteView? sprite, TerrainDefinition terrain, TileFootprintScreen tile, bool isFloor = false)
    {
        if (sprite is not { } view)
        {
            SpriteOrGlyphRenderer.Draw(batch, spriteSheetService, null, _glyphMeasurer, terrain.Glyph, terrain.GlyphColor, tile.TopLeft, tile.Size, SpriteFit.Fill, Color.White, outline: true);
            return;
        }

        var (drawnTopLeft, drawnSize) = SpritePlacementMath.DrawnRectangle(GameMapView.Projection, tile, new Vector2Byte(1, 1), new Point(view.SourceRectangle.Width, view.SourceRectangle.Height), isFloor ? null : view.Placement);
        SpriteOrGlyphRenderer.Draw(batch, spriteSheetService, view, _glyphMeasurer, string.Empty, Color.White, drawnTopLeft, drawnSize, SpriteFit.Fill, Color.White);
    }

    private static uint SeedOf(int x, int y) => (uint)(x * 7919 + y * 104729 + 17);

    private static bool IsInBlock(int x, int y) => x is >= 0 and < SampleTiles && y is >= 0 and < SampleTiles;

    private static int CardinalMaskAt(int x, int y) =>
        (IsInBlock(x, y - 1) ? SpriteLinks.North : 0) |
        (IsInBlock(x + 1, y) ? SpriteLinks.East : 0) |
        (IsInBlock(x, y + 1) ? SpriteLinks.South : 0) |
        (IsInBlock(x - 1, y) ? SpriteLinks.West : 0);

    private static int HorizontalMaskAt(int x) =>
        (x + 1 < SampleTiles ? SpriteLinks.HorizontalEast : 0) |
        (x > 0 ? SpriteLinks.HorizontalWest : 0);
}
