using SpriteFormat;

namespace Workshop.Sprites;

/// <summary>One cell of a sprite: which part (a wall's face 0, its top 1; every other sprite's cells are part 0) and which of its cells, in list order -- a linked part's slot, a variant set's worth of slots apart; or, as part SizesPartIndex, one of its sizes.</summary>
public readonly record struct SpriteCellSelection(int PartIndex, int CellIndex)
{
    /// <summary>The part a sprite's sizes (SpriteManifestEntry.Sizes) are selected as, past any part a sprite has.</summary>
    public const int SizesPartIndex = 2;

    /// <summary>The size at sizeIndex, in list order.</summary>
    public static SpriteCellSelection OfSize(int sizeIndex) => new(SizesPartIndex, sizeIndex);

    /// <summary>Whether it names one of the sprite's sizes rather than a cell of a part.</summary>
    public bool IsSize => PartIndex == SizesPartIndex;

    /// <summary>Every cell of view's parts that holds one, in order: part by part, then list order -- what "Cell N of M" counts.</summary>
    public static IReadOnlyList<SpriteCellSelection> AllOf(SpriteEntryView view)
    {
        var cells = new List<SpriteCellSelection>();
        for (var partIndex = 0; partIndex < view.Parts.Count; partIndex++)
        {
            var partCells = view.Parts[partIndex].Part.Cells;
            for (var cellIndex = 0; cellIndex < partCells.Count; cellIndex++)
            {
                if (partCells[cellIndex] is not null)
                {
                    cells.Add(new SpriteCellSelection(partIndex, cellIndex));
                }
            }
        }

        return cells;
    }

    /// <summary>selection when it names a cell of view that holds one, or a linked part's slot (empty or not), else view's first; null when view holds none.</summary>
    public static SpriteCellSelection? Resolve(SpriteEntryView view, SpriteCellSelection? selection) =>
        selection is { } selected && (selected.CellIn(view) is not null || selected.IsSlotIn(view)) ? selected : AllOf(view) is [var first, ..] ? first : null;

    /// <summary>The cell after (step 1) or before (step -1) selection among view's cells, wrapping; selection itself when it is the only one.</summary>
    public static SpriteCellSelection? Step(SpriteEntryView view, SpriteCellSelection? selection, int step)
    {
        var cells = AllOf(view);
        if (cells.Count == 0)
        {
            return null;
        }

        var index = selection is { } selected ? IndexIn(cells, selected) : -1;
        return index < 0 ? cells[0] : cells[((index + step) % cells.Count + cells.Count) % cells.Count];
    }

    /// <summary>Whether it names a slot of one of view's linked parts, empty or filled -- up to the end of its last variant set, past the cells listed so far.</summary>
    public bool IsSlotIn(SpriteEntryView view) =>
        PartIndex >= 0 && PartIndex < view.Parts.Count && view.Parts[PartIndex] is { Layout: { } layout } part
        && CellIndex >= 0 && CellIndex < SpriteCellPicker.SetsShown(part.Part.Cells.Count, layout) * layout.SlotCount;

    /// <summary>The cell it names in view; null when view has no such part or cell, or that slot is empty.</summary>
    public SpriteManifestCell? CellIn(SpriteEntryView view) =>
        IsSize
            ? CellIndex >= 0 && CellIndex < view.Entry.Sizes.Count ? view.Entry.Sizes[CellIndex].Cell : null
            : PartIndex >= 0 && PartIndex < view.Parts.Count && CellIndex >= 0 && CellIndex < view.Parts[PartIndex].Part.Cells.Count
            ? view.Parts[PartIndex].Part.Cells[CellIndex]
            : null;

    /// <summary>
    /// Where it is among view's cells, as Sprite Details heads it: "Cell 3 of 5", with a wall's part first ("Top: cell 3 of
    /// 20"), and for a linked part the slot it fills ("slot N+E, set 1"); an empty slot is counted among nothing ("empty: slot
    /// N+E, set 1"). A size reads "Size 24 px (2 of 5)".
    /// </summary>
    public string Describe(SpriteEntryView view)
    {
        if (IsSize)
        {
            return $"Size {view.Entry.Sizes[CellIndex].Pixels} px ({CellIndex + 1} of {view.Entry.Sizes.Count})";
        }

        var cells = AllOf(view);
        var index = IndexIn(cells, this);
        var position = index < 0 ? "empty" : $"cell {index + 1} of {cells.Count}";
        var part = view.Parts[PartIndex];
        var text = part.Layout is { } layout
            ? $"{position}: slot {layout.Describe(CellIndex % layout.SlotCount)}, set {CellIndex / layout.SlotCount + 1}"
            : position;
        return view.Kind == SpriteEntryKind.Wall ? $"{part.Label}: {text}" : char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static int IndexIn(IReadOnlyList<SpriteCellSelection> cells, SpriteCellSelection selection)
    {
        for (var index = 0; index < cells.Count; index++)
        {
            if (cells[index] == selection)
            {
                return index;
            }
        }

        return -1;
    }
}
