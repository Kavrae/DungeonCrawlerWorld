namespace SpriteFormat;

/// <summary>One piece an Edges wall cell draws, and the part of the cell it stands on, in tiles from the cell's top-left corner.</summary>
/// <param name="Slot">Which piece of the set it is (SpriteLinks.EdgeSlabAlongXTall and on).</param>
/// <param name="FacingColumn">With FacingRow, the open neighbour it faces, relative to the cell.</param>
public readonly record struct SpriteEdgeSlab(int Slot, float Left, float Top, float Width, float Height, int FacingColumn, int FacingRow)
{
    /// <summary>The south corner of the ground it stands on, where its image's pivot goes.</summary>
    public float SouthColumn => Left + Width;

    public float SouthRow => Top + Height;
}

/// <summary>Which slabs and pillars a wall cell draws in an isometric view, from which of its eight neighbours are walls it joins.</summary>
/// <remarks>
/// A slab stands on each side whose neighbour is open, inside the wall's own cell. On the south and east sides it is the far wall of the
/// room it faces, so it is tall; on the north and west sides it stands between the viewer and the room, so it is cut low. Where both
/// sides at a corner are joined but the diagonal between them is open -- a room's corner -- no slab reaches it, and a pillar fills the gap:
/// cut at the room's corner nearest the viewer, where two cut slabs meet, tall at the other three.
/// </remarks>
public static class SpriteEdgeSlabs
{
    public const float DefaultThicknessTiles = 0.25f;

    /// <summary>A cell joined on all eight sides: it draws nothing.</summary>
    public const int FullyJoined = SidesMask | SpriteLinks.NorthEast | SpriteLinks.SouthEast | SpriteLinks.SouthWest | SpriteLinks.NorthWest;

    private const int SidesMask = SpriteLinks.North | SpriteLinks.East | SpriteLinks.South | SpriteLinks.West;

    /// <summary>Which of the eight neighbours of the cell at (x, y) it joins: SpriteLinks' four sides and four diagonals.</summary>
    /// <param name="state">Handed to isJoined, so a static lambda needs no capture.</param>
    public static int MaskOf<TState>(TState state, Func<TState, int, int, bool> isJoined, int x, int y) =>
        (isJoined(state, x, y - 1) ? SpriteLinks.North : 0) |
        (isJoined(state, x + 1, y) ? SpriteLinks.East : 0) |
        (isJoined(state, x, y + 1) ? SpriteLinks.South : 0) |
        (isJoined(state, x - 1, y) ? SpriteLinks.West : 0) |
        (isJoined(state, x + 1, y - 1) ? SpriteLinks.NorthEast : 0) |
        (isJoined(state, x + 1, y + 1) ? SpriteLinks.SouthEast : 0) |
        (isJoined(state, x - 1, y + 1) ? SpriteLinks.SouthWest : 0) |
        (isJoined(state, x - 1, y - 1) ? SpriteLinks.NorthWest : 0);

    /// <summary>Where slot's piece stands on its cell; a tall pillar, which stands at three of a cell's corners, at the one nearest the viewer.</summary>
    public static SpriteEdgeSlab PieceFor(int slot, float thickness)
    {
        var far = 1f - thickness;
        return slot switch
        {
            SpriteLinks.EdgeSlabAlongXTall => new SpriteEdgeSlab(slot, 0f, far, 1f, thickness, 0, 1),
            SpriteLinks.EdgeSlabAlongYTall => new SpriteEdgeSlab(slot, far, 0f, thickness, 1f, 1, 0),
            SpriteLinks.EdgeSlabAlongXCut => new SpriteEdgeSlab(slot, 0f, 0f, 1f, thickness, 0, -1),
            SpriteLinks.EdgeSlabAlongYCut => new SpriteEdgeSlab(slot, 0f, 0f, thickness, 1f, -1, 0),
            SpriteLinks.EdgePillarTall => new SpriteEdgeSlab(slot, far, far, thickness, thickness, 1, 1),
            _ => new SpriteEdgeSlab(slot, 0f, 0f, thickness, thickness, -1, -1),
        };
    }

    /// <summary>Adds what a cell joined to the neighbours in joinedMask draws to slabs.</summary>
    /// <param name="joinedMask">SpriteLinks' four sides and four diagonals.</param>
    public static void AddTo(List<SpriteEdgeSlab> slabs, int joinedMask, float thickness)
    {
        var far = 1f - thickness;

        AddWhen(IsOpen(SpriteLinks.North), PieceFor(SpriteLinks.EdgeSlabAlongXCut, thickness));
        AddWhen(IsOpen(SpriteLinks.West), PieceFor(SpriteLinks.EdgeSlabAlongYCut, thickness));
        AddWhen(IsOpen(SpriteLinks.South), PieceFor(SpriteLinks.EdgeSlabAlongXTall, thickness));
        AddWhen(IsOpen(SpriteLinks.East), PieceFor(SpriteLinks.EdgeSlabAlongYTall, thickness));

        AddWhen(IsRoomCorner(SpriteLinks.North, SpriteLinks.West, SpriteLinks.NorthWest), PieceFor(SpriteLinks.EdgePillarCut, thickness));
        AddWhen(IsRoomCorner(SpriteLinks.North, SpriteLinks.East, SpriteLinks.NorthEast), new SpriteEdgeSlab(SpriteLinks.EdgePillarTall, far, 0f, thickness, thickness, 1, -1));
        AddWhen(IsRoomCorner(SpriteLinks.South, SpriteLinks.West, SpriteLinks.SouthWest), new SpriteEdgeSlab(SpriteLinks.EdgePillarTall, 0f, far, thickness, thickness, -1, 1));
        AddWhen(IsRoomCorner(SpriteLinks.South, SpriteLinks.East, SpriteLinks.SouthEast), PieceFor(SpriteLinks.EdgePillarTall, thickness));

        bool IsOpen(int side) => (joinedMask & side) == 0;

        bool IsRoomCorner(int firstSide, int secondSide, int diagonal) => !IsOpen(firstSide) && !IsOpen(secondSide) && IsOpen(diagonal);

        void AddWhen(bool isDrawn, SpriteEdgeSlab slab)
        {
            if (isDrawn)
            {
                slabs.Add(slab);
            }
        }
    }
}
