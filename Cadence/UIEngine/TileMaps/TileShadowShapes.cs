using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;
using UIEngine.Rendering;

namespace UIEngine.TileMaps;

/// <summary>Soft shadows lying on tiles: one shape per shadowed tile, the shape of a tile's ground in the projection it is drawn in, its edges faded except toward a shadowed neighbour, so the shadow of something larger than a tile reads as one.</summary>
/// <remarks>
/// No art: one white texture of the sixteen shapes side by side, by Cardinal mask (SpriteLinks), worked out on first use, and
/// again for another projection. The sprite effect darkens through it and cancels it by the glow under it
/// (SpriteDrawMode.Shadow).
/// </remarks>
public sealed class TileShadowShapes : IDisposable
{
    public const int ShapeCount = 16;
    public const int ShapeWidth = 64;

    /// <summary>How far in from an open edge, as a fraction of the tile, the shadow fades up to full.</summary>
    private const float FadeFraction = 0.3f;

    private Texture2D? _texture;
    private ITileProjection? _textureProjection;

    /// <summary>The shape for linkMask over tile's ground, as projection draws it.</summary>
    public void Draw<TTarget>(TTarget batch, GraphicsDevice graphicsDevice, ITileProjection projection, byte linkMask, TileFootprintScreen tile, Color color, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget
    {
        if (_texture is null || !ReferenceEquals(_textureProjection, projection))
        {
            _texture?.Dispose();
            _texture = CreateTexture(graphicsDevice, projection);
            _textureProjection = projection;
        }

        batch.Draw(_texture, tile.TopLeft, new Rectangle(linkMask * ShapeWidth, 0, ShapeWidth, _texture.Height), color, 0f, Vector2.Zero, new Vector2(tile.Size.X / ShapeWidth, tile.Size.Y / _texture.Height), SpriteEffects.None, style);
    }

    public void Dispose()
    {
        _texture?.Dispose();
        _texture = null;
    }

    /// <summary>The shadow's strength at (across, down) of a tile, its own coordinates 0 to 1 along x and y, where linkMask joins it to its neighbours.</summary>
    public static float AlphaAt(float across, float down, byte linkMask)
    {
        if (across < 0f || across > 1f || down < 0f || down > 1f)
        {
            return 0f;
        }

        var nearestOpenEdge = 1f;
        if ((linkMask & SpriteLinks.West) == 0)
        {
            nearestOpenEdge = MathF.Min(nearestOpenEdge, across);
        }

        if ((linkMask & SpriteLinks.East) == 0)
        {
            nearestOpenEdge = MathF.Min(nearestOpenEdge, 1f - across);
        }

        if ((linkMask & SpriteLinks.North) == 0)
        {
            nearestOpenEdge = MathF.Min(nearestOpenEdge, down);
        }

        if ((linkMask & SpriteLinks.South) == 0)
        {
            nearestOpenEdge = MathF.Min(nearestOpenEdge, 1f - down);
        }

        return MathHelper.SmoothStep(0f, 1f, MathF.Min(1f, nearestOpenEdge / FadeFraction));
    }

    /// <summary>The strengths of all sixteen shapes side by side, row by row, ShapeWidth pixels to a tile's width.</summary>
    public static (float[] Alphas, int ShapeHeight) ShapesFor(ITileProjection projection)
    {
        var transform = projection.TransformFor(ShapeWidth);
        var tile = projection.FootprintOnScreen(transform, Point.Zero, new Point(1, 1));
        var shapeHeight = Math.Max(1, (int)MathF.Round(tile.Size.Y));
        var alphas = new float[ShapeCount * ShapeWidth * shapeHeight];
        for (var mask = 0; mask < ShapeCount; mask++)
        {
            for (var y = 0; y < shapeHeight; y++)
            {
                for (var x = 0; x < ShapeWidth; x++)
                {
                    var onTile = transform.ToTile(tile.TopLeft + new Vector2(x + 0.5f, y + 0.5f));
                    alphas[y * ShapeCount * ShapeWidth + mask * ShapeWidth + x] = AlphaAt(onTile.X, onTile.Y, (byte)mask);
                }
            }
        }

        return (alphas, shapeHeight);
    }

    private static Texture2D CreateTexture(GraphicsDevice graphicsDevice, ITileProjection projection)
    {
        var (alphas, shapeHeight) = ShapesFor(projection);
        var texture = new Texture2D(graphicsDevice, ShapeCount * ShapeWidth, shapeHeight);
        texture.SetData(Array.ConvertAll(alphas, static alpha => Color.White * alpha));
        return texture;
    }
}
