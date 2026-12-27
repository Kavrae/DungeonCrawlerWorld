using Engine.Content;

namespace SpriteFormat;

/// <summary>The Sprites and Sheets tables' owner: their codecs, declared under "Sprites" by whatever reads or edits the table, never by a game module (sprites are presentation content).</summary>
public sealed class SpriteContentTypes : IContentTypeOwner
{
    public const string OwnerName = "Sprites";

    public string Name => OwnerName;

    public void DeclareContentTypes(ContentTypeDeclarations contentTypes)
    {
        contentTypes.ContentVersion = 3;
        SpriteContentCodecs.Register(contentTypes);
    }
}

/// <summary>The codecs of the Sprites table -- an entry (one record), a wall's top (a part of it) and a cell -- and of the Sheets table.</summary>
/// <remarks>
/// A part's fields are written under the same keys on the entry (its face) and on its top. A cell names its sheet by Guid, a reference to
/// the Sheets table, whose record holds the path (relative to the spritesheets folder) and the grid's cell size, omitted at 16; a cell's
/// tint is packed RGBA, red in the low byte, omitted when white (none). An unfinished linked set's empty slots are written as null in their places.
/// </remarks>
public static class SpriteContentCodecs
{
    public const string NameKey = "n";
    public const string CellsKey = "c";
    public const string PixelsPerTileKey = "ppt";
    public const string PivotXKey = "px";
    public const string PivotYKey = "py";
    public const string LinkingKey = "lk";
    public const string ColumnSpanKey = "cs";
    public const string RowSpanKey = "rs";
    public const string VariantWeightsKey = "vw";
    public const string EdgeThicknessKey = "et";
    public const string TopKey = "top";
    public const string SizesKey = "sz";
    public const string SizePixelsKey = "s";
    public const string SizeCellKey = "c";

    public const string SheetKey = "sh";
    public const string ColumnKey = "x";
    public const string RowKey = "y";
    public const string SheetPathKey = "p";
    public const string SheetNameKey = "n";
    public const string CellWidthKey = "w";
    public const string CellHeightKey = "h";
    public const string MarginXKey = "ox";
    public const string MarginYKey = "oy";
    public const string SpacingXKey = "sx";
    public const string SpacingYKey = "sy";
    public const string SmoothKey = "sm";
    public const string RotationKey = "rot";
    public const string FlipHorizontalKey = "fh";
    public const string FlipVerticalKey = "fv";
    public const string TintKey = "tn";

    private const uint WhitePacked = 0xFFFFFFFF;

    public static void Register(ContentTypeDeclarations contentTypes)
    {
        contentTypes.RegisterValue(new SheetCodec());
        contentTypes.RegisterValue(new CellCodec());
        contentTypes.RegisterValue(new PartCodec());
        contentTypes.RegisterValue(new SizeCodec());
        contentTypes.RegisterValue(new EntryCodec());
    }

    private static IReadOnlyList<ContentField> PartFields =>
    [
        ContentField.ListOfOptional<SpriteManifestCell>(CellsKey, "Cells"),
        ContentField.OptionalInteger(PixelsPerTileKey, "Pixels per tile (how many of the cell's pixels make one map tile -- usually the art's tile size, 16 for Pixel Crawler -- so art larger than a tile reaches past it. None: the cell is stretched to fill the footprint)", minimum: 1),
        ContentField.OptionalInteger(PivotXKey, "Pivot X (the pixel column of the cell, from its left edge, that stands on the footprint: on its centre in an isometric view, on the centre of its bottom edge in a 3/4 one; for an isometric wall's piece, on the south corner of the ground it stands on. None: the cell's centre)", minimum: 0),
        ContentField.OptionalInteger(PivotYKey, "Pivot Y (the pixel row of the cell, from its top edge, that stands on the footprint: on its centre in an isometric view, on its bottom edge in a 3/4 one; for an isometric wall's piece, on the south corner of the ground it stands on. None: the cell's bottom edge)", minimum: 0),
        ContentField.Enum<SpriteLinking>(LinkingKey, "Linking (how a tile picks its cell: None, at random; Horizontal, by walls east and west; Cardinal, by the four sides joining; Edges, an isometric wall's slabs, one on each open side of the tile)"),
        ContentField.OptionalInteger(ColumnSpanKey, "Expected width (how many sheet grid cells wide every cell of this part should be. It overrides nothing: a cell whose own Width differs is a warning, and the game never reads it. None: the width most of its cells have)", minimum: 1),
        ContentField.OptionalInteger(RowSpanKey, "Expected height (how many sheet grid cells tall every cell of this part should be. It overrides nothing: a cell whose own Height differs is a warning, and the game never reads it. None: the height most of its cells have)", minimum: 1),
        ContentField.ListOf<int>(VariantWeightsKey, "Variant set chances (%) (none: equal)", ContentFieldKind.Integer),
        ContentField.OptionalInteger(EdgeThicknessKey, "Edge thickness (px) (Edges linking only: how thick a slab stands on the ground, in the cell's pixels. None: a quarter of Pixels per tile)", minimum: 1),
    ];

    private static void WritePart(ContentWriter writer, SpriteManifestPart part)
    {
        writer.ListWithEmpties(CellsKey, part.Cells);
        writer.OptionalInteger(PixelsPerTileKey, part.PixelsPerTile);
        writer.OptionalInteger(PivotXKey, part.PivotX);
        writer.OptionalInteger(PivotYKey, part.PivotY);
        writer.Enum(LinkingKey, part.Linking);
        writer.OptionalInteger(ColumnSpanKey, part.ColumnSpan > 0 ? part.ColumnSpan : null);
        writer.OptionalInteger(RowSpanKey, part.RowSpan > 0 ? part.RowSpan : null);
        writer.OptionalIntegerList(VariantWeightsKey, part.VariantWeights);
        writer.OptionalInteger(EdgeThicknessKey, part.EdgeThicknessPixels);
    }

    private static SpriteManifestPart ReadPart(ContentObject element) =>
        new(
            [.. element.ListWithEmpties<SpriteManifestCell>(CellsKey)],
            ToInt(element.OptionalInteger(PixelsPerTileKey)),
            ToInt(element.OptionalInteger(PivotXKey)),
            ToInt(element.OptionalInteger(PivotYKey)),
            element.Enum<SpriteLinking>(LinkingKey),
            ToInt(element.OptionalInteger(ColumnSpanKey)) ?? 0,
            ToInt(element.OptionalInteger(RowSpanKey)) ?? 0,
            element.OptionalIntegerList(VariantWeightsKey),
            ToInt(element.OptionalInteger(EdgeThicknessKey)));

    private static int? ToInt(long? value) => value is { } number ? (int)number : null;

    /// <summary>The packed colour tint's text names; white for none.</summary>
    /// <exception cref="InvalidOperationException">tint isn't #RRGGBB or #RRGGBBAA: writing it as white would lose it silently (SpriteManifestValidation refuses it first).</exception>
    private static uint PackTint(string? tint)
    {
        if (tint is null)
        {
            return WhitePacked;
        }

        return SpriteTint.TryParse(tint, out var color)
            ? color.R | ((uint)color.G << 8) | ((uint)color.B << 16) | ((uint)color.A << 24)
            : throw new InvalidOperationException($"A cell tinted '{tint}' can't be written; a tint is written #RRGGBB or #RRGGBBAA.");
    }

    private static string? UnpackTint(uint packed) =>
        packed == WhitePacked
            ? null
            : SpriteTint.Format(new SpriteColor((byte)packed, (byte)(packed >> 8), (byte)(packed >> 16), (byte)(packed >> 24)));

    private sealed class EntryCodec : ContentCodec<SpriteManifestEntry>
    {
        public override ContentSchema Schema { get; } = new(nameof(SpriteManifestEntry),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.Text(NameKey, "Name (unique display name)", isRequired: true),
            .. PartFields,
            ContentField.Object<SpriteManifestPart>(TopKey, "Top (a wall's top, drawn above its face: its own Linking and cells, apart from the face's)"),
            ContentField.ListOf<SpriteManifestSize>(SizesKey, "Sizes (the same picture made at other sizes, for an icon: it draws the one of exactly its size, else the next larger, else the largest, the sprite's own cell among them. Only for a sprite of one cell; the map ignores them)", ContentFieldKind.Object),
        ]);

        public override void WriteProperties(ContentWriter writer, SpriteManifestEntry value)
        {
            writer.Guid(ContentTable.IdKey, value.Id);
            writer.String(NameKey, value.Name);
            WritePart(writer, value.Face);
            writer.Object(TopKey, value.Top);
            writer.List(SizesKey, value.Sizes);
        }

        public override SpriteManifestEntry Read(ContentObject element)
        {
            var face = ReadPart(element);
            return new SpriteManifestEntry(
                element.String(NameKey),
                face.Cells,
                face.PixelsPerTile,
                face.PivotX,
                face.PivotY,
                face.Linking,
                element.Object<SpriteManifestPart>(TopKey),
                face.ColumnSpan,
                face.RowSpan,
                face.VariantWeights,
                face.EdgeThicknessPixels)
            {
                Id = element.Guid(ContentTable.IdKey),
                Sizes = element.List<SpriteManifestSize>(SizesKey),
            };
        }
    }

    private sealed class SizeCodec : ContentCodec<SpriteManifestSize>
    {
        public override ContentSchema Schema { get; } = new(nameof(SpriteManifestSize),
        [
            ContentField.Integer(SizePixelsKey, "Pixels (the longer edge of the cell, and the size of icon it is made for)", minimum: 1),
            ContentField.Object<SpriteManifestCell>(SizeCellKey, "Cell (the picture at this size)", isRequired: true),
        ]);

        public override void WriteProperties(ContentWriter writer, SpriteManifestSize value)
        {
            writer.Integer(SizePixelsKey, value.Pixels);
            writer.Object(SizeCellKey, value.Cell);
        }

        public override SpriteManifestSize Read(ContentObject element) =>
            new((int)element.Integer(SizePixelsKey), element.Object<SpriteManifestCell>(SizeCellKey)!);
    }

    private sealed class PartCodec : ContentCodec<SpriteManifestPart>
    {
        public override ContentSchema Schema { get; } = new(nameof(SpriteManifestPart), PartFields);

        public override void WriteProperties(ContentWriter writer, SpriteManifestPart value) => WritePart(writer, value);

        public override SpriteManifestPart Read(ContentObject element) => ReadPart(element);
    }

    private sealed class SheetCodec : ContentCodec<SpriteSheetRecord>
    {
        public override ContentSchema Schema { get; } = new(nameof(SpriteSheetRecord),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.Text(SheetNameKey, "Name (unique display name. None: the file name)"),
            ContentField.Text(SheetPathKey, "Relative Path (the PNG's path under Content/Spritesheets, '/' between folders)", isRequired: true),
            ContentField.Integer(CellWidthKey, "Cell width (px) (the width of one cell of the grid the sheet is cut into: a sprite's cell is a whole number of these across)", minimum: 1, defaultValue: SpriteSheetRecord.DefaultCellPixels),
            ContentField.Integer(CellHeightKey, "Cell height (px) (the height of one cell of the sheet's grid: a sprite's cell is a whole number of these down)", minimum: 1, defaultValue: SpriteSheetRecord.DefaultCellPixels),
            ContentField.Integer(MarginXKey, "Margin X (px) (the pixels left of the grid's first column: a border, or art drawn off the sheet's own grid)", minimum: 0),
            ContentField.Integer(MarginYKey, "Margin Y (px) (the pixels above the grid's first row)", minimum: 0),
            ContentField.Integer(SpacingXKey, "Spacing X (px) (the gap between one column of cells and the next, which the grid skips)", minimum: 0),
            ContentField.Integer(SpacingYKey, "Spacing Y (px) (the gap between one row of cells and the next)", minimum: 0),
            ContentField.Boolean(SmoothKey, "Smooth (painted art drawn smaller than it was made: mipmapped and sampled smoothly. Unticked: crisp pixel art)"),
        ]);

        public override void WriteProperties(ContentWriter writer, SpriteSheetRecord value)
        {
            writer.Guid(ContentTable.IdKey, value.Id);
            writer.String(SheetNameKey, value.Name);
            writer.String(SheetPathKey, value.Path);
            writer.Integer(CellWidthKey, value.CellWidth, SpriteSheetRecord.DefaultCellPixels);
            writer.Integer(CellHeightKey, value.CellHeight, SpriteSheetRecord.DefaultCellPixels);
            writer.Integer(MarginXKey, value.MarginX, 0);
            writer.Integer(MarginYKey, value.MarginY, 0);
            writer.Integer(SpacingXKey, value.SpacingX, 0);
            writer.Integer(SpacingYKey, value.SpacingY, 0);
            writer.Boolean(SmoothKey, value.Smooth);
        }

        public override SpriteSheetRecord Read(ContentObject element) =>
            new(
                element.String(SheetPathKey),
                (int)element.Integer(CellWidthKey, SpriteSheetRecord.DefaultCellPixels),
                (int)element.Integer(CellHeightKey, SpriteSheetRecord.DefaultCellPixels))
            {
                Id = element.Guid(ContentTable.IdKey),
                Name = element.String(SheetNameKey),
                MarginX = (int)element.Integer(MarginXKey, 0),
                MarginY = (int)element.Integer(MarginYKey, 0),
                SpacingX = (int)element.Integer(SpacingXKey, 0),
                SpacingY = (int)element.Integer(SpacingYKey, 0),
                Smooth = element.Boolean(SmoothKey),
            };
    }

    private sealed class CellCodec : ContentCodec<SpriteManifestCell>
    {
        public override ContentSchema Schema { get; } = new(nameof(SpriteManifestCell),
        [
            ContentField.Reference(SheetKey, "Sheet (the spritesheet this cell is cut from)", SpriteSheets.TableName, isRequired: true),
            ContentField.Integer(ColumnKey, "Column (the cell's column on the sheet's grid, from 0 at the left)", minimum: 0),
            ContentField.Integer(RowKey, "Row (the cell's row on the sheet's grid, from 0 at the top)", minimum: 0),
            ContentField.Integer(ColumnSpanKey, "Width (how many of the sheet's grid cells wide this cell is. It is what is drawn: a width other than the part's Expected width is only a warning)", minimum: 1, defaultValue: 1),
            ContentField.Integer(RowSpanKey, "Height (how many of the sheet's grid cells tall this cell is. It is what is drawn: a height other than the part's Expected height is only a warning)", minimum: 1, defaultValue: 1),
            ContentField.Integer(RotationKey, "Turn (degrees clockwise the cell is drawn turned)", minimum: 0, maximum: 270) with { IntegerChoices = [0, 90, 180, 270] },
            ContentField.Boolean(FlipHorizontalKey, "Flip left to right (draws the cell mirrored, its left side on the right)"),
            ContentField.Boolean(FlipVerticalKey, "Flip top to bottom (draws the cell upside down)"),
            ContentField.Color(TintKey, "Tint (multiplies the cell's colours: white draws it as it is on the sheet)", WhitePacked),
        ]);

        public override void WriteProperties(ContentWriter writer, SpriteManifestCell value)
        {
            writer.Guid(SheetKey, value.SheetId);
            writer.Integer(ColumnKey, value.Column);
            writer.Integer(RowKey, value.Row);
            writer.Integer(ColumnSpanKey, value.EffectiveColumnSpan, 1);
            writer.Integer(RowSpanKey, value.EffectiveRowSpan, 1);
            writer.Integer(RotationKey, value.Rotation);
            writer.Boolean(FlipHorizontalKey, value.FlipHorizontal);
            writer.Boolean(FlipVerticalKey, value.FlipVertical);
            writer.UnsignedInteger(TintKey, PackTint(value.Tint), WhitePacked);
        }

        public override SpriteManifestCell Read(ContentObject element) =>
            new(
                element.Guid(SheetKey),
                (int)element.Integer(ColumnKey),
                (int)element.Integer(RowKey),
                (int)element.Integer(ColumnSpanKey, 1),
                (int)element.Integer(RowSpanKey, 1),
                (int)element.Integer(RotationKey),
                element.Boolean(FlipHorizontalKey),
                element.Boolean(FlipVerticalKey),
                UnpackTint(element.UnsignedInteger(TintKey, WhitePacked)));
    }
}
