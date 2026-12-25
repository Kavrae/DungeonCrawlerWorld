using Microsoft.Xna.Framework;
using UIEngine.Rendering;

namespace Tests.Presentation.MapRendering;

public enum RecordedDrawKind
{
    Sprite,
    SpriteAtPosition,
    Fill,
    TurnedFill,
    Text,
}

/// <summary>One draw a renderer made, as data: what it drew, where, and how, at its place in call order.</summary>
/// <param name="Bounds">The destination rectangle; empty for a draw placed by a position alone.</param>
/// <param name="Position">Where a draw placed by its position starts; the destination's corner otherwise.</param>
/// <param name="TurnedEnd">For a turned fill, the middle of its far end: where a line drawn from Position ends.</param>
internal readonly record struct RecordedDraw(int Order, RecordedDrawKind Kind, string Texture, Rectangle? Source, Rectangle Bounds, Vector2 Position, Color Color, SpriteDrawStyle Style, string Text, Vector2 TurnedEnd = default)
{
    /// <summary>Whether it is a silhouette or its mask, which draw a sprite again after the world.</summary>
    public bool IsOfASilhouette => Style.Mode is SpriteDrawMode.Silhouette or SpriteDrawMode.SilhouetteMask;

    /// <summary>Position, in whole pixels.</summary>
    public Point PositionPoint => new((int)Position.X, (int)Position.Y);
}
