using Engine.Math;

namespace Game.World;

/// <summary>Which tiles a walker knows: a path reads walls and costs only where it does, and assumes the rest open and neutral.</summary>
public interface IExploredTiles
{
    /// <summary>Whether tile has been seen.</summary>
    bool IsExplored(Vector3Int tile);
}
