using Microsoft.Xna.Framework.Graphics;

namespace Presentation.MapRendering;

/// <summary>MapChurnTexels as the texture the sprite effect reads, uploaded again only when they changed.</summary>
public sealed class MapChurnTexture : IDisposable
{
    private Texture2D? _texture;

    /// <summary>The texture for texels' last Build; resized with the grid.</summary>
    public Texture2D Ensure(GraphicsDevice graphicsDevice, MapChurnTexels texels)
    {
        var isResized = _texture is null || _texture.Width != texels.Width || _texture.Height != texels.Height;
        if (isResized)
        {
            _texture?.Dispose();
            _texture = new Texture2D(graphicsDevice, texels.Width, texels.Height);
        }

        if (isResized || texels.HasChanged)
        {
            _texture!.SetData(texels.Texels, 0, texels.Width * texels.Height);
        }

        return _texture!;
    }

    public void Dispose()
    {
        _texture?.Dispose();
        _texture = null;
    }
}
