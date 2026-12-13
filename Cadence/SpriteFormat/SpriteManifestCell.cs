namespace SpriteFormat;

/// <summary>One candidate spritesheet region for a manifest part: the rectangle of ColumnSpan x RowSpan grid cells of its sheet starting at (Column, Row), optionally flipped and then rotated, and tinted.</summary>
/// <remarks>
/// A span is 1 unless set, and absent from the JSON when it is 1; a span below 1 is read as 1 wherever a size is asked
/// (EffectiveColumnSpan). The transform is applied as a sprite batch applies one: flips first, then Rotation clockwise about the
/// centre. Rotation is 0, 90, 180 or 270, and 90/270 need a square source so the drawn size doesn't change. Pivot and placement are
/// measured on the transformed picture. The transform operations keep it canonical -- never both flips, which is a 180 rotation -- so
/// two cells that look the same compare equal.
///
/// The sheet is named by Guid (SheetId) and its grid is the sheet's (SpriteSheetRecord), so every size in pixels is asked with the sheet
/// (SourceRectangleOn, SourceWidthOn, ...).
/// </remarks>
public sealed record SpriteManifestCell(
    Guid SheetId,
    int Column,
    int Row,
    int ColumnSpan = 1,
    int RowSpan = 1,
    int Rotation = 0,
    bool FlipHorizontal = false,
    bool FlipVertical = false,
    string? Tint = null)
{
    /// <summary>The colour the cell's pixels are multiplied by, parsed from Tint ("#RRGGBB" or "#RRGGBBAA"); null for none or a malformed one. A linked set's cells share their set's.</summary>
    public SpriteColor? TintColor => Tint is { } text && SpriteTint.TryParse(text, out var tint) ? tint : null;

    public int EffectiveColumnSpan => Math.Max(1, ColumnSpan);

    public int EffectiveRowSpan => Math.Max(1, RowSpan);

    public int SourceWidthOn(SpriteSheetRecord sheet) => sheet.WidthOf(EffectiveColumnSpan);

    public int SourceHeightOn(SpriteSheetRecord sheet) => sheet.HeightOf(EffectiveRowSpan);

    /// <summary>The pixels the cell covers on sheet, before its transform.</summary>
    public SpriteSourceRectangle SourceRectangleOn(SpriteSheetRecord sheet) => new(sheet.LeftOf(Column), sheet.TopOf(Row), SourceWidthOn(sheet), SourceHeightOn(sheet));

    /// <summary>A quarter turn would change the drawn size, so it is allowed only on a square cell.</summary>
    public bool CanQuarterTurnOn(SpriteSheetRecord sheet) => SourceWidthOn(sheet) == SourceHeightOn(sheet);

    public bool IsTransformed => Rotation != 0 || FlipHorizontal || FlipVertical;

    /// <summary>The cell covering every grid cell between two corners, in either order.</summary>
    public static SpriteManifestCell Spanning(Guid sheetId, int firstColumn, int firstRow, int secondColumn, int secondRow)
    {
        var columnSpan = Math.Abs(firstColumn - secondColumn) + 1;
        var rowSpan = Math.Abs(firstRow - secondRow) + 1;
        return new SpriteManifestCell(
            sheetId,
            Math.Min(firstColumn, secondColumn),
            Math.Min(firstRow, secondRow),
            columnSpan,
            rowSpan);
    }

    /// <summary>The picture as it is now, turned a further quarter clockwise.</summary>
    public SpriteManifestCell RotatedClockwise() => WithTransform(Rotation + 90, FlipHorizontal, FlipVertical);

    public SpriteManifestCell RotatedCounterClockwise() => WithTransform(Rotation + 270, FlipHorizontal, FlipVertical);

    /// <summary>The picture as it is now, mirrored left to right: mirroring a rotated picture reverses its rotation and toggles the source's horizontal flip.</summary>
    public SpriteManifestCell MirroredHorizontally() => WithTransform(360 - Rotation, !FlipHorizontal, FlipVertical);

    public SpriteManifestCell MirroredVertically() => WithTransform(360 - Rotation, FlipHorizontal, !FlipVertical);

    public SpriteManifestCell WithoutTransform() => this with { Rotation = 0, FlipHorizontal = false, FlipVertical = false };

    private SpriteManifestCell WithTransform(int rotation, bool flipHorizontal, bool flipVertical)
    {
        if (flipHorizontal && flipVertical)
        {
            rotation += 180;
            flipHorizontal = false;
            flipVertical = false;
        }

        return this with { Rotation = ((rotation % 360) + 360) % 360, FlipHorizontal = flipHorizontal, FlipVertical = flipVertical };
    }
}
