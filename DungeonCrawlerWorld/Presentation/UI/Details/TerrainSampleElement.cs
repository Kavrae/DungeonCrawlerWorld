using Engine.Math;
using Game.Terrain;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Presentation.UI.Details;

/// <summary>A 3x3 patch of a terrain as the map draws it: a floor's tiles each with its own variant, a structure's joined into one block over a dark floor, faces along its open south edge and every top raised above its face.</summary>
/// <remarks>
/// Every tile is drawn with SpriteFit.Fill, its sprite placed in tiles as the map places it (SpritePlacementMath). A
/// structure's masks are worked out from its neighbours inside the block, as MapTerrainCells works them out on the map.
/// A terrain with no sprite, or a sprite the manifest lacks, draws its glyph in each tile.
/// </remarks>
public sealed class TerrainSampleElement(ElementServices services, SpriteSheetService spriteSheetService) : Element(services)
{
    public const int SampleTiles = 3;

    private static readonly Color UnderStructureColor = new(40, 36, 32);

    private TerrainDefinition? _terrain;
    private TerrainSpriteSet? _sprites;
    private int _resolvedForSpritesVersion;
    private FontStashTextMeasurer _glyphMeasurer = null!;

    /// <summary>How many rows a structure's tops stand above the block: its face's height, none for a floor.</summary>
    public static int RaisedRowsOf(TerrainDefinition terrain, SpriteSheetService spriteSheetService) =>
        terrain.BlocksMovement && terrain.SpriteId is { } name && spriteSheetService.Sprites.TryGetTerrainSprites(name, out var sprites) && sprites.HasTop
            ? sprites.TopRaisedRows
            : 0;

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
        var tilePixels = System.Math.Min(ContentSize.X / SampleTiles, ContentSize.Y / (SampleTiles + raisedRows));
        var tileSize = new Vector2(tilePixels, tilePixels);
        var blockTop = raisedRows * tilePixels;
        var batch = Render.Batch;

        if (!terrain.BlocksMovement)
        {
            for (var y = 0; y < SampleTiles; y++)
            {
                for (var x = 0; x < SampleTiles; x++)
                {
                    var sprite = _sprites is { } floorSprites && floorSprites.TryGetFace(SeedOf(x, y), null, out var floorPiece) ? floorPiece : (SpriteView?)null;
                    DrawPiece(batch, sprite, terrain, new Vector2(x * tilePixels, blockTop + y * tilePixels), tileSize);
                }
            }

            return;
        }

        batch.FillRectangle(new Rectangle(0, (int)blockTop, (int)(SampleTiles * tilePixels), (int)(SampleTiles * tilePixels)), UnderStructureColor, SpriteDrawStyle.Plain);
        var hasTop = _sprites is { HasTop: true };
        for (var y = 0; y < SampleTiles; y++)
        {
            for (var x = 0; x < SampleTiles; x++)
            {
                if (hasTop && y < SampleTiles - 1)
                {
                    continue;
                }

                var sprite = _sprites is { } faceSprites && faceSprites.TryGetFace(SeedOf(x, y), faceSprites.FaceLinking == SpriteLinking.None ? null : HorizontalMaskAt(x), out var face) ? face : (SpriteView?)null;
                DrawPiece(batch, sprite, terrain, new Vector2(x * tilePixels, blockTop + y * tilePixels), tileSize);
            }
        }

        if (_sprites is not { HasTop: true } topSprites)
        {
            return;
        }

        for (var y = 0; y < SampleTiles; y++)
        {
            for (var x = 0; x < SampleTiles; x++)
            {
                if (topSprites.TryGetTop(SeedOf(x, y), CardinalMaskAt(x, y), out var top))
                {
                    DrawPiece(batch, top, terrain, new Vector2(x * tilePixels, blockTop + (y - raisedRows) * tilePixels), tileSize);
                }
            }
        }
    }

    private void DrawPiece(SpriteEffectBatch batch, SpriteView? sprite, TerrainDefinition terrain, Vector2 tileTopLeft, Vector2 tileSize)
    {
        if (sprite is not { } view)
        {
            SpriteOrGlyphRenderer.Draw(batch, spriteSheetService, null, _glyphMeasurer, terrain.Glyph, terrain.GlyphColor, tileTopLeft, tileSize, SpriteFit.Fill, Color.White, outline: true);
            return;
        }

        var (drawnTopLeft, drawnSize) = SpritePlacementMath.DrawnRectangle(tileTopLeft, tileSize, new Vector2Byte(1, 1), new Point(view.SourceRectangle.Width, view.SourceRectangle.Height), view.Placement);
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
