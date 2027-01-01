using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework.Graphics;

namespace TestSupport;

/// <summary>Textures for tests, which have no graphics device.</summary>
public static class TestTextures
{
    /// <summary>A texture object made without a GraphicsDevice: something to tell draws apart by, never to sample.</summary>
    public static Texture2D StandIn()
    {
        var texture = (Texture2D)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        GC.SuppressFinalize(texture);
        return texture;
    }
}
