using SpriteFormat;

namespace Workshop.Sprites;

/// <summary>A turn or mirror a gesture applies to a cell: what Copy to... offers, and the cell actions' buttons.</summary>
public enum SpriteCellTurn : byte
{
    AsItIs,
    TurnClockwise,
    Turn180,
    TurnAnticlockwise,
    MirrorLeftRight,
    MirrorTopBottom,
}

/// <summary>What a gesture makes of a sprite: the sprite as it will be and the cell to select after, or why it was refused.</summary>
/// <param name="Entry">The sprite after the edit; null when it was refused.</param>
/// <param name="Description">The edit as Undo and Changes name it, or the refusal.</param>
/// <param name="Selects">The cell to select after the edit; null to keep the selection.</param>
public sealed record SpriteEditResult(SpriteManifestEntry? Entry, string Description, SpriteCellSelection? Selects = null)
{
    public bool IsRefused => Entry is null;

    public static SpriteEditResult Refused(string reason) => new(null, reason);
}

/// <summary>
/// Every gesture of the Sprites tab as a function from the sprite as it is to the sprite as it will be (or a refusal), with
/// no UI in it: the tab writes the result back through the codec as one undo step.
/// </summary>
/// <remarks>
/// A part is 0 (the sprite's own cells, a wall's face) or 1 (a wall's top). A linked part's cells are its variant sets one
/// after another, a set's worth of slots each, a null for an empty slot. A set's tint is its cells': a piece put in a set takes
/// the tint its other pieces have.
/// </remarks>
public static class SpritePartEdits
{
    /// <summary>What an entry is: a wall when it has a top, a linked set when its own cells link, else options.</summary>
    public static SpriteEntryKind KindOf(SpriteManifestEntry entry) =>
        entry.Top is not null ? SpriteEntryKind.Wall : entry.Linking != SpriteLinking.None ? SpriteEntryKind.LinkedSet : SpriteEntryKind.Options;

    /// <summary>Part partIndex of entry: its face for 0, its top for 1; null when it has no such part.</summary>
    public static SpriteManifestPart? PartOf(SpriteManifestEntry entry, int partIndex) => partIndex switch
    {
        0 => entry.Face,
        1 => entry.Top,
        _ => null,
    };

    /// <summary>entry with part partIndex replaced by part.</summary>
    public static SpriteManifestEntry WithPart(SpriteManifestEntry entry, int partIndex, SpriteManifestPart part) =>
        partIndex == 0
            ? entry with
            {
                Cells = part.Cells,
                PixelsPerTile = part.PixelsPerTile,
                PivotX = part.PivotX,
                PivotY = part.PivotY,
                Linking = part.Linking,
                ColumnSpan = part.ColumnSpan,
                RowSpan = part.RowSpan,
                VariantWeights = part.VariantWeights,
                EdgeThicknessPixels = part.EdgeThicknessPixels,
            }
            : entry with { Top = part };

    /// <summary>
    /// What a press on the sheet places: from start to end (grid cells, in either order) for a drag, or, for a click (start
    /// equal to end), span grid cells from start -- refused when that runs off the sheet.
    /// </summary>
    /// <param name="sheetPixels">The sheet's size in pixels.</param>
    public static SpriteManifestCell? CellBetween(SpriteSheetRecord sheet, (int Width, int Height) sheetPixels, (int Column, int Row) start, (int Column, int Row) end, (int Columns, int Rows) span)
    {
        if (start != end)
        {
            return SpriteManifestCell.Spanning(sheet.Id, start.Column, start.Row, end.Column, end.Row);
        }

        var lastColumn = start.Column + Math.Max(1, span.Columns) - 1;
        var lastRow = start.Row + Math.Max(1, span.Rows) - 1;
        return lastColumn >= sheet.ColumnsAcross(sheetPixels.Width) || lastRow >= sheet.RowsDown(sheetPixels.Height)
            ? null
            : SpriteManifestCell.Spanning(sheet.Id, start.Column, start.Row, lastColumn, lastRow);
    }

    /// <summary>
    /// Where a one-grid-cell cell added after neighbour goes on sheet: just right of its span, else the first column of the
    /// row below its span, else neighbour's own place -- never off the sheet's grid. With no size known (sheetPixels null),
    /// just right of its span.
    /// </summary>
    /// <param name="sheetPixels">The sheet's size in pixels; null when its file isn't loaded.</param>
    public static (int Column, int Row) NextCellAfter(SpriteManifestCell neighbour, SpriteSheetRecord sheet, (int Width, int Height)? sheetPixels)
    {
        var right = neighbour.Column + neighbour.EffectiveColumnSpan;
        if (sheetPixels is not { } pixels)
        {
            return (right, neighbour.Row);
        }

        var columns = sheet.ColumnsAcross(pixels.Width);
        var rows = sheet.RowsDown(pixels.Height);
        if (right < columns && neighbour.Row < rows)
        {
            return (right, neighbour.Row);
        }

        var below = neighbour.Row + neighbour.EffectiveRowSpan;
        return below < rows && columns > 0 ? (0, below) : (neighbour.Column, neighbour.Row);
    }

    /// <summary>
    /// Puts cell into part partIndex at target: an options part gains it as a new option (refused when an option already
    /// draws exactly that picture, which would double its odds); a linked part's slot target takes it, in that set's tint.
    /// </summary>
    public static SpriteEditResult Place(SpriteManifestEntry entry, int partIndex, SpriteCellSelection? target, SpriteManifestCell cell)
    {
        if (PartOf(entry, partIndex) is not { } part)
        {
            return SpriteEditResult.Refused("The sprite has no such part.");
        }

        if (SpriteEntryView.LayoutOf(part.Linking) is not { } layout)
        {
            if (entry.Sizes.Count > 0 && part.Cells.Count > 0)
            {
                return SpriteEditResult.Refused(OneCellWithSizes);
            }

            if (part.Cells.FindIndex(existing => existing == cell) is var identical and >= 0)
            {
                return SpriteEditResult.Refused($"That exact option is already option {identical + 1}; adding it again would double its odds.");
            }

            List<SpriteManifestCell?> options = [.. part.Cells, cell];
            return new SpriteEditResult(WithPart(entry, partIndex, part with { Cells = options }), "Add an option", new SpriteCellSelection(partIndex, options.Count - 1));
        }

        var slot = target is { } selected && selected.PartIndex == partIndex ? selected.CellIndex : layout.DefaultSelectedMask;
        var cells = PaddedTo(part.Cells, (slot / layout.SlotCount + 1) * layout.SlotCount);
        cells[slot] = cell with { Tint = SetTintOf(cells, layout, slot / layout.SlotCount) ?? cell.Tint };
        return new SpriteEditResult(WithPart(entry, partIndex, part with { Cells = cells }), $"Fill slot {layout.Describe(slot % layout.SlotCount)}", new SpriteCellSelection(partIndex, slot));
    }

    /// <summary>Removes cell cellIndex of part partIndex: an option goes from the list, a linked slot is emptied.</summary>
    public static SpriteEditResult Remove(SpriteManifestEntry entry, int partIndex, int cellIndex)
    {
        if (PartOf(entry, partIndex) is not { } part || cellIndex < 0 || cellIndex >= part.Cells.Count || part.Cells[cellIndex] is null)
        {
            return SpriteEditResult.Refused("There is no cell there to remove.");
        }

        List<SpriteManifestCell?> cells = [.. part.Cells];
        if (SpriteEntryView.LayoutOf(part.Linking) is { } layout)
        {
            cells[cellIndex] = null;
            return new SpriteEditResult(WithPart(entry, partIndex, part with { Cells = cells }), $"Empty slot {layout.Describe(cellIndex % layout.SlotCount)}", new SpriteCellSelection(partIndex, cellIndex));
        }

        cells.RemoveAt(cellIndex);
        return new SpriteEditResult(WithPart(entry, partIndex, part with { Cells = cells }), $"Remove option {cellIndex + 1}", cells.Count > 0 ? new SpriteCellSelection(partIndex, Math.Min(cellIndex, cells.Count - 1)) : null);
    }

    /// <summary>Why a sprite with sizes takes no second cell.</summary>
    public const string OneCellWithSizes = "A sprite with sizes has exactly one cell, the picture its sizes repeat: remove its sizes before adding another option.";

    /// <summary>Whether entry may have sizes: it is one cell, neither linked nor a wall.</summary>
    public static bool CanHaveSizes(SpriteManifestEntry entry) => KindOf(entry) == SpriteEntryKind.Options && entry.Cells is [not null];

    /// <summary>
    /// Adds the next size entry lacks: the smallest whose sheet is held, its path the sprite's own sheet's with another size
    /// after its "@" ("icons/@128.png", "icons/@24.png"), cut at the same column and row. With no such sheet it starts as the
    /// sprite's own cell, to be pointed at another.
    /// </summary>
    public static SpriteEditResult AddSize(SpriteManifestEntry entry, SpriteSheets sheets)
    {
        if (!CanHaveSizes(entry))
        {
            return SpriteEditResult.Refused("Only a sprite of one cell, neither linked nor a wall, has sizes.");
        }

        var own = entry.Cells[0]!;
        if (sheets.SheetOf(own) is not { } ownSheet)
        {
            return SpriteEditResult.Refused("The sprite's own cell is on a sheet no record holds; choose its sheet first.");
        }

        var ownPixels = PixelsOf(own, ownSheet);
        var next = sheets.All
            .Select(sheet => (Cell: own with { SheetId = sheet.Id }, Sheet: sheet))
            .Select(static candidate => (candidate.Cell, candidate.Sheet, Pixels: PixelsOf(candidate.Cell, candidate.Sheet)))
            .Where(candidate => candidate.Pixels != ownPixels
                && ownSheet.Path.Contains($"@{ownPixels}", StringComparison.Ordinal)
                && candidate.Sheet.Path == ownSheet.Path.Replace($"@{ownPixels}", $"@{candidate.Pixels}", StringComparison.Ordinal)
                && entry.Sizes.All(size => size.Pixels != candidate.Pixels))
            .OrderBy(static candidate => candidate.Pixels)
            .Select(static candidate => new SpriteManifestSize(candidate.Pixels, candidate.Cell))
            .FirstOrDefault();
        if (next is null && entry.Sizes.Any(size => size.Pixels == ownPixels))
        {
            return SpriteEditResult.Refused($"No other held sheet has this picture at a size it lacks. Pick its {ownPixels} px size, then click the picture it should draw on another sheet.");
        }

        next ??= new SpriteManifestSize(ownPixels, own);
        return WithSizes(entry, [.. entry.Sizes, next], next, $"Add the {next.Pixels} px size");
    }

    /// <summary>Points size sizeIndex at cell, keeping its turn, flips and tint, and makes it as many pixels as cell is; refused when another size already is.</summary>
    public static SpriteEditResult PlaceSize(SpriteManifestEntry entry, int sizeIndex, SpriteManifestCell cell, SpriteSheets sheets)
    {
        if (sizeIndex < 0 || sizeIndex >= entry.Sizes.Count || sheets.SheetOf(cell) is not { } sheet)
        {
            return SpriteEditResult.Refused("There is no size there to place.");
        }

        var pixels = PixelsOf(cell, sheet);
        List<SpriteManifestSize> sizes = [.. entry.Sizes];
        if (sizes.Where((size, index) => index != sizeIndex && size.Pixels == pixels).Any())
        {
            return SpriteEditResult.Refused($"The sprite already has a {pixels} px size, and that cell is {pixels} px: pick that size to change it.");
        }

        var placed = new SpriteManifestSize(pixels, sizes[sizeIndex].Cell with { SheetId = cell.SheetId, Column = cell.Column, Row = cell.Row, ColumnSpan = cell.ColumnSpan, RowSpan = cell.RowSpan });
        sizes[sizeIndex] = placed;
        return WithSizes(entry, sizes, placed, $"Place the {pixels} px size");
    }

    public static SpriteEditResult RemoveSize(SpriteManifestEntry entry, int sizeIndex)
    {
        if (sizeIndex < 0 || sizeIndex >= entry.Sizes.Count)
        {
            return SpriteEditResult.Refused("There is no size there to remove.");
        }

        List<SpriteManifestSize> sizes = [.. entry.Sizes];
        sizes.RemoveAt(sizeIndex);
        return new SpriteEditResult(entry with { Sizes = sizes }, $"Remove the {entry.Sizes[sizeIndex].Pixels} px size", sizes.Count > 0 ? SpriteCellSelection.OfSize(Math.Min(sizeIndex, sizes.Count - 1)) : new SpriteCellSelection(0, 0));
    }

    /// <summary>entry with sizes, smallest first, changed selected after.</summary>
    private static SpriteEditResult WithSizes(SpriteManifestEntry entry, IEnumerable<SpriteManifestSize> sizes, SpriteManifestSize changed, string description)
    {
        List<SpriteManifestSize> ordered = [.. sizes.OrderBy(static size => size.Pixels)];
        return new SpriteEditResult(entry with { Sizes = ordered }, description, SpriteCellSelection.OfSize(ordered.FindIndex(size => ReferenceEquals(size, changed))));
    }

    private static int PixelsOf(SpriteManifestCell cell, SpriteSheetRecord sheet) => Math.Max(cell.SourceWidthOn(sheet), cell.SourceHeightOn(sheet));

    /// <summary>cell turned or mirrored by turn.</summary>
    public static SpriteManifestCell Turned(SpriteManifestCell cell, SpriteCellTurn turn) => turn switch
    {
        SpriteCellTurn.TurnClockwise => cell.RotatedClockwise(),
        SpriteCellTurn.Turn180 => cell.RotatedClockwise().RotatedClockwise(),
        SpriteCellTurn.TurnAnticlockwise => cell.RotatedCounterClockwise(),
        SpriteCellTurn.MirrorLeftRight => cell.MirroredHorizontally(),
        SpriteCellTurn.MirrorTopBottom => cell.MirroredVertically(),
        _ => cell,
    };

    public static bool IsQuarterTurn(SpriteCellTurn turn) => turn is SpriteCellTurn.TurnClockwise or SpriteCellTurn.TurnAnticlockwise;

    /// <summary>How turn reads: "Turned 90° clockwise", "Mirrored left-right".</summary>
    public static string TextOf(SpriteCellTurn turn) => turn switch
    {
        SpriteCellTurn.TurnClockwise => "Turned 90° clockwise",
        SpriteCellTurn.Turn180 => "Turned 180°",
        SpriteCellTurn.TurnAnticlockwise => "Turned 90° anticlockwise",
        SpriteCellTurn.MirrorLeftRight => "Mirrored left-right",
        SpriteCellTurn.MirrorTopBottom => "Mirrored top-bottom",
        _ => "As it is",
    };

    /// <summary>The tint a linked part's variant set has -- its first filled piece's -- null for none.</summary>
    public static string? SetTintOf(IReadOnlyList<SpriteManifestCell?> cells, SpriteLinkLayout layout, int set) =>
        cells.Skip(set * layout.SlotCount).Take(layout.SlotCount).OfType<SpriteManifestCell>().FirstOrDefault()?.Tint;

    /// <summary>Tints every piece of variant set set of part partIndex with tint ("#RRGGBB"; null for none).</summary>
    public static SpriteEditResult TintSet(SpriteManifestEntry entry, int partIndex, int set, string? tint)
    {
        if (PartOf(entry, partIndex) is not { } part || SpriteEntryView.LayoutOf(part.Linking) is not { } layout)
        {
            return SpriteEditResult.Refused("Only a linked part's variant sets have a tint.");
        }

        List<SpriteManifestCell?> cells = [.. part.Cells];
        for (var index = set * layout.SlotCount; index < Math.Min(cells.Count, (set + 1) * layout.SlotCount); index++)
        {
            if (cells[index] is { } cell)
            {
                cells[index] = cell with { Tint = tint };
            }
        }

        return new SpriteEditResult(WithPart(entry, partIndex, part with { Cells = cells }), tint is null ? $"Untint variant set {set + 1}" : $"Tint variant set {set + 1}");
    }

    /// <summary>Fills every empty slot of every variant set of part partIndex from that set's filled ones (SlotFiller); refused when nothing would be filled.</summary>
    public static SpriteEditResult FillEmpty(SpriteManifestEntry entry, int partIndex, bool mirrorLeftRight, bool mirrorTopBottom, bool turns, Func<SpriteManifestCell, bool> canQuarterTurn)
    {
        if (PartOf(entry, partIndex) is not { } part || SpriteEntryView.LayoutOf(part.Linking) is not { } layout)
        {
            return SpriteEditResult.Refused("Only a linked part has slots to fill.");
        }

        var cells = PaddedTo(part.Cells, Math.Max(1, (part.Cells.Count + layout.SlotCount - 1) / layout.SlotCount) * layout.SlotCount);
        var filled = 0;
        for (var start = 0; start < cells.Count; start += layout.SlotCount)
        {
            var slots = cells.Skip(start).Take(layout.SlotCount).ToArray();
            filled += SlotFiller.FillEmptySlots(layout, slots, mirrorLeftRight, mirrorTopBottom, turns, canQuarterTurn);
            for (var mask = 0; mask < slots.Length; mask++)
            {
                cells[start + mask] = slots[mask];
            }
        }

        return filled == 0
            ? SpriteEditResult.Refused("No empty slot can be filled from the filled ones with those choices.")
            : new SpriteEditResult(WithPart(entry, partIndex, part with { Cells = cells }), filled == 1 ? "Fill 1 empty slot" : $"Fill {filled} empty slots");
    }

    /// <summary>Copies the piece in slot sourceIndex of part partIndex, turned by turn, into the slots targetMasks of its own variant set; refused when a quarter turn would need a square cell it isn't.</summary>
    public static SpriteEditResult CopyTo(SpriteManifestEntry entry, int partIndex, int sourceIndex, IReadOnlyCollection<int> targetMasks, SpriteCellTurn turn, Func<SpriteManifestCell, bool> canQuarterTurn)
    {
        if (PartOf(entry, partIndex) is not { } part || SpriteEntryView.LayoutOf(part.Linking) is not { } layout || sourceIndex < 0 || sourceIndex >= part.Cells.Count || part.Cells[sourceIndex] is not { } piece)
        {
            return SpriteEditResult.Refused("Pick a filled slot of a linked part to copy.");
        }

        if (targetMasks.Count == 0)
        {
            return SpriteEditResult.Refused("No slot was chosen to copy into.");
        }

        if (IsQuarterTurn(turn) && !canQuarterTurn(piece))
        {
            return SpriteEditResult.Refused("A quarter turn needs a square cell: the game refuses a turned cell that isn't square.");
        }

        var setStart = sourceIndex / layout.SlotCount * layout.SlotCount;
        var cells = PaddedTo(part.Cells, setStart + layout.SlotCount);
        var copied = Turned(piece, turn);
        foreach (var mask in targetMasks)
        {
            cells[setStart + mask] = copied;
        }

        return new SpriteEditResult(WithPart(entry, partIndex, part with { Cells = cells }), targetMasks.Count == 1 ? $"Copy {layout.Describe(sourceIndex % layout.SlotCount)} to 1 slot" : $"Copy {layout.Describe(sourceIndex % layout.SlotCount)} to {targetMasks.Count} slots");
    }

    /// <summary>Sets part partIndex's pivot to (x, y), in its cells' pixels; refused while it has no Pixels per tile, which the pivot needs.</summary>
    public static SpriteEditResult SetPivot(SpriteManifestEntry entry, int partIndex, int x, int y) =>
        PartOf(entry, partIndex) is { PixelsPerTile: null }
            ? SpriteEditResult.Refused("A pivot places a cell only with Pixels per tile set: without it the cell is stretched to its footprint. Set Pixels per tile first.")
            : PartOf(entry, partIndex) is { } part
            ? new SpriteEditResult(WithPart(entry, partIndex, part with { PivotX = Math.Max(0, x), PivotY = Math.Max(0, y) }), $"Set the pivot to ({Math.Max(0, x)}, {Math.Max(0, y)})")
            : SpriteEditResult.Refused("The sprite has no such part.");

    /// <summary>
    /// entry reshaped as kind: options become a linked set's variant sets, one option each in its fallback slot (a wall's face:
    /// its standalone slot), and a linked set or wall becomes its filled pieces as options, each once; a Cardinal linked set
    /// becomes a wall's top and a wall's top a linked set (an empty top: its face's pieces, one set each). Placement and names are kept.
    /// </summary>
    public static SpriteEditResult ChangeKind(SpriteManifestEntry entry, SpriteEntryKind kind)
    {
        var current = KindOf(entry);
        if (current == kind)
        {
            return SpriteEditResult.Refused($"The sprite is already {TextOf(kind)}.");
        }

        if (entry.Sizes.Count > 0 && kind != SpriteEntryKind.Options)
        {
            return SpriteEditResult.Refused($"Only a sprite of one cell has sizes: remove this one's sizes before making it {TextOf(kind)}.");
        }

        var face = entry.Face;
        var changed = kind switch
        {
            SpriteEntryKind.Options => WithPart(entry, 0, AsOptions(entry.Top is { } top ? face with { Cells = [.. face.Cells, .. top.Cells] } : face)) with { Top = null },
            SpriteEntryKind.LinkedSet => current == SpriteEntryKind.Wall
                ? WithPart(entry, 0, entry.Top!.Cells.Any(static cell => cell is not null) ? entry.Top : AsLinked(face, SpriteLinkLayout.Cardinal)) with { Top = null }
                : WithPart(entry, 0, AsLinked(face, SpriteLinkLayout.Cardinal)),
            _ => current == SpriteEntryKind.LinkedSet && face.Linking == SpriteLinking.Cardinal
                ? WithPart(entry, 0, new SpriteManifestPart([], face.PixelsPerTile, face.PivotX, face.PivotY, SpriteLinking.Horizontal)) with { Top = face }
                : WithPart(entry, 0, face.Linking == SpriteLinking.Horizontal ? face : AsLinked(face, SpriteLinkLayout.Horizontal)) with { Top = new SpriteManifestPart([], face.PixelsPerTile, Linking: SpriteLinking.Cardinal) },
        };

        return new SpriteEditResult(changed, $"Make the sprite {TextOf(kind)}", new SpriteCellSelection(0, 0));
    }

    /// <summary>"options", "a linked set", "a wall".</summary>
    public static string TextOf(SpriteEntryKind kind) => kind switch
    {
        SpriteEntryKind.LinkedSet => "a linked set",
        SpriteEntryKind.Wall => "a wall",
        _ => "options",
    };

    private static SpriteManifestPart AsOptions(SpriteManifestPart part) =>
        part with { Cells = [.. part.Cells.OfType<SpriteManifestCell>().Distinct()], Linking = SpriteLinking.None, VariantWeights = null, EdgeThicknessPixels = null };

    private static SpriteManifestPart AsLinked(SpriteManifestPart part, SpriteLinkLayout layout)
    {
        var cells = new List<SpriteManifestCell?>();
        foreach (var option in part.Cells.OfType<SpriteManifestCell>())
        {
            var set = layout.NewVariantSet();
            set[layout.DefaultSelectedMask] = option;
            cells.AddRange(set);
        }

        return part with { Cells = cells, Linking = layout.Linking, VariantWeights = null, EdgeThicknessPixels = null };
    }

    private static List<SpriteManifestCell?> PaddedTo(IReadOnlyList<SpriteManifestCell?> cells, int count)
    {
        List<SpriteManifestCell?> padded = [.. cells];
        while (padded.Count < count)
        {
            padded.Add(null);
        }

        return padded;
    }
}
