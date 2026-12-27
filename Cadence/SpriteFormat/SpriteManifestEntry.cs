using Engine.Content;

namespace SpriteFormat;

/// <summary>A named sprite: its cells (interchangeable options, or a linked set's pieces), how they are placed on the map, and, for a wall, its top.</summary>
/// <param name="PixelsPerTile">Source pixels per map tile; null stretches every cell to its footprint.</param>
/// <param name="PivotX">The source pixel, from a cell's left edge, that lands on the footprint's bottom-centre; null is the cell's horizontal centre.</param>
/// <param name="PivotY">The source pixel, from a cell's top edge, that lands on the footprint's bottom-centre, or in an isometric view its centre; null is the cell's bottom edge.</param>
/// <param name="Linking">Cardinal or Horizontal makes Cells sets of joined-sides pieces, Edges sets of an isometric wall's slabs, rather than interchangeable options.</param>
/// <param name="Top">A wall's top face, authored apart from its face (this entry's own cells): drawn on the tile directly above the face's highest row.</param>
/// <param name="ColumnSpan">The span a tool fills this entry's cells with (0 means 1). Authoring only: the game ignores it, since each cell carries its own span.</param>
/// <param name="RowSpan">See ColumnSpan.</param>
/// <param name="VariantWeights">For a linked part, each variant set's chance in whole percent, adding up to 100; null for equal chances (SpriteLinks.SetIndexFor). Top carries its own.</param>
/// <param name="EdgeThicknessPixels">See SpriteManifestPart.</param>
/// <remarks>
/// Placement and linking belong to the entry rather than a cell because every option of an entry shares one canvas layout.
/// A linked set saved unfinished holds null for each empty slot, which every lookup treats as a miss. Which structures join each
/// other is the game's to say, not the art's: the manifest only says how a piece looks for each combination of joined sides.
/// </remarks>
public sealed record SpriteManifestEntry(
    string Name,
    List<SpriteManifestCell?> Cells,
    int? PixelsPerTile = null,
    int? PivotX = null,
    int? PivotY = null,
    SpriteLinking Linking = SpriteLinking.None,
    SpriteManifestPart? Top = null,
    int ColumnSpan = 0,
    int RowSpan = 0,
    List<int>? VariantWeights = null,
    int? EdgeThicknessPixels = null)
{
    /// <summary>Mixed with a name to derive an entry's Guid (IdFor), so a derived sprite id never meets any other kind of derived id.</summary>
    private static readonly Guid NameIdNamespace = new("5d2c8a3e-7f41-4b6a-9e0d-3c1f8b72a419");

    /// <summary>The entry's identity in the Sprites table: what a record names it by. Its name is a label.</summary>
    public Guid Id { get; init; }

    /// <summary>The picture again, made to be drawn at other sizes: an icon draws from the one that fits it best, its ordinary cell when none does. The map never reads them.</summary>
    public IReadOnlyList<SpriteManifestSize> Sizes { get; init; } = [];

    /// <summary>Every cell the entry holds: its own, its top's and its sizes'.</summary>
    public IEnumerable<SpriteManifestCell> AllCells => Cells.Concat(Top?.Cells ?? []).OfType<SpriteManifestCell>().Concat(Sizes.Select(static size => size.Cell));

    /// <summary>A Guid derived from a name alone: the id a sprite converted from the old manifest, or made by a tool that names it, is given.</summary>
    public static Guid IdFor(string name) => ContentGuid.Derive(NameIdNamespace, System.Text.Encoding.UTF8.GetBytes(name));

    /// <summary>The entry's own cells and placement as a part: the whole picture, or a wall's face.</summary>
    public SpriteManifestPart Face => new(Cells, PixelsPerTile, PivotX, PivotY, Linking, ColumnSpan, RowSpan, VariantWeights, EdgeThicknessPixels);

    /// <summary>How cell, drawn from sheet, draws relative to its footprint, or null when it stretches to fill it.</summary>
    public SpritePlacement? PlacementFor(SpriteManifestCell cell, SpriteSheetRecord sheet) => Face.PlacementFor(cell, sheet);
}
