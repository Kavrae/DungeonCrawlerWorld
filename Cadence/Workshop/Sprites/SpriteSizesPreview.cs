using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI;
using Workshop.Palettes;

namespace Workshop.Sprites;

/// <summary>One size a sprite is previewed at, and the size of the picture an icon that large is drawn from: the same when it has that size.</summary>
public readonly record struct SpriteSizeShown(int Pixels, int DrawnFromPixels)
{
    public bool IsExact => Pixels == DrawnFromPixels;
}

/// <summary>A sprite as an icon, at its real pixels: at every size it has and every size the game draws icons at, on each background the game draws them on, a size it lacks marked with the one it is resized from.</summary>
public sealed class SpriteSizesPreview(ElementServices services)
    : Element(services)
{
    private const int Margin = 6;
    private const int Gap = 8;
    private const int MinimumColumnWidth = 44;
    private const int LabelLineHeight = 14;
    private const int LabelsHeight = LabelLineHeight * 2 + 2;
    private const int LabelFontSize = 10;

    private readonly FontStashTextMeasurer _fontMeasurer = services.FontService.GetTextMeasurer(services.FontService.GetFont(LabelFontSize));

    private readonly List<(SpriteSizeShown Size, string PixelsText, string? FromText)> _shown = [];
    private SpriteCellDrawer _drawer = null!;
    private IReadOnlyList<Color> _backgrounds = [];
    private IReadOnlyList<Point> _positions = [];
    private int _positionedWidth = -1;
    private int _stripHeight;
    private SpriteView? _icon;

    /// <summary>The sizes entry is previewed at, smallest first: its own cell's, its sizes' and gamePixels, each once; none when its cell's sheet isn't held.</summary>
    public static IReadOnlyList<SpriteSizeShown> SizesOf(SpriteManifestEntry entry, SpriteSheets sheets, IReadOnlyList<int> gamePixels)
    {
        if (entry.Cells is not [{ } own, ..] || sheets.SheetOf(own) is not { } sheet)
        {
            return [];
        }

        var ownPixels = Math.Max(own.SourceWidthOn(sheet), own.SourceHeightOn(sheet));
        var held = entry.Sizes.Select(static size => size.Pixels).ToList();
        return [.. held.Append(ownPixels).Concat(gamePixels).Distinct().Order().Select(pixels =>
            new SpriteSizeShown(pixels, held.Aggregate(ownPixels, (best, size) => SpriteSizes.IsBetterFor(pixels, size, best) ? size : best)))];
    }

    /// <summary>The height sizes take at width, once on each of backgroundCount backgrounds.</summary>
    public static float HeightOf(IReadOnlyList<SpriteSizeShown> sizes, float width, int backgroundCount) => PositionsIn(sizes, (int)width).Height * backgroundCount;

    public void Configure(SpriteCellDrawer drawer, IReadOnlyList<Color> backgrounds)
    {
        _drawer = drawer;
        _backgrounds = backgrounds;
        TooltipText = "The sprite as an icon, at its real pixels, on the greys the game draws icons on: every size it has, and every size the game asks for.\n\"from 44\" marks a size it lacks, resized from that one as it is drawn.";
    }

    /// <summary>Shows entry at sizes (SizesOf).</summary>
    public void Show(SpriteManifestEntry entry, IReadOnlyList<SpriteSizeShown> sizes)
    {
        _icon = _drawer.IconOf(entry);
        _shown.Clear();
        _shown.AddRange(sizes.Select(static size => (size, $"{size.Pixels} px", size.IsExact ? null : $"from {size.DrawnFromPixels}")));
        _positionedWidth = -1;
    }

    public override void DrawContent(GameTime gameTime) => DrawPreview(Render.Batch, (int)ContentSize.X);

    internal void DrawPreview<TTarget>(TTarget target, int width)
        where TTarget : ISpriteDrawTarget
    {
        if (_positionedWidth != width)
        {
            (_positions, _stripHeight) = PositionsIn([.. _shown.Select(static shown => shown.Size)], width);
            _positionedWidth = width;
        }

        for (var strip = 0; strip < _backgrounds.Count; strip++)
        {
            var top = strip * _stripHeight;
            target.FillRectangle(new Rectangle(0, top, width, _stripHeight), _backgrounds[strip], SpriteDrawStyle.Plain);
            for (var index = 0; index < _shown.Count; index++)
            {
                var (size, pixelsText, fromText) = _shown[index];
                var columnWidth = ColumnWidthOf(size);
                var column = new Vector2(_positions[index].X, _positions[index].Y + top);
                if (_icon is { } icon)
                {
                    _drawer.DrawIcon(target, icon, _fontMeasurer, column + new Vector2((columnWidth - size.Pixels) / 2, -size.Pixels), size.Pixels);
                }

                var lineSize = new Vector2(columnWidth, LabelLineHeight);
                LabelRenderer.DrawTextCentered(target, _fontMeasurer, pixelsText, column, lineSize, SpritesTabPalette.SizeLabel);
                if (fromText is not null)
                {
                    LabelRenderer.DrawTextCentered(target, _fontMeasurer, fromText, column + new Vector2(0f, LabelLineHeight), lineSize, SpritesTabPalette.ShrunkSizeLabel);
                }
            }
        }
    }

    private static int ColumnWidthOf(SpriteSizeShown size) => Math.Max(MinimumColumnWidth, size.Pixels);

    /// <summary>Where each size's labels start, its picture standing on that line, in rows that wrap at width; and the height of them all.</summary>
    internal static (IReadOnlyList<Point> Positions, int Height) PositionsIn(IReadOnlyList<SpriteSizeShown> sizes, int width)
    {
        var positions = new Point[sizes.Count];
        var top = Margin;
        var first = 0;
        while (first < sizes.Count)
        {
            var left = Margin;
            var rowPixels = 0;
            var next = first;
            while (next < sizes.Count && (next == first || left + ColumnWidthOf(sizes[next]) + Margin <= width))
            {
                positions[next].X = left;
                left += ColumnWidthOf(sizes[next]) + Gap;
                rowPixels = Math.Max(rowPixels, sizes[next].Pixels);
                next++;
            }

            for (var index = first; index < next; index++)
            {
                positions[index].Y = top + rowPixels;
            }

            top += rowPixels + LabelsHeight + Margin;
            first = next;
        }

        return (positions, top);
    }
}
