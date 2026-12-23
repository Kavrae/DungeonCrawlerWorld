using System.Runtime.InteropServices;
using SpriteFormat;

namespace UIEngine.TileMaps;

/// <summary>The slabs and pillars of walls drawn as slabs, laid out from which neighbours each wall joins: what a map, a sample of a terrain and a preview of its sprite all draw.</summary>
/// <remarks>Holds its lists, so a caller keeps one and refills it without allocating.</remarks>
public sealed class TileWallLayout
{
    private readonly List<SpriteEdgeSlab> _wallSlabs = [];
    private readonly List<TileWallPiece> _pieces = [];

    public ReadOnlySpan<TileWallPiece> Pieces => CollectionsMarshal.AsSpan(_pieces);

    public void Clear() => _pieces.Clear();

    /// <summary>Adds the pieces of the wall at (x, y).</summary>
    /// <param name="joinedMask">Which of its eight neighbours it joins (SpriteEdgeSlabs.MaskOf).</param>
    public void AddWall(ITileProjection projection, int x, int y, int joinedMask, float thicknessTiles)
    {
        if (joinedMask == SpriteEdgeSlabs.FullyJoined)
        {
            return;
        }

        _wallSlabs.Clear();
        SpriteEdgeSlabs.AddTo(_wallSlabs, joinedMask, thicknessTiles);
        foreach (var slab in _wallSlabs)
        {
            _pieces.Add(TileWallPiece.Of(projection, x, y, slab));
        }
    }

    /// <summary>Orders the pieces as they are drawn with nothing else among them.</summary>
    public void SortBackToFront() => _pieces.Sort(static (first, second) => first.Depth.CompareTo(second.Depth));
}
