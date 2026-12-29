using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace UIEngine.Rendering;

/// <summary>Makes a sheet's texture drawable smoothly: premultiplied by its alpha, with every mip level built by averaging, so painted art drawn at half size or less stays clean.</summary>
/// <remarks>The sprite effect samples a texture with more than one level linearly between its mip levels (SpriteEffectBatch); a texture with one level is pixel art, sampled point by point.</remarks>
public static class SmoothTextures
{
    /// <summary>Multiplies each pixel's colour by its alpha, in place: what SpriteEffectBatch blends every texture as.</summary>
    public static void Premultiply(Color[] pixels)
    {
        for (var index = 0; index < pixels.Length; index++)
        {
            var pixel = pixels[index];
            pixels[index] = new Color(pixel.R * pixel.A / 255, pixel.G * pixel.A / 255, pixel.B * pixel.A / 255, pixel.A);
        }
    }

    /// <summary>A texture of pixels with mip levels, premultiplied. pixels is premultiplied in place.</summary>
    public static Texture2D WithMipmaps(GraphicsDevice graphicsDevice, Color[] pixels, int width, int height)
    {
        Premultiply(pixels);
        var texture = new Texture2D(graphicsDevice, width, height, mipMap: true, SurfaceFormat.Color);
        texture.SetData(0, null, pixels, 0, pixels.Length);
        for (var level = 1; level < texture.LevelCount; level++)
        {
            (pixels, width, height) = HalfSize(pixels, width, height);
            texture.SetData(level, null, pixels, 0, pixels.Length);
        }

        return texture;
    }

    /// <summary>pixels at half their width and height, each the average of the up to four it covers.</summary>
    public static (Color[] Pixels, int Width, int Height) HalfSize(Color[] pixels, int width, int height)
    {
        var halfWidth = Math.Max(1, width / 2);
        var halfHeight = Math.Max(1, height / 2);
        var half = new Color[halfWidth * halfHeight];
        for (var y = 0; y < halfHeight; y++)
        {
            for (var x = 0; x < halfWidth; x++)
            {
                int red = 0, green = 0, blue = 0, alpha = 0, count = 0;
                for (var sourceY = y * 2; sourceY < Math.Min(height, y * 2 + 2); sourceY++)
                {
                    for (var sourceX = x * 2; sourceX < Math.Min(width, x * 2 + 2); sourceX++)
                    {
                        var pixel = pixels[sourceY * width + sourceX];
                        red += pixel.R;
                        green += pixel.G;
                        blue += pixel.B;
                        alpha += pixel.A;
                        count++;
                    }
                }

                half[y * halfWidth + x] = new Color((red + count / 2) / count, (green + count / 2) / count, (blue + count / 2) / count, (alpha + count / 2) / count);
            }
        }

        return (half, halfWidth, halfHeight);
    }
}
