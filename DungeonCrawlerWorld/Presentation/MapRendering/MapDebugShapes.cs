using Engine.Tiles;
using Microsoft.Xna.Framework;

namespace Presentation.MapRendering;

/// <summary>A straight debug line between two points in tile coordinates, where a whole number is a tile's corner.</summary>
public readonly record struct MapDebugLine(Vector2 Start, Vector2 End, Color Color);

/// <summary>Text beside the middle of the visible part of a line, on the side of it that Side, a direction in tiles, points to.</summary>
public readonly record struct MapDebugLabel(Vector2 LineStart, Vector2 LineEnd, Vector2 Side, string Text, Color Color);

/// <summary>The debug shapes to draw over the map this frame, refilled each frame by whatever has something to show.</summary>
public sealed class MapDebugShapes
{
    private readonly List<MapDebugLine> _lines = [];
    private readonly List<MapDebugLabel> _labels = [];

    public IReadOnlyList<MapDebugLine> Lines => _lines;

    public IReadOnlyList<MapDebugLabel> Labels => _labels;

    public void Clear()
    {
        _lines.Clear();
        _labels.Clear();
    }

    public void AddLabel(Vector2 lineStart, Vector2 lineEnd, Vector2 side, string text, Color color) => _labels.Add(new MapDebugLabel(lineStart, lineEnd, side, text, color));

    /// <summary>text inside each edge of bounds.</summary>
    public void AddLabelsInside(MapBounds bounds, string text, Color color)
    {
        var topLeft = new Vector2(bounds.MinX, bounds.MinY);
        var topRight = new Vector2(bounds.MaxX, bounds.MinY);
        var bottomRight = new Vector2(bounds.MaxX, bounds.MaxY);
        var bottomLeft = new Vector2(bounds.MinX, bounds.MaxY);
        AddLabel(topLeft, topRight, Vector2.UnitY, text, color);
        AddLabel(topRight, bottomRight, -Vector2.UnitX, text, color);
        AddLabel(bottomLeft, bottomRight, -Vector2.UnitY, text, color);
        AddLabel(topLeft, bottomLeft, Vector2.UnitX, text, color);
    }

    public void AddLine(Vector2 start, Vector2 end, Color color) => _lines.Add(new MapDebugLine(start, end, color));

    /// <summary>The four edges of bounds, on the boundary itself.</summary>
    public void AddOutline(MapBounds bounds, Color color)
    {
        var topLeft = new Vector2(bounds.MinX, bounds.MinY);
        var topRight = new Vector2(bounds.MaxX, bounds.MinY);
        var bottomRight = new Vector2(bounds.MaxX, bounds.MaxY);
        var bottomLeft = new Vector2(bounds.MinX, bounds.MaxY);
        AddLine(topLeft, topRight, color);
        AddLine(topRight, bottomRight, color);
        AddLine(bottomRight, bottomLeft, color);
        AddLine(bottomLeft, topLeft, color);
    }
}
