using Microsoft.Xna.Framework;

namespace Game.Modules.Sight;

/// <summary>The light on one tile, read in one look: how lit it is, from 0 to 1, and its colour, black where no source reaches it.</summary>
public readonly record struct LightSample(float Level, Color Color)
{
    public static LightSample Dark => new(0f, Color.Black);
}
