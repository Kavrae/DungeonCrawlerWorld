namespace SpriteFormat;

/// <summary>The neighbour masks of each SpriteLinking, which piece stands in for one a set leaves empty, and how a mask changes when its piece is mirrored or turned.</summary>
public static class SpriteLinks
{
    public const int North = 1;
    public const int East = 2;
    public const int South = 4;
    public const int West = 8;

    /// <summary>The diagonal neighbours, beside the four sides in an Edges wall's mask (SpriteEdgeSlabs).</summary>
    public const int NorthEast = 16;
    public const int SouthEast = 32;
    public const int SouthWest = 64;
    public const int NorthWest = 128;

    /// <summary>The Edges slots: the slab along x and the one along y, tall then cut, and the corner pillar, tall then cut.</summary>
    public const int EdgeSlabAlongXTall = 0;
    public const int EdgeSlabAlongYTall = 1;
    public const int EdgeSlabAlongXCut = 2;
    public const int EdgeSlabAlongYCut = 3;
    public const int EdgePillarTall = 4;
    public const int EdgePillarCut = 5;

    public const int HorizontalEast = 1;
    public const int HorizontalWest = 2;

    /// <summary>The Horizontal piece with no wall either side, the one every set must hold.</summary>
    public const int Standalone = 0;

    /// <summary>The percentile a cell rolls (0..99) when its sprites pick variant sets by chance (VariantWeights) rather than evenly.</summary>
    public const int PercentileRange = 100;

    /// <summary>Cells per variant set: 16 for Cardinal, 4 for Horizontal, 6 for Edges, 1 (each option its own set) for None.</summary>
    public static int CellsPerSet(SpriteLinking linking) => linking switch
    {
        SpriteLinking.Cardinal => 16,
        SpriteLinking.Horizontal => 4,
        SpriteLinking.Edges => 6,
        _ => 1,
    };

    /// <summary>The piece a set is shown by, and what an empty slot of a Horizontal or Cardinal set falls back to: Horizontal's standalone piece, Cardinal's fully joined one, Edges' tall slab along x.</summary>
    public static int FallbackMask(SpriteLinking linking) => linking switch
    {
        SpriteLinking.Horizontal => Standalone,
        SpriteLinking.Cardinal => North | East | South | West,
        _ => 0,
    };

    /// <summary>The slot drawn for mask when mask's own is empty; mask itself where nothing stands in for it.</summary>
    public static int FallbackMask(SpriteLinking linking, int mask) => linking switch
    {
        SpriteLinking.Edges => mask switch
        {
            EdgeSlabAlongXCut => EdgeSlabAlongXTall,
            EdgeSlabAlongYCut => EdgeSlabAlongYTall,
            EdgePillarCut => EdgePillarTall,
            _ => mask,
        },
        _ => FallbackMask(linking),
    };

    /// <summary>Whether an Edges slot is a tall piece.</summary>
    public static bool IsTallEdgeSlot(int slot) => slot is EdgeSlabAlongXTall or EdgeSlabAlongYTall or EdgePillarTall;

    /// <summary>The tall piece of an Edges slot: itself for a tall one.</summary>
    public static int TallSlotOf(int slot) => IsTallEdgeSlot(slot) ? slot : FallbackMask(SpriteLinking.Edges, slot);

    /// <summary>The cut piece of a tall Edges slot.</summary>
    public static int CutSlotOf(int tallSlot) => tallSlot == EdgePillarTall ? EdgePillarCut : tallSlot + EdgeSlabAlongXCut;

    /// <summary>The mask of mask's piece mirrored left to right: its east and west joins swap, and an Edges slab along x becomes the one along y.</summary>
    public static int MirroredLeftRight(SpriteLinking linking, int mask) => linking switch
    {
        SpriteLinking.Cardinal => SwapBits(mask, East, West),
        SpriteLinking.Horizontal => SwapBits(mask, HorizontalEast, HorizontalWest),
        SpriteLinking.Edges => mask < EdgePillarTall ? mask ^ 1 : mask,
        _ => mask,
    };

    /// <summary>The Cardinal mask of a piece mirrored top to bottom: its north and south joins swap. A Horizontal piece has no vertical joins to swap.</summary>
    public static int MirroredTopBottom(int cardinalMask) => SwapBits(cardinalMask, North, South);

    /// <summary>The Cardinal mask of a piece turned a quarter clockwise: its north join becomes an east join, and so on round. A Horizontal piece can't turn without gaining vertical joins.</summary>
    public static int TurnedClockwise(int cardinalMask) =>
        ((cardinalMask & North) != 0 ? East : 0) |
        ((cardinalMask & East) != 0 ? South : 0) |
        ((cardinalMask & South) != 0 ? West : 0) |
        ((cardinalMask & West) != 0 ? North : 0);

    /// <summary>
    /// Which of a part's setCount variant sets a cell's variant picks: with VariantWeights, the variant is a percentile (0..99) and the
    /// set is the one whose cumulative chance it falls under; without, each set is equally likely, variant modulo the set count.
    /// </summary>
    public static int SetIndexFor(SpriteManifestPart part, int variant, int setCount)
    {
        if (part.VariantWeights is not { Count: > 0 } weights || weights.Count != setCount)
        {
            return variant % setCount;
        }

        var percentile = variant % PercentileRange;
        var cumulative = 0;
        for (var setIndex = 0; setIndex < weights.Count; setIndex++)
        {
            cumulative += weights[setIndex];
            if (percentile < cumulative)
            {
                return setIndex;
            }
        }

        return setCount - 1;
    }

    /// <summary>The index in Cells of the piece a cell of the given variant uses for mask -- its set picked by SetIndexFor -- falling back when that slot is empty, or -1 when the fallback is empty too.</summary>
    public static int CellIndexFor(SpriteManifestPart part, int variant, int mask)
    {
        var cellsPerSet = CellsPerSet(part.Linking);
        var setCount = part.Cells.Count / cellsPerSet;
        if (setCount == 0)
        {
            return -1;
        }

        var setStart = SetIndexFor(part, variant, setCount) * cellsPerSet;
        if (part.Cells[setStart + mask] is not null)
        {
            return setStart + mask;
        }

        var fallbackIndex = setStart + FallbackMask(part.Linking, mask);
        return part.Cells[fallbackIndex] is not null ? fallbackIndex : -1;
    }

    private static int SwapBits(int mask, int first, int second) =>
        (mask & ~(first | second)) |
        ((mask & first) != 0 ? second : 0) |
        ((mask & second) != 0 ? first : 0);
}
