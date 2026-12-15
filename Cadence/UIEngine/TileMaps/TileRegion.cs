namespace UIEngine.TileMaps;

/// <summary>A set of tiles held as rows: for each y from MinY up to MaxYExclusive, one run of x.</summary>
/// <remarks>Filled in place by a projection, so a holder keeps one and refills it each frame without allocating once its rows fit.</remarks>
public sealed class TileRegion
{
    private int[] _rowMinX = [];
    private int[] _rowMaxXExclusive = [];

    public int MinY { get; private set; }

    public int MaxYExclusive { get; private set; }

    public int RowCount => MaxYExclusive - MinY;

    /// <summary>The smallest x in any row.</summary>
    public int MinX { get; private set; }

    /// <summary>One past the largest x in any row.</summary>
    public int MaxXExclusive { get; private set; }

    /// <summary>Empties the region and makes room for rowCount rows from minY, each empty until set.</summary>
    public void Reset(int minY, int rowCount)
    {
        if (_rowMinX.Length < rowCount)
        {
            _rowMinX = new int[rowCount];
            _rowMaxXExclusive = new int[rowCount];
        }

        MinY = minY;
        MaxYExclusive = minY + rowCount;
        MinX = int.MaxValue;
        MaxXExclusive = int.MinValue;
        Array.Clear(_rowMinX, 0, rowCount);
        Array.Clear(_rowMaxXExclusive, 0, rowCount);
    }

    public void SetRow(int y, int minX, int maxXExclusive)
    {
        _rowMinX[y - MinY] = minX;
        _rowMaxXExclusive[y - MinY] = maxXExclusive;
        if (maxXExclusive > minX)
        {
            MinX = Math.Min(MinX, minX);
            MaxXExclusive = Math.Max(MaxXExclusive, maxXExclusive);
        }
    }

    /// <summary>Makes the region the rectangle from (minX, minY) up to (maxXExclusive, maxYExclusive).</summary>
    public void SetRectangle(int minX, int minY, int maxXExclusive, int maxYExclusive)
    {
        Reset(minY, Math.Max(0, maxYExclusive - minY));
        for (var y = minY; y < maxYExclusive; y++)
        {
            SetRow(y, minX, maxXExclusive);
        }
    }

    public int RowMinX(int y) => _rowMinX[y - MinY];

    public int RowMaxXExclusive(int y) => _rowMaxXExclusive[y - MinY];

    public bool Contains(int x, int y) => y >= MinY && y < MaxYExclusive && x >= RowMinX(y) && x < RowMaxXExclusive(y);
}
