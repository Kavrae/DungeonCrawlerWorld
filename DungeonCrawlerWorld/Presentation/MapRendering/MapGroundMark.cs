using Engine.Math;
using Microsoft.Xna.Framework;

namespace Presentation.MapRendering;

/// <summary>A mark on the ground, drawn by MapRenderer before anything standing on it: a ring under a footprint (the selection's), an outline around one (where the player's walk ends), or a line from one footprint's centre to another's (a step of the walk).</summary>
/// <param name="Position">The footprint's top-left tile; for a line, the footprint it starts from.</param>
/// <param name="Size">The footprint in tiles; for a line, the size of both footprints it joins.</param>
/// <param name="Color">The mark's colour, not premultiplied by an alpha of its own.</param>
/// <param name="Shape">How the mark is drawn.</param>
/// <param name="LineEnd">For a line, the top-left tile of the footprint it ends at; unused otherwise.</param>
/// <param name="SlideOffset">For a ring, how far in tiles from Position it is drawn: where the entity it is under is drawn mid-step (MapEntityMotion).</param>
public readonly record struct MapGroundMark(Point Position, Vector2Byte Size, Color Color, MapGroundMarkShape Shape = MapGroundMarkShape.Ring, Point LineEnd = default, Vector2 SlideOffset = default)
{
    /// <summary>A line from the centre of the footprint at from to the centre of the one at to, both of size tiles.</summary>
    public static MapGroundMark Line(Point from, Point to, Vector2Byte size, Color color) => new(from, size, color, MapGroundMarkShape.Line, to);

    /// <summary>An outline along the ground's edge around the footprint at position.</summary>
    public static MapGroundMark Outline(Point position, Vector2Byte size, Color color) => new(position, size, color, MapGroundMarkShape.Outline);

    /// <summary>The centre of the footprint of size tiles at position, in tile coordinates (a whole number is a tile's corner).</summary>
    public static Vector2 FootprintCentre(Point position, Vector2Byte size) => new(position.X + size.X / 2f, position.Y + size.Y / 2f);
}

/// <summary>How a ground mark is drawn.</summary>
public enum MapGroundMarkShape : byte
{
    /// <summary>A flat ellipse in the lower part of the footprint (MapGroundRing).</summary>
    Ring,

    /// <summary>The footprint's ground edges, as the projection lays them out.</summary>
    Outline,

    /// <summary>A straight line between two footprints' centres on the ground.</summary>
    Line,
}
