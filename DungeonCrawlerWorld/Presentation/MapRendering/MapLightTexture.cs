using Microsoft.Xna.Framework.Graphics;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>MapLightTexels as the texture the sprite effect reads, rebuilt when the grid or the sight changes since it was last built.</summary>
/// <remarks>Stale when the grid differs from what it was built for (MapImageKey), when IMapSight.Version has moved, or when told (Invalidate).</remarks>
public sealed class MapLightTexture(MapLightTexels texels) : IDisposable
{
    private readonly MapBuildStamp _built = new();
    private Texture2D? _texture;

    /// <summary>Marks the texture stale for a change the key and the sight's version can't see -- a different sight, or the map's extent.</summary>
    public void Invalidate() => _built.Invalidate();

    /// <summary>The texture for the grid key describes, rebuilt first when it is stale; resized with the grid.</summary>
    /// <param name="area">The tiles the texture covers: the glow's area, so the two share a transform.</param>
    public Texture2D Ensure(GraphicsDevice graphicsDevice, MapImageKey key, TileRegion area, IMapSight sight)
    {
        var version = sight.Version;
        if (_texture is { } current && _built.IsCurrentFor(key, version))
        {
            return current;
        }

        texels.Build(area, key.MapLayer, sight);
        if (_texture is null || _texture.Width != texels.Width || _texture.Height != texels.Height)
        {
            _texture?.Dispose();
            _texture = new Texture2D(graphicsDevice, texels.Width, texels.Height);
        }

        _texture.SetData(texels.Texels, 0, texels.Width * texels.Height);
        _built.Record(key, version);
        return _texture;
    }

    public void Dispose()
    {
        _texture?.Dispose();
        _texture = null;
        _built.Invalidate();
    }
}
