using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Presentation.MapRendering;

/// <summary>MapAreaTexels or MapTelegraphTexels as the texture the sprite effect reads, uploaded again only when they were rebuilt.</summary>
public sealed class MapAreaTexture : IDisposable
{
    private Texture2D? _texture;
    private int _uploadedBuildCount;

    public Texture2D Ensure(GraphicsDevice graphicsDevice, MapAreaTexels texels) =>
        Ensure(graphicsDevice, texels.Texels, texels.Width, texels.Height, texels.BuildCount);

    public Texture2D Ensure(GraphicsDevice graphicsDevice, MapTelegraphTexels texels) =>
        Ensure(graphicsDevice, texels.Texels, texels.Width, texels.Height, texels.BuildCount);

    /// <summary>The texture for the texels' last build; resized with the grid.</summary>
    private Texture2D Ensure(GraphicsDevice graphicsDevice, Color[] texels, int width, int height, int buildCount)
    {
        var isResized = _texture is null || _texture.Width != width || _texture.Height != height;
        if (isResized)
        {
            _texture?.Dispose();
            _texture = new Texture2D(graphicsDevice, width, height);
        }

        if (isResized || _uploadedBuildCount != buildCount)
        {
            _texture!.SetData(texels, 0, width * height);
            _uploadedBuildCount = buildCount;
        }

        return _texture!;
    }

    public void Dispose()
    {
        _texture?.Dispose();
        _texture = null;
    }
}
