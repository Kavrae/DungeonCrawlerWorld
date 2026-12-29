using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine.Rendering;

namespace Workshop.Tests.Fixtures;

/// <summary>What a tool draws, kept as shapes: filled boxes, filled diamonds, lines and words.</summary>
internal sealed class RecordingDrawTarget : ISpriteDrawTarget
{
    public List<(Rectangle Box, Color Color)> Boxes { get; } = [];

    public List<(Vector2 TopLeft, Vector2 Size, Color Color)> Diamonds { get; } = [];

    public List<(Vector2 Start, Vector2 End, Color Color)> Lines { get; } = [];

    public List<(string Text, Vector2 Position)> Words { get; } = [];

    public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style)
    {
    }

    public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style)
    {
    }

    public void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style) => Boxes.Add((destination, color));

    public void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style) =>
        Lines.Add((position, position + new Vector2(MathF.Cos(rotation), MathF.Sin(rotation)) * size.X, color));

    public void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style) => throw new AssertFailedException("Nothing here draws a disc.");

    public void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style) => Diamonds.Add((topLeft, size, color));

    public Vector2 SnapToWholePixel(Vector2 position) => position;

    public void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis) => Words.Add((text, position));

    public void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style) => Words.Add((text, position));
}
