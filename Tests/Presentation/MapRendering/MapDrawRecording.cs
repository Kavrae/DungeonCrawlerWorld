using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine.Rendering;

namespace Tests.Presentation.MapRendering;

/// <summary>Every draw a renderer makes, one line each, in call order, with textures named rather than compared by reference.</summary>
internal sealed class MapDrawRecording : ISpriteDrawTarget
{
    private readonly StringBuilder _lines = new();
    private readonly Dictionary<Texture2D, string> _textureNames = new(ReferenceEqualityComparer.Instance);
    private readonly List<RecordedDraw> _draws = [];

    /// <summary>A texture object made without a GraphicsDevice: something to tell draws apart by, never to sample.</summary>
    public static Texture2D TextureStandIn()
    {
        var texture = (Texture2D)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        GC.SuppressFinalize(texture);
        return texture;
    }

    public void NameTexture(Texture2D texture, string name) => _textureNames[texture] = name;

    public string Text => _lines.ToString();

    public IReadOnlyList<RecordedDraw> Draws => _draws;

    public void Add(string line) => _lines.Append(line).Append('\n');

    public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style)
    {
        Keep(RecordedDrawKind.Sprite, NameOf(texture), source, destination, new Vector2(destination.X, destination.Y), color, style);
        Add($"Draw {NameOf(texture)} to {Format(destination)} from {Format(source)} {Format(color)} {Format(style)}");
    }

    public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style)
    {
        Keep(RecordedDrawKind.SpriteAtPosition, NameOf(texture), source, Rectangle.Empty, position, color, style);
        Add($"Draw {NameOf(texture)} at {Format(position)} from {Format(source)} {Format(color)} turn {Format(rotation)} origin {Format(origin)} scale {Format(scale)} {effects} {Format(style)}");
    }

    public void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style)
    {
        Keep(RecordedDrawKind.Fill, string.Empty, null, destination, new Vector2(destination.X, destination.Y), color, style);
        Add($"Fill {Format(destination)} {Format(color)} {Format(style)}");
    }

    public void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style) => throw new AssertFailedException("The map draws no disc.");

    public void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style)
    {
        var box = new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y);
        Keep(RecordedDrawKind.Fill, string.Empty, null, box, topLeft, color, style);
        Add($"Fill diamond {Format(box)} {Format(color)} {Format(style)}");
    }

    public void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style)
    {
        var direction = new Vector2(MathF.Cos(rotation), MathF.Sin(rotation));
        var across = new Vector2(-direction.Y, direction.X);
        var start = position - across * (size.Y * (normalizedOrigin.Y - 0.5f)) - direction * (size.X * normalizedOrigin.X);
        _draws.Add(new RecordedDraw(_draws.Count, RecordedDrawKind.TurnedFill, string.Empty, null, Rectangle.Empty, start, color, style, string.Empty, start + direction * size.X));
        Add($"Fill at {Format(position)} size {Format(size)} turn {Format(rotation)} origin {Format(normalizedOrigin)} {Format(color)} {Format(style)}");
    }

    public Vector2 SnapToWholePixel(Vector2 position) => position;

    public void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis)
    {
        Keep(RecordedDrawKind.Text, string.Empty, null, Rectangle.Empty, position, color, style, text);
        Add($"String \"{text}\" line height {font.LineHeight} at {Format(position)} {Format(color)} {Format(style)} {glyphSynthesis}");
    }

    public void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style)
    {
        Keep(RecordedDrawKind.Text, string.Empty, null, Rectangle.Empty, position, fillColor * alphaMultiplier, style, text);
        Add($"Outlined \"{text}\" line height {font.LineHeight} at {Format(position)} {Format(fillColor)} alpha {Format(alphaMultiplier)} {Format(style)}");
    }

    public static string Format(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string Format(Vector2 value) => $"({Format(value.X)}, {Format(value.Y)})";

    public static string Format(Vector4 value) => $"({Format(value.X)}, {Format(value.Y)}, {Format(value.Z)}, {Format(value.W)})";

    public static string Format(SpriteEffectTileTransform value) =>
        $"rows ({Format(value.RowX.X)}, {Format(value.RowX.Y)}, {Format(value.RowX.Z)}) ({Format(value.RowY.X)}, {Format(value.RowY.Y)}, {Format(value.RowY.Z)})";

    public static string Format(Rectangle value) => $"({value.X}, {value.Y}, {value.Width}, {value.Height})";

    private static string Format(Rectangle? value) => value is { } rectangle ? Format(rectangle) : "whole";

    private static string Format(Color value) => $"#{value.R:X2}{value.G:X2}{value.B:X2}{value.A:X2}";

    private static string Format(SpriteDrawStyle style) =>
        $"[{style.Mode} {style.Glow} at {Format(style.GroundPoint)}{(style.OutlineOnly ? " outline" : "")}{(style.ModeParameter != 0 ? $" fade {style.ModeParameter}" : "")}]";

    private void Keep(RecordedDrawKind kind, string texture, Rectangle? source, Rectangle bounds, Vector2 position, Color color, SpriteDrawStyle style, string text = "") =>
        _draws.Add(new RecordedDraw(_draws.Count, kind, texture, source, bounds, position, color, style, text));

    private string NameOf(Texture2D texture) => _textureNames.TryGetValue(texture, out var name) ? name : "unnamed";
}
