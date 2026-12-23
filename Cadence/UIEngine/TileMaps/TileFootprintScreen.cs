using Microsoft.Xna.Framework;

namespace UIEngine.TileMaps;

/// <summary>A footprint of tiles as drawn: the screen box around its ground, where a sprite's pivot lands, the point its glow is read at, and one tile's size on screen.</summary>
/// <param name="TopLeft">The top-left of the screen box around the footprint's ground.</param>
/// <param name="Size">That box's size.</param>
/// <param name="GroundAnchor">Where a placed sprite's pivot lands.</param>
/// <param name="GroundPoint">The point on the screen whose glow and light something standing on the footprint takes: the centre of its front tile.</param>
/// <param name="TileScreenSize">One tile's box on screen, for what is sized per tile.</param>
public readonly record struct TileFootprintScreen(Vector2 TopLeft, Vector2 Size, Vector2 GroundAnchor, Vector2 GroundPoint, Vector2 TileScreenSize)
{
    /// <summary>The screen box around the footprint's ground, in whole pixels.</summary>
    public Rectangle Bounds => new((int)TopLeft.X, (int)TopLeft.Y, (int)Size.X, (int)Size.Y);

    /// <summary>This footprint with everything it places moved by offset on the screen.</summary>
    public TileFootprintScreen Translated(Vector2 offset) => this with { TopLeft = TopLeft + offset, GroundAnchor = GroundAnchor + offset, GroundPoint = GroundPoint + offset };
}
