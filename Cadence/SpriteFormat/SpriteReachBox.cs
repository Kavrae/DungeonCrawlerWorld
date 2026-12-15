namespace SpriteFormat;

/// <summary>How far, in tiles of its projection, a placed sprite may draw past its tile: rows above, columns to either side and rows below.</summary>
/// <remarks>The map's walks overscan by exactly this much, so it is a rule content follows. Each projection carries its own (ITileProjection.ReachBox).</remarks>
public readonly record struct SpriteReachBox(int RowsAbove, int ColumnsBeside, int RowsBelow);
