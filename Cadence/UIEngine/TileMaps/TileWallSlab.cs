using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;

namespace UIEngine.TileMaps;

/// <summary>A wall's slab or pillar with the pictures it is drawn as.</summary>
/// <param name="CutSprite">What it draws where its wall is cut low; the tall one when the set has no cut picture.</param>
public readonly record struct TileWallSlab(TileWallPiece Piece, SpriteView TallSprite, SpriteView CutSprite)
{
    /// <summary>piece drawn from sprites, or null when the set has no picture for it.</summary>
    public static TileWallSlab? For(TerrainSpriteSet sprites, uint seed, in TileWallPiece piece)
    {
        var tallSlot = SpriteLinks.TallSlotOf(piece.Slot);
        SpriteView? found = sprites.TryGetFace(seed, tallSlot, out var tall) ? tall : null;
        SpriteView? foundCut = sprites.TryGetFace(seed, SpriteLinks.CutSlotOf(tallSlot), out var cut) ? cut : null;
        return (found ?? foundCut) is { } tallSprite ? new TileWallSlab(piece, tallSprite, foundCut ?? tallSprite) : null;
    }

    /// <summary>Where sprite, a slab's tall picture or its cut one, draws with its pivot at pivotOnScreen; nothing for a sprite with no placement.</summary>
    public static (Vector2 TopLeft, Vector2 Size) RectangleOf(SpriteView sprite, Vector2 pivotOnScreen, float tileWidth) =>
        sprite.Placement is { } placement
            ? SpritePlacementMath.RectangleOnPivot(pivotOnScreen, new Point(sprite.SourceRectangle.Width, sprite.SourceRectangle.Height), placement, tileWidth)
            : (pivotOnScreen, Vector2.Zero);
}
