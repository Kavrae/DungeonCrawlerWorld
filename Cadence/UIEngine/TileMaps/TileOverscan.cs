using SpriteFormat;

namespace UIEngine.TileMaps;

/// <summary>How many tiles past each edge of the view a region reaches, by screen edge.</summary>
public readonly record struct TileOverscan(int Left, int Above, int Right, int Below)
{
    public static TileOverscan None => default;

    /// <summary>Far enough that anything anchored outside the view whose sprite stays in reach still has its anchor in the region: a sprite reaching up from below the view, or across from beside it.</summary>
    public static TileOverscan Reaching(SpriteReachBox reach) => new(reach.ColumnsBeside, reach.RowsBelow, reach.ColumnsBeside, reach.RowsAbove);

    public TileOverscan Plus(TileOverscan other) => new(Left + other.Left, Above + other.Above, Right + other.Right, Below + other.Below);
}
