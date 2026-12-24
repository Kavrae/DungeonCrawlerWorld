using Engine.Math;
using Game.Modules.Core.Components;

namespace Game.World;

/// <summary>Which layers have no floor, so what is let go of there falls, and where it comes down.</summary>
public static class Falling
{
    public static bool HasNoFloor(int mapLayer) => mapLayer == (int)MapLayer.Flying;

    /// <summary>The tile straight below tile that something falling from it lands on, wall or not.</summary>
    public static Vector3Int TileBelow(Vector3Int tile) => tile with { Z = (int)MapLayer.Ground };
}
