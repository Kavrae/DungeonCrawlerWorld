using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Workshop.Sprites;

/// <summary>Where a preview draws a cell of an entry on a tile, as the game's map would, in any projection.</summary>
/// <param name="TopLeft">The top-left of where its picture is drawn.</param>
/// <param name="Size">The size it is drawn at.</param>
/// <param name="Pivot">Where its pivot stands on the screen; null for a picture that covers its ground with none.</param>
public readonly record struct SpritePreviewPlacement(Vector2 TopLeft, Vector2 Size, Vector2? Pivot)
{
    /// <summary>Where it is drawn, in whole pixels.</summary>
    public Rectangle Drawn => new((int)MathF.Round(TopLeft.X), (int)MathF.Round(TopLeft.Y), (int)MathF.Round(Size.X), (int)MathF.Round(Size.Y));

    /// <summary>Where cell, part's cell in slot, draws on the footprint of footprintTiles whose top-left tile is position, as transform lays the ground out.</summary>
    /// <remarks>
    /// An Edges piece stands on its own part of the footprint's anchor tile (SpriteEdgeSlabs), its pivot on that ground's south
    /// corner. Anything else is placed on the footprint: a floor's picture (LiesFlat) over it, the rest upright.
    /// </remarks>
    /// <param name="slot">The cell's place in its variant set: which piece of an Edges set it is.</param>
    public static SpritePreviewPlacement Of(ITileProjection projection, TileScreenTransform transform, Point position, Point footprintTiles, SpriteEntryPartView part, SpriteManifestCell cell, int slot, SpriteSheetRecord sheet)
    {
        var sourceSize = new Point(cell.SourceWidthOn(sheet), cell.SourceHeightOn(sheet));
        var placement = part.Part.PlacementFor(cell, sheet);
        var footprint = projection.FootprintOnScreen(transform, new Point(position.X, position.Y - part.RaisedRows), footprintTiles);
        if (part.Part.Linking == SpriteLinking.Edges && placement is { } slabPlacement)
        {
            var anchor = projection.AnchorTileOf(position, footprintTiles);
            var slab = SpriteEdgeSlabs.PieceFor(slot, part.Part.EdgeThicknessTiles);
            return OfSlab(projection, transform, new Vector2(anchor.X + slab.SouthColumn, anchor.Y + slab.SouthRow), slabPlacement, sourceSize);
        }

        if (LiesFlat(projection, part.Part, sourceSize))
        {
            return new SpritePreviewPlacement(footprint.TopLeft, footprint.Size, null);
        }

        var upright = SpritePlacementMath.UprightPlacement(projection, sourceSize, placement);
        var (topLeft, size) = SpritePlacementMath.DrawnRectangle(projection, footprint, new Engine.Math.Vector2Byte((byte)footprintTiles.X, (byte)footprintTiles.Y), sourceSize, upright);
        if (placement is null)
        {
            return new SpritePreviewPlacement(topLeft, size, null);
        }

        var frame = projection.PlacementFrameFor(footprintTiles);
        var (pivot, _) = projection.SpriteBoxOnScreen(footprint, footprintTiles, new SpriteTileArea(frame.PivotX, frame.PivotY, frame.PivotX, frame.PivotY));
        return new SpritePreviewPlacement(topLeft, size, pivot);
    }

    /// <summary>Where a wall's piece of sourceSize draws standing with its pivot on southCorner, in tile coordinates.</summary>
    public static SpritePreviewPlacement OfSlab(ITileProjection projection, TileScreenTransform transform, Vector2 southCorner, SpritePlacement placement, Point sourceSize)
    {
        var pivot = transform.ToScreen(southCorner);
        var tileWidth = projection.FootprintOnScreen(transform, Point.Zero, new Point(1, 1)).TileScreenSize.X;
        var (topLeft, size) = SpritePlacementMath.RectangleOnPivot(pivot, sourceSize, placement, tileWidth);
        return new SpritePreviewPlacement(topLeft, size, pivot);
    }

    /// <summary>Whether a part's picture is a floor's, which the map lays over its tile: where sprites stand on their ground with it showing around their feet, one tile wide in a tile's own proportions, with no pivot to stand on.</summary>
    /// <remarks>A record doesn't say what it is used for. Where upright sprites fill their ground there is nothing to tell apart: a floor placed by its pixels per tile covers the same box.</remarks>
    public static bool LiesFlat(ITileProjection projection, SpriteManifestPart part, Point sourceSize)
    {
        if (projection.UprightSpritesFillTheirGround || part.PivotX is not null || part.PivotY is not null || (part.PixelsPerTile is { } pixelsPerTile && pixelsPerTile != sourceSize.X))
        {
            return false;
        }

        var tileSize = projection.FootprintOnScreen(projection.TransformFor(sourceSize.X), Point.Zero, new Point(1, 1)).TileScreenSize;
        return MathF.Abs(tileSize.Y - sourceSize.Y) < 0.5f;
    }

    /// <summary>The largest scale, in pixels a tile, at which content of sizeAtOnePixel -- its size at one pixel a tile -- fits in viewSize, on whole pixels where that is at least one step.</summary>
    public static int ScaleToFit(ITileProjection projection, Vector2 sizeAtOnePixel, Vector2 viewSize)
    {
        var scale = Math.Max(1, (int)MathF.Min(viewSize.X / sizeAtOnePixel.X, viewSize.Y / sizeAtOnePixel.Y));
        var step = projection.WholePixelScaleStep;
        return scale >= step ? scale / step * step : scale;
    }
}
